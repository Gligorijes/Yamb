using System.Windows.Threading;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;
using Yamb.Presentation.Wpf.Lan;

namespace Yamb.Presentation.Wpf.ViewModels;

/// <summary>
/// Presentation state and orchestration for the Game screen. It owns the
/// session state (<see cref="GameSession"/>), busy guard, bot runner and LAN
/// coordinator so views only render and forward input.
/// </summary>
public sealed class GameViewModel : ObservableObject
{
    private readonly IGameService _gameService;
    private readonly IBotAdvisor _botAdvisor;
    private readonly GameSession _session;
    private readonly LanGameCoordinator? _lanCoordinator;
    private BotTurnRunner? _botRunner;
    private GameDto? _game;
    private bool _isBusy;
    private bool _gameOverHandled;
    private bool _unloaded;
    private bool _isLanGuestDisconnected;

    public GameViewModel(
        IGameService gameService,
        IBotAdvisor botAdvisor,
        GameRuleset rules,
        Guid gameId,
        int localPlayerIndex,
        LanSession? lanSession,
        ILanPollTimer? lanTimer = null,
        IUiDispatcher? lanDispatcher = null,
        Func<Task>? lanRefreshAsync = null)
    {
        _gameService = gameService;
        _botAdvisor = botAdvisor;
        Rules = rules;
        _session = new GameSession(gameService, gameId, localPlayerIndex, isLan: lanSession is not null);
        LanSession = lanSession;

        if (lanSession is not null)
        {
            _lanCoordinator = new LanGameCoordinator(
                gameService,
                gameService as ILanRemoteService,
                lanSession,
                gameId,
                lanTimer ?? new DispatcherLanPollTimer(TimeSpan.FromMilliseconds(900)),
                lanDispatcher ?? new DispatcherUiDispatcher(Dispatcher.CurrentDispatcher),
                () => _session.LastGame,
                () => GameOverHandled,
                () => IsBusy,
                () => _unloaded,
                lanRefreshAsync ?? (async () => { await RefreshGameAsync(); }));

            _lanCoordinator.RematchStarting += id => LanRematchStarting?.Invoke(id);
            _lanCoordinator.ConnectionLost += () => LanConnectionLost?.Invoke();
            _lanCoordinator.RematchFailed += ex => LanRematchFailed?.Invoke(ex);
            _lanCoordinator.RematchWaiting += () => LanRematchWaiting?.Invoke();
            _lanCoordinator.UnexpectedError += ex => LanUnexpectedError?.Invoke(ex);
            _lanCoordinator.GuestConnectionChanged += () =>
            {
                IsLanGuestDisconnected = _lanCoordinator.IsGuestDisconnected;
                LanGuestConnectionChanged?.Invoke();
            };
            IsLanGuestDisconnected = _lanCoordinator.IsGuestDisconnected;
        }
    }

    public GameRuleset Rules { get; }
    public Guid GameId => _session.GameId;
    public int LocalPlayerIndex => _session.LocalPlayerIndex;
    public LanSession? LanSession { get; }
    public bool IsLan => _session.IsLan;
    public GameDto? Game => _game;
    public int AvailableMoveCount => _session.AvailableMoveCount;

    public bool IsLanGuestDisconnected
    {
        get => _isLanGuestDisconnected;
        private set
        {
            if (_isLanGuestDisconnected == value) return;
            _isLanGuestDisconnected = value;
            OnPropertyChanged();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value) return;
            _isBusy = value;
            OnPropertyChanged();
        }
    }

    public bool GameOverHandled
    {
        get => _gameOverHandled;
        set
        {
            if (_gameOverHandled == value) return;
            _gameOverHandled = value;
            OnPropertyChanged();
            if (value) _lanCoordinator?.OnGameOver();
        }
    }

    public bool IsUnloaded
    {
        get => _unloaded;
        internal set => _unloaded = value;
    }

    public event Action<Guid>? LanRematchStarting;
    public event Action? LanConnectionLost;
    public event Action<Exception>? LanRematchFailed;
    public event Action? LanRematchWaiting;
    public event Action<Exception>? LanUnexpectedError;
    public event Action? LanGuestConnectionChanged;

    public bool TryBeginBusy()
    {
        if (_isBusy) return false;
        IsBusy = true;
        return true;
    }

    public void EndBusy() => IsBusy = false;

    public bool IsLocalTurn(GameDto game) => _session.IsLocalTurn(game);

    public bool IsWaitingForRemote(GameDto game) => _session.IsWaitingForRemote(game);

    public bool IsBotTurn(GameDto game) => GameSession.IsBotTurn(game);

    public bool CanRoll(GameDto game) =>
        game.RollNumber < Rules.MaxRollsPerTurn && !game.IsGameOver && IsLocalTurn(game);

    public string BotThinkingText()
    {
        string difficulty = Localization.Text(_botAdvisor.Difficulty switch
        {
            BotDifficulty.Normal => "L.Settings.BotNormal",
            BotDifficulty.Expert => "L.Settings.BotExpert",
            BotDifficulty.Master => "L.Settings.BotMaster",
            _ => "L.Settings.BotHard"
        });
        return Localization.Format("L.Game.BotThinkingDifficulty", difficulty);
    }

    public bool TryGetPreview(int playerIndex, Column column, Row row, out int score) =>
        _session.TryGetPreview(playerIndex, column, row, out score);

    public bool ContainsMove(int playerIndex, Column column, Row row) =>
        _session.ContainsMove(playerIndex, column, row);

    public bool HasAvailableColumn(int playerIndex, Column column) =>
        _session.HasAvailableColumn(playerIndex, column);

    public async Task<GameDto> RefreshGameAsync(GameDto? knownGame = null)
    {
        var game = await _session.RefreshAsync(knownGame);
        SetGame(game);
        return game;
    }

    public async Task<GameDto> GetGameAsync()
    {
        var game = await _gameService.GetGameAsync(GameId);
        SetGame(game);
        return game;
    }

    public async Task<GameDto> RollDiceAsync(int playerIndex)
    {
        var game = await _session.RollDiceAsync(playerIndex);
        SetGame(game);
        return game;
    }

    public async Task<GameDto> ToggleHoldAsync(int playerIndex, int dieIndex)
    {
        var game = await _session.ToggleHoldAsync(playerIndex, dieIndex);
        SetGame(game);
        return game;
    }

    public async Task<GameDto> AnnounceAsync(int playerIndex, Row row)
    {
        var game = await _session.AnnounceAsync(playerIndex, row);
        SetGame(game);
        return game;
    }

    public async Task<GameDto> WriteScoreAsync(int playerIndex, Column column, Row row)
    {
        var game = await _session.WriteScoreAsync(playerIndex, column, row);
        SetGame(game);
        return game;
    }

    public Task<IReadOnlyList<AvailableMoveDto>> GetAvailableMovesAsync(int playerIndex) =>
        _gameService.GetAvailableMovesAsync(GameId, playerIndex);

    public Task<IReadOnlyList<AvailableMoveDto>> GetAnnouncementCandidatesAsync(int playerIndex) =>
        _gameService.GetAnnouncementCandidatesAsync(GameId, playerIndex);

    public async Task<bool> TryResyncAsync()
    {
        bool ok = await _session.TryResyncAsync();
        if (ok && _session.LastGame is { } game) SetGame(game);
        return ok;
    }

    public Task DeleteGameAsync() => _gameService.DeleteGameAsync(GameId);

    /// <summary>Wires UI side effects into the bot runner owned by this view model.</summary>
    public void ConfigureBotTurn(
        Func<DiceSetDto, Task> animateRoll,
        Func<GameDto?, Task> refresh,
        Action<Column, Row> pulseCell,
        Action onScore,
        Action onNoMove)
    {
        _botRunner = new BotTurnRunner(
            _gameService,
            _botAdvisor,
            Rules,
            GameId,
            animateRoll,
            refresh,
            pulseCell,
            onScore,
            onNoMove);
    }

    public Task RunBotTurnAsync(CancellationToken cancellationToken = default) =>
        _botRunner?.RunAsync(cancellationToken) ?? Task.CompletedTask;

    public bool IsBotTurnRunning => _botRunner?.IsRunning == true;

    public void StartLan() => _lanCoordinator?.Start();

    public void DeactivateLan()
    {
        _unloaded = true;
        _lanCoordinator?.Deactivate();
    }

    public Task RequestLanRematchAsync() =>
        _lanCoordinator?.RequestRematchAsync() ?? Task.CompletedTask;

    public Task PollLanAsync() => _lanCoordinator?.PollAsync() ?? Task.CompletedTask;

    private void SetGame(GameDto game)
    {
        _game = game;
        _session.SetLastGame(game);
        if (game.Mode == GameMode.VersusComputer)
            _botAdvisor.Difficulty = game.BotDifficulty;
        OnPropertyChanged(nameof(Game));
        OnPropertyChanged(nameof(AvailableMoveCount));
    }
}
