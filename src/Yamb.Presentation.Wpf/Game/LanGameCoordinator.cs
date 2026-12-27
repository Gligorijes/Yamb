using System.IO;
using System.Net.Sockets;
using System.Windows.Threading;
using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Domain.Enums;
using Yamb.Presentation.Wpf.Lan;

namespace Yamb.Presentation.Wpf;

public interface ILanPollTimer
{
    event Func<Task>? Tick;
    void Start();
    void Stop();
}

public sealed class DispatcherLanPollTimer : ILanPollTimer
{
    private readonly DispatcherTimer _timer;

    public DispatcherLanPollTimer(TimeSpan interval)
    {
        _timer = new DispatcherTimer { Interval = interval };
        _timer.Tick += async (_, _) =>
        {
            if (Tick is not { } handler) return;
            try
            {
                await handler();
            }
            catch (Exception ex)
            {
                AppLog.Write("LAN poll timer", ex);
            }
        };
    }

    public event Func<Task>? Tick;

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();
}

public interface IUiDispatcher
{
    void Post(Action action);
}

public sealed class DispatcherUiDispatcher : IUiDispatcher
{
    private readonly Dispatcher _dispatcher;

    public DispatcherUiDispatcher(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public void Post(Action action)
    {
        try
        {
            _dispatcher.BeginInvoke(action);
        }
        catch (InvalidOperationException ex)
        {
            AppLog.Write("LAN dispatcher post", ex);
        }
    }
}

/// <summary>
/// Owns LAN polling, connection-loss detection, rematch handshakes and host
/// events. It is owned by <see cref="ViewModels.GameViewModel"/>; UI state is
/// read through delegates and changes are reported through events so the
/// coordinator can be tested without WPF controls.
/// </summary>
public sealed class LanGameCoordinator
{
    private readonly IGameService _gameService;
    private readonly ILanRemoteService? _remoteService;
    private readonly LanSession _session;
    private readonly ILanPollTimer _timer;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<GameDto?> _getLastGame;
    private readonly Func<bool> _isGameOverHandled;
    private readonly Func<bool> _isBusy;
    private readonly Func<bool> _isUnloaded;
    private readonly Func<Task> _refreshAsync;
    private Guid _gameId;
    private bool _pollBusy;
    private int _pollFailures;
    private bool _switchInProgress;
    private bool _rematchStarted;
    private bool _deactivated;

    public LanGameCoordinator(
        IGameService gameService,
        ILanRemoteService? remoteService,
        LanSession session,
        Guid gameId,
        ILanPollTimer timer,
        IUiDispatcher dispatcher,
        Func<GameDto?> getLastGame,
        Func<bool> isGameOverHandled,
        Func<bool> isBusy,
        Func<bool> isUnloaded,
        Func<Task> refreshAsync)
    {
        _gameService = gameService;
        _remoteService = remoteService;
        _session = session;
        _gameId = gameId;
        _timer = timer;
        _dispatcher = dispatcher;
        _getLastGame = getLastGame;
        _isGameOverHandled = isGameOverHandled;
        _isBusy = isBusy;
        _isUnloaded = isUnloaded;
        _refreshAsync = refreshAsync;
        _timer.Tick += OnTimerTick;

        if (session.HostServer is { } hostServer)
        {
            IsGuestDisconnected = !hostServer.IsGuestConnected;
            hostServer.GuestConnectionChanged += OnHostGuestConnectionChanged;
            hostServer.RematchRequested += OnHostRematchRequested;
        }
    }

    public bool IsGuestDisconnected { get; private set; }

    /// <summary>Raised when a new LAN game should be shown (guest detected it or host created it).</summary>
    public event Action<Guid>? RematchStarting;

    /// <summary>Raised after the second consecutive poll failure.</summary>
    public event Action? ConnectionLost;

    public event Action<Exception>? RematchFailed;
    public event Action? RematchWaiting;
    public event Action? GuestConnectionChanged;

    /// <summary>Called after a non-connection poll error; the timer is paused while the UI reports it.</summary>
    public event Action<Exception>? UnexpectedError;

    public void Start() => _timer.Start();

    public void Deactivate()
    {
        if (_deactivated) return;
        _deactivated = true;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        if (_session.HostServer is { } hostServer)
        {
            hostServer.GuestConnectionChanged -= OnHostGuestConnectionChanged;
            hostServer.RematchRequested -= OnHostRematchRequested;
        }
    }

    /// <summary>Stops polling on the host when the game ends; guests keep polling for a rematch.</summary>
    public void OnGameOver()
    {
        if (_session.Connection is null) _timer.Stop();
    }

    public async Task PollAsync()
    {
        if (_deactivated || _isUnloaded() || _isBusy() || _pollBusy) return;
        _pollBusy = true;
        try
        {
            var lastGame = _getLastGame();
            if (_remoteService is not null)
            {
                if (_isGameOverHandled())
                {
                    if (_switchInProgress) return;
                    try
                    {
                        Guid currentId = await _remoteService.GetCurrentGameIdAsync();
                        _pollFailures = 0;
                        if (currentId != _gameId)
                            SwitchToLanRematch(currentId);
                    }
                    catch (Exception ex) when (IsLanConnectionError(ex))
                    {
                        HandlePollFailure();
                    }
                    catch (Exception ex)
                    {
                        AppLog.Write("LAN rematch poll", ex);
                    }
                    return;
                }

                if (lastGame is not null && IsLocalTurn(lastGame))
                {
                    try
                    {
                        await _remoteService.PingAsync();
                        _pollFailures = 0;
                    }
                    catch (Exception ex) when (IsLanConnectionError(ex))
                    {
                        HandlePollFailure();
                    }
                    catch (Exception ex)
                    {
                        AppLog.Write("LAN ping", ex);
                    }
                    return;
                }
            }
            else if (lastGame is not null && IsLocalTurn(lastGame))
            {
                return;
            }

            try
            {
                await _refreshAsync();
                _pollFailures = 0;
            }
            catch (Exception ex) when (IsLanConnectionError(ex))
            {
                if (_isGameOverHandled()) return;
                HandlePollFailure();
            }
            catch (Exception ex)
            {
                if (_isGameOverHandled()) return;
                _timer.Stop();
                UnexpectedError?.Invoke(ex);
                _timer.Start();
            }
        }
        finally
        {
            _pollBusy = false;
        }
    }

    public async Task RequestRematchAsync()
    {
        if (_session.IsHost)
            await RequestHostRematchAsync();
        else
            await RequestGuestRematchAsync();
    }

    public async Task RequestGuestRematchAsync()
    {
        if (_remoteService is null) return;
        try
        {
            await _remoteService.RequestRematchAsync(_gameId);
            RematchWaiting?.Invoke();
        }
        catch (Exception ex)
        {
            RematchFailed?.Invoke(ex);
        }
    }

    public async Task RequestHostRematchAsync()
    {
        if (_rematchStarted || _session.HostServer is not { } hostServer) return;
        var oldGame = _getLastGame();
        if (oldGame is null || oldGame.Mode != GameMode.Lan) return;

        _rematchStarted = true;
        try
        {
            var variant = Enum.IsDefined(typeof(SheetVariant), oldGame.Columns.Count)
                ? (SheetVariant)oldGame.Columns.Count
                : SheetVariant.Seven;
            var command = new StartGameCommand(
                GameMode.Lan,
                oldGame.Players.Select(player => player.Name).ToList(),
                variant,
                oldGame.Dice.Dice.Count,
                BotDifficulty: oldGame.BotDifficulty);
            var fresh = await _gameService.StartGameAsync(command);
            if (_deactivated || _isUnloaded())
            {
                try { await _gameService.DeleteGameAsync(fresh.Id); }
                catch (Exception ex) { AppLog.Write("LAN rematch cleanup", ex); }
                return;
            }

            hostServer.SetGame(fresh.Id);
            _session.GameId = fresh.Id;
            _gameId = fresh.Id;
            _timer.Stop();
            _switchInProgress = true;
            RematchStarting?.Invoke(fresh.Id);
        }
        catch (Exception ex)
        {
            _rematchStarted = false;
            RematchFailed?.Invoke(ex);
        }
    }

    private Task OnTimerTick() => PollAsync();

    private bool IsLocalTurn(GameDto game)
    {
        if (game.Mode == GameMode.VersusComputer)
            return game.CurrentPlayerIndex == 0;
        return game.CurrentPlayerIndex == _session.LocalPlayerIndex;
    }

    private void SwitchToLanRematch(Guid newGameId)
    {
        if (_switchInProgress) return;
        _switchInProgress = true;
        _timer.Stop();
        _session.GameId = newGameId;
        _gameId = newGameId;
        RematchStarting?.Invoke(newGameId);
    }

    private void HandlePollFailure()
    {
        _pollFailures++;
        if (_pollFailures < 2) return;

        _timer.Stop();
        ConnectionLost?.Invoke();
    }

    private static bool IsLanConnectionError(Exception ex) =>
        ex is IOException or SocketException or OperationCanceledException or
            InvalidOperationException or GameException or LanException;

    private void OnHostGuestConnectionChanged(bool connected)
    {
        _dispatcher.Post(() =>
        {
            if (_deactivated || _isUnloaded()) return;
            IsGuestDisconnected = !connected;
            GuestConnectionChanged?.Invoke();
        });
    }

    private void OnHostRematchRequested()
    {
        _dispatcher.Post(() =>
        {
            if (_deactivated || _isUnloaded() || !_isGameOverHandled()) return;
            _ = RequestRematchAsync();
        });
    }
}
