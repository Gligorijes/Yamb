using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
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
    private readonly IGameService _gameService;
    private readonly string _hostName;
    private readonly string? _pin;
    private readonly Func<LanJoinRequest, Task<bool>>? _approveJoin;
    private readonly TcpListener _listener;
    private readonly X509Certificate2 _certificate;
    private readonly CancellationTokenSource _cts = new();
    private readonly LanRequestLog? _requestLog;
    private readonly TaskCompletionSource<string> _guestHello = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<Guid> _gameReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _handleGate = new(1, 1);
    private readonly object _sessionSync = new();
    private Task? _acceptTask;
    private ActiveSession? _activeSession;
    private Guid _gameId;
    private volatile bool _hasGuest;
    private volatile string? _guestName;
    private volatile string? _guestToken;

    public LanHostServer(
        IGameService gameService,
        string hostName,
        string? pin = null,
        Func<LanJoinRequest, Task<bool>>? approveJoin = null,
        string? logPath = null)
    {
        _gameService = gameService;
        _hostName = hostName;
        _pin = string.IsNullOrWhiteSpace(pin) ? null : pin.Trim();
        _approveJoin = approveJoin;
        _requestLog = string.IsNullOrWhiteSpace(logPath) ? null : new LanRequestLog(logPath);
        _certificate = CreateCertificate();
        CertificateCode = LanCertificateAuth.CertificateCode(_certificate.RawData);
        _listener = new TcpListener(IPAddress.Any, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
    }

    public int Port { get; }
    public string CertificateCode { get; }
    public Task<string> GuestHello => _guestHello.Task;
    public bool IsGuestConnected => _activeSession is not null;

    public void Start()
    {
        _acceptTask = Task.Run(AcceptLoopAsync);
    }

    public void SetGame(Guid gameId)
    {
        _gameId = gameId;
        _gameReady.TrySetResult(gameId);
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=Yamb LAN Host",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
        using var ephemeral = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pfx), password: null);
    }

    private static SslServerAuthenticationOptions CreateServerAuthOptions(X509Certificate2 certificate) => new()
    {
        ServerCertificate = certificate,
        ClientCertificateRequired = false,
        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
        CertificateRevocationCheckMode = X509RevocationMode.NoCheck
    };

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient? candidate = null;
                SslStream? ssl = null;
                try
                {
                    candidate = await _listener.AcceptTcpClientAsync(_cts.Token);
                    using var handshakeCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                    handshakeCts.CancelAfter(LanProtocol.HelloTimeout);

                    ssl = new SslStream(candidate.GetStream(), leaveInnerStreamOpen: false);
                    await ssl.AuthenticateAsServerAsync(CreateServerAuthOptions(_certificate), handshakeCts.Token);

                    var hello = await LanJson.ReadAsync<LanHello>(ssl, handshakeCts.Token);
                    if (hello is null || hello.Kind != LanProtocol.Kind || hello.ProtocolVersion != LanProtocol.Version)
                    {
                        await RejectAsync(ssl, candidate, "Incompatible client.");
                        continue;
                    }

                    bool reconnect = _hasGuest && IsValidReconnectToken(hello.ReconnectToken);
                    if (_hasGuest && !reconnect)
                    {
                        await RejectAsync(ssl, candidate, "Game already in progress.");
                        continue;
                    }

                    string guestName;
                    if (!reconnect)
                    {
                        if (_pin is not null && !string.Equals(_pin, (hello.Pin ?? string.Empty).Trim(), StringComparison.Ordinal))
                        {
                            await RejectAsync(ssl, candidate, "Invalid PIN.");
                            continue;
                        }

                        guestName = string.IsNullOrWhiteSpace(hello.PlayerName) ? "Guest" : hello.PlayerName.Trim();
                        if (guestName.Length > LanProtocol.MaxGuestNameLength)
                        {
                            await RejectAsync(ssl, candidate, "Invalid player name.");
                            continue;
                        }

                        if (!await ApproveJoinAsync(guestName))
                        {
                            await RejectAsync(ssl, candidate, "Host rejected the connection.");
                            continue;
                        }

                        _guestName = guestName;
                        _guestToken = GenerateReconnectToken();
                    }
                    else
                    {
                        guestName = _guestName ?? "Guest";
                    }

                    Guid gameId;
                    if (reconnect && _gameReady.Task.IsCompletedSuccessfully)
                    {
                        gameId = _gameReady.Task.Result;
                    }
                    else
                    {
                        if (!reconnect)
                            _guestHello.TrySetResult(guestName);
                        // Wait until host creates the game (so we can include real gameId).
                        gameId = await _gameReady.Task.WaitAsync(_cts.Token);
                    }

                    using var welcomeCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                    welcomeCts.CancelAfter(LanProtocol.WelcomeTimeout);
                    await LanJson.WriteAsync(ssl, new LanWelcome
                    {
                        Ok = true,
                        GameId = gameId,
                        PlayerIndex = 1,
                        HostName = _hostName,
                        GuestName = guestName,
                        ReconnectToken = _guestToken,
                        CertificateAuthTag = string.IsNullOrEmpty(_pin)
                            ? null
                            : LanCertificateAuth.ComputeTag(_certificate.RawData, _pin),
                        HostFingerprint = CertificateCode
                    }, welcomeCts.Token);

                    if (!reconnect)
                        _hasGuest = true;

                    var session = new ActiveSession(candidate, ssl);
                    candidate = null;
                    ssl = null;
                    StartSession(session);
                }
                catch (OperationCanceledException) when (_cts.IsCancellationRequested)
                {
                    return;
                }
                catch
                {
                    try { ssl?.Dispose(); } catch { }
                    try { candidate?.Close(); } catch { }
                    if (_cts.IsCancellationRequested) return;
                    // Bad probe or disconnected client: keep listening for a valid guest/reconnect.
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

    private static async Task RejectAsync(SslStream stream, TcpClient candidate, string error)
    {
        try
        {
            using var timeout = new CancellationTokenSource(LanProtocol.RejectTimeout);
            await LanJson.WriteAsync(stream, new LanWelcome { Ok = false, Error = error }, timeout.Token);
        }
        catch
        {
            // Client may already be gone.
        }
        finally
        {
            try { await stream.DisposeAsync(); } catch { }
            try { candidate.Close(); } catch { }
        }
    }

    private async Task<bool> ApproveJoinAsync(string guestName)
    {
        if (_approveJoin is null) return true;

        try
        {
            using var approvalCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            approvalCts.CancelAfter(LanProtocol.ApprovalTimeout);
            return await _approveJoin(new LanJoinRequest(guestName)).WaitAsync(approvalCts.Token);
        }
        catch
        {
            return false;
        }
    }

    private static string GenerateReconnectToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    private bool IsValidReconnectToken(string? token)
    {
        string? expected = _guestToken;
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(expected)) return false;
        byte[] providedBytes = Encoding.UTF8.GetBytes(token);
        byte[] expectedBytes = Encoding.UTF8.GetBytes(expected);
        return providedBytes.Length == expectedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes);
    }

    private void StartSession(ActiveSession session)
    {
        ActiveSession? previous;
        lock (_sessionSync)
        {
            previous = _activeSession;
            _activeSession = session;
        }

        CloseSession(previous);
        session.Task = Task.Run(() => RunSessionAsync(session));
    }

    private static void CloseSession(ActiveSession? session)
    {
        if (session is null) return;
        try { session.Cts.Cancel(); } catch { }
        try { session.Stream.Dispose(); } catch { }
        try { session.Client.Close(); } catch { }
    }

    private async Task RunSessionAsync(ActiveSession session)
    {
        CancellationToken ct = session.Cts.Token;
        try
        {
            int requestCount = 0;
            long windowStart = Environment.TickCount64;
            while (!ct.IsCancellationRequested)
            {
                LanRequest? request;
                try
                {
                    using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    // The guest sends a heartbeat on a fixed interval; allow a few missed beats.
                    readCts.CancelAfter(LanProtocol.ReadTimeout);
                    request = await LanJson.ReadAsync<LanRequest>(session.Stream, readCts.Token);
                }
                catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or OperationCanceledException)
                {
                    break;
                }

                if (request is null) break;

                long now = Environment.TickCount64;
                if (now - windowStart >= LanProtocol.RateLimitWindowMs)
                {
                    windowStart = now;
                    requestCount = 0;
                }

                if (++requestCount > LanProtocol.MaxRequestsPerSecond)
                {
                    await TryWriteAsync(session.Stream, Error(request, "Too many requests."), ct);
                    break;
                }

                LanResponse response;
                long started = Environment.TickCount64;
                await _handleGate.WaitAsync(ct);
                try
                {
                    response = await HandleAsync(request);
                }
                finally
                {
                    _handleGate.Release();
                }

                if (_requestLog is not null)
                {
                    _ = _requestLog.AppendAsync(
                        request.Id,
                        request.Method.ToString(),
                        response.Ok,
                        Environment.TickCount64 - started);
                }

                if (!await TryWriteAsync(session.Stream, response, ct))
                    break;
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            lock (_sessionSync)
            {
                if (ReferenceEquals(_activeSession, session))
                    _activeSession = null;
            }
            session.Dispose();
        }
    }

    private static async Task<bool> TryWriteAsync(Stream stream, LanResponse response, CancellationToken ct)
    {
        try
        {
            using var writeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            writeCts.CancelAfter(LanProtocol.WriteTimeout);
            await LanJson.WriteAsync(stream, response, writeCts.Token);
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException or ObjectDisposedException)
        {
            return false;
        }
    }

    private async Task<LanResponse> HandleAsync(LanRequest request)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(request.Id) || request.Id.Length > LanProtocol.MaxRequestIdLength)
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

        ActiveSession? active;
        lock (_sessionSync)
        {
            active = _activeSession;
            _activeSession = null;
        }
        CloseSession(active);

        if (_acceptTask is not null)
        {
            try { await _acceptTask; } catch { }
        }
        if (active?.Task is not null)
        {
            try { await active.Task; } catch { }
        }

        _certificate.Dispose();
        _handleGate.Dispose();
        _cts.Dispose();
    }

    private sealed class ActiveSession
    {
        public ActiveSession(TcpClient client, SslStream stream)
        {
            Client = client;
            Stream = stream;
            Cts = new CancellationTokenSource();
        }

        public TcpClient Client { get; }
        public SslStream Stream { get; }
        public CancellationTokenSource Cts { get; }
        public Task? Task { get; set; }

        public void Dispose()
        {
            try { Cts.Cancel(); } catch { }
            try { Stream.Dispose(); } catch { }
            try { Client.Dispose(); } catch { }
            try { Cts.Dispose(); } catch { }
        }
    }
}
