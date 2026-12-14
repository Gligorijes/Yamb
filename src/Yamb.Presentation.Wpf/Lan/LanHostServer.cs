using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Domain.Exceptions;

namespace Yamb.Presentation.Wpf.Lan;

public sealed class LanJoinRequest
{
    public LanJoinRequest(string guestName)
    {
        GuestName = guestName;
    }

    public string GuestName { get; }
    public TaskCompletionSource<bool> Decision { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public sealed class LanHostServer : IAsyncDisposable
{
    private const int MaxRequestIdLength = 64;
    private const int MaxGuestNameLength = 32;
    private const int MaxRequestsPerSecond = 40;

    private readonly IGameService _gameService;
    private readonly string _hostName;
    private readonly string? _pin;
    private readonly Func<LanJoinRequest, Task<bool>>? _approveJoin;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly TaskCompletionSource<string> _guestHello = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<Guid> _gameReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _acceptTask;
    private TcpClient? _client;
    private Guid _gameId;
    private volatile bool _hasGuest;

    public LanHostServer(IGameService gameService, string hostName, string? pin = null, Func<LanJoinRequest, Task<bool>>? approveJoin = null)
    {
        _gameService = gameService;
        _hostName = hostName;
        _pin = string.IsNullOrWhiteSpace(pin) ? null : pin.Trim();
        _approveJoin = approveJoin;
        _listener = new TcpListener(IPAddress.Any, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
    }

    public int Port { get; }
    public Task<string> GuestHello => _guestHello.Task;

    public void Start()
    {
        _acceptTask = Task.Run(AcceptLoopAsync);
    }

    public void SetGame(Guid gameId)
    {
        _gameId = gameId;
        _gameReady.TrySetResult(gameId);
    }

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested && !_hasGuest)
            {
                TcpClient? candidate = null;
                try
                {
                    candidate = await _listener.AcceptTcpClientAsync(_cts.Token);
                    using var helloCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                    helloCts.CancelAfter(TimeSpan.FromSeconds(10));
                    using NetworkStream stream = candidate.GetStream();

                    var hello = await LanJson.ReadAsync<LanHello>(stream, helloCts.Token);
                    if (hello is null || hello.Kind != "yamb-lan" || hello.ProtocolVersion != 1)
                    {
                        await LanJson.WriteAsync(stream, new LanWelcome { Ok = false, Error = "Incompatible client." }, helloCts.Token);
                        candidate.Close();
                        continue;
                    }

                    if (_pin is not null && !string.Equals((_pin ?? string.Empty).Trim(), (hello.Pin ?? string.Empty).Trim(), StringComparison.Ordinal))
                    {
                        await LanJson.WriteAsync(stream, new LanWelcome { Ok = false, Error = "Invalid PIN." }, helloCts.Token);
                        candidate.Close();
                        continue;
                    }

                    string guestName = string.IsNullOrWhiteSpace(hello.PlayerName) ? "Guest" : hello.PlayerName.Trim();
                    if (guestName.Length > MaxGuestNameLength)
                    {
                        await LanJson.WriteAsync(stream, new LanWelcome { Ok = false, Error = "Invalid player name." }, helloCts.Token);
                        candidate.Close();
                        continue;
                    }

                    if (_approveJoin is not null)
                    {
                        bool accepted;
                        try
                        {
                            using var approvalCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                            approvalCts.CancelAfter(TimeSpan.FromSeconds(60));
                            var join = new LanJoinRequest(guestName);
                            accepted = await _approveJoin(join).WaitAsync(approvalCts.Token);
                        }
                        catch
                        {
                            accepted = false;
                        }

                        if (!accepted)
                        {
                            using var rejectCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                            rejectCts.CancelAfter(TimeSpan.FromSeconds(5));
                            await LanJson.WriteAsync(stream, new LanWelcome { Ok = false, Error = "Host rejected the connection." }, rejectCts.Token);
                            candidate.Close();
                            continue;
                        }
                    }

                    _hasGuest = true;
                    _client = candidate;
                    candidate = null;
                    _guestHello.TrySetResult(guestName);

                    // Wait until host creates the game (so we can include real gameId).
                    var gameId = await _gameReady.Task.WaitAsync(_cts.Token);

                    using var welcomeCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                    welcomeCts.CancelAfter(TimeSpan.FromSeconds(10));
                    await LanJson.WriteAsync(stream, new LanWelcome
                    {
                        Ok = true,
                        GameId = gameId,
                        PlayerIndex = 1,
                        HostName = _hostName,
                        GuestName = guestName
                    }, welcomeCts.Token);

                    await RunSessionAsync(_client, _cts.Token);
                    return;
                }
                catch (OperationCanceledException) when (_cts.IsCancellationRequested)
                {
                    return;
                }
                catch
                {
                    try { candidate?.Close(); } catch { }
                    if (_hasGuest) throw;
                    // bad probe/client: keep listening
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _guestHello.TrySetException(ex);
            _gameReady.TrySetException(ex);
        }
    }

    private async Task RunSessionAsync(TcpClient client, CancellationToken ct)
    {
        using NetworkStream stream = client.GetStream();
        client.ReceiveTimeout = 15000;
        client.SendTimeout = 15000;

        int requestCount = 0;
        long windowStart = Environment.TickCount64;
        while (!ct.IsCancellationRequested)
        {
            LanRequest? request;
            try
            {
                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                // The guest sends a heartbeat every 5 seconds; allow a few missed beats.
                readCts.CancelAfter(TimeSpan.FromSeconds(20));
                request = await LanJson.ReadAsync<LanRequest>(stream, readCts.Token);
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or OperationCanceledException)
            {
                break;
            }

            if (request is null) break;

            long now = Environment.TickCount64;
            if (now - windowStart >= 1000)
            {
                windowStart = now;
                requestCount = 0;
            }

            if (++requestCount > MaxRequestsPerSecond)
            {
                await TryWriteAsync(stream, Error(request, "Too many requests."), ct);
                break;
            }

            LanResponse response = await HandleAsync(request);
            if (!await TryWriteAsync(stream, response, ct))
                break;
        }
    }

    private static async Task<bool> TryWriteAsync(NetworkStream stream, LanResponse response, CancellationToken ct)
    {
        try
        {
            using var writeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            writeCts.CancelAfter(TimeSpan.FromSeconds(10));
            await LanJson.WriteAsync(stream, response, writeCts.Token);
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<LanResponse> HandleAsync(LanRequest request)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(request.Id) || request.Id.Length > MaxRequestIdLength)
                return Error(request, "Invalid request id.");

            if (!Enum.IsDefined(request.Method))
                return Error(request, "Unknown request.");

            if (request.GameId != _gameId)
                return Error(request, "Invalid game.");

            // Host is authoritative: guest is always player index 1.
            const int guestIndex = 1;

            switch (request.Method)
            {
                case LanMethod.Ping:
                    return new LanResponse { Id = request.Id, Ok = true };
                case LanMethod.GetGame:
                    return Ok(request, await _gameService.GetGameAsync(request.GameId));
                case LanMethod.RollDice:
                    return Ok(request, await _gameService.RollDiceAsync(request.GameId, guestIndex));
                case LanMethod.ToggleHold:
                    if (request.DieIndex is < 0 or > 5)
                        return Error(request, "Invalid die index.");
                    return Ok(request, await _gameService.ToggleHoldAsync(request.GameId, guestIndex, request.DieIndex));
                case LanMethod.Announce:
                    if (!Enum.IsDefined(request.Row))
                        return Error(request, "Invalid row.");
                    return Ok(request, await _gameService.AnnounceAsync(request.GameId, guestIndex, request.Row));
                case LanMethod.WriteScore:
                    if (!Enum.IsDefined(request.Column) || !Enum.IsDefined(request.Row))
                        return Error(request, "Invalid move.");
                    return Ok(request, await _gameService.WriteScoreAsync(request.GameId, guestIndex, request.Column, request.Row));
                case LanMethod.GetAvailableMoves:
                    return Moves(request, await _gameService.GetAvailableMovesAsync(request.GameId, guestIndex));
                case LanMethod.GetAnnouncementCandidates:
                    return Moves(request, await _gameService.GetAnnouncementCandidatesAsync(request.GameId, guestIndex));
                default:
                    return Error(request, "Unknown request.");
            }
        }
        catch (Exception ex) when (ex is DomainException or GameException or ArgumentException or InvalidOperationException)
        {
            return Error(request, ex.Message);
        }
        catch (Exception ex)
        {
            return Error(request, "Server error: " + ex.Message);
        }
    }

    private static LanResponse Ok(LanRequest request, GameDto game) =>
        new() { Id = request.Id, Ok = true, Game = game };

    private static LanResponse Moves(LanRequest request, IReadOnlyList<AvailableMoveDto> moves) =>
        new() { Id = request.Id, Ok = true, Moves = moves.ToList() };

    private static LanResponse Error(LanRequest request, string message) =>
        new() { Id = request.Id, Ok = false, Error = message };

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _guestHello.TrySetCanceled();
        _gameReady.TrySetCanceled();
        try { _listener.Stop(); } catch { }
        try { _client?.Close(); } catch { }
        if (_acceptTask is not null)
        {
            try { await _acceptTask; } catch { }
        }
        _cts.Dispose();
        _client?.Dispose();
    }
}
