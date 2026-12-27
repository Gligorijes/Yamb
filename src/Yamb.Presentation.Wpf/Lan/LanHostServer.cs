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
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;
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
    public const int MaxPendingHandshakes = 8;
    public const int MaxPinAttempts = 5;
    public static readonly TimeSpan DefaultPinLockoutDuration = TimeSpan.FromSeconds(30);

    private sealed class PinAttemptState
    {
        public int Failures { get; set; }
        public DateTime? LockedUntilUtc { get; set; }
    }

    private readonly IGameService _gameService;
    private readonly string _hostName;
    private readonly string? _pin;
    private readonly Func<LanJoinRequest, Task<bool>>? _approveJoin;
    private readonly TimeSpan _joinApprovalTimeout;
    private readonly TimeSpan _pinLockoutDuration;
    private readonly TcpListener _listener;
    private readonly X509Certificate2 _certificate;
    private readonly CancellationTokenSource _cts = new();
    private readonly LanRequestLog? _requestLog;
    private readonly TaskCompletionSource<string> _guestHello = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<Guid> _gameReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _handleGate = new(1, 1);
    private readonly object _sessionSync = new();
    private readonly object _gameSync = new();
    private readonly object _pinSync = new();
    private readonly object _handshakeSync = new();
    private readonly Dictionary<IPAddress, PinAttemptState> _pinAttempts = new();
    private readonly List<Task> _handshakeTasks = new();
    private readonly string _reconnectToken = GenerateReconnectToken();
    private LanDiscoveryAnnouncer? _announcer;
    private Task? _acceptTask;
    private ActiveSession? _activeSession;
    private Guid _gameId;
    private string _guestName = "Guest";
    private int _pendingHandshakes;
    private int _pendingJoin;
    private volatile bool _hasGuest;

    public LanHostServer(
        IGameService gameService,
        string hostName,
        string? pin = null,
        Func<LanJoinRequest, Task<bool>>? approveJoin = null,
        string? logPath = null,
        TimeSpan? joinApprovalTimeout = null,
        TimeSpan? pinLockoutDuration = null)
    {
        _gameService = gameService;
        _hostName = Player.NormalizeName(hostName);
        _pin = string.IsNullOrWhiteSpace(pin) ? null : pin.Trim();
        _approveJoin = approveJoin;
        _requestLog = string.IsNullOrWhiteSpace(logPath) ? null : new LanRequestLog(logPath);
        _joinApprovalTimeout = joinApprovalTimeout ?? LanProtocol.ApprovalTimeout;
        _pinLockoutDuration = pinLockoutDuration ?? DefaultPinLockoutDuration;
        _certificate = CreateCertificate();
        CertificateCode = LanCertificateAuth.CertificateCode(_certificate.RawData);
        _listener = new TcpListener(IPAddress.Any, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
    }

    public int Port { get; }
    public string CertificateCode { get; }
    public Task<string> GuestHello => _guestHello.Task;

    /// <summary>Raised when the guest connects or drops so the host UI can show a status.</summary>
    public event Action<bool>? GuestConnectionChanged;

    /// <summary>Raised when the guest asks for a rematch; the host UI starts the new game.</summary>
    public event Action? RematchRequested;

    public Guid CurrentGameId
    {
        get
        {
            lock (_gameSync) return _gameId;
        }
    }

    public bool IsGuestConnected => _activeSession is not null;

    public void Start()
    {
        _acceptTask = Task.Run(AcceptLoopAsync);
        _announcer = new LanDiscoveryAnnouncer(_hostName, Port);
        _announcer.Start();
    }

    public void SetGame(Guid gameId)
    {
        lock (_gameSync)
        {
            _gameId = gameId;
        }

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
                TcpClient candidate;
                try
                {
                    candidate = await _listener.AcceptTcpClientAsync(_cts.Token);
                }
                catch (OperationCanceledException) when (_cts.IsCancellationRequested)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (SocketException) when (_cts.IsCancellationRequested)
                {
                    return;
                }
                catch (SocketException)
                {
                    continue;
                }

                // Every handshake runs in its own task so a slow probe or a join waiting
                // for approval cannot block the real guest (or a reconnect).
                int pending = Interlocked.Increment(ref _pendingHandshakes);
                bool overLimit = pending > MaxPendingHandshakes;
                Task task = Task.Run(() => HandleCandidateAsync(candidate, overLimit));
                lock (_handshakeSync) _handshakeTasks.Add(task);
                _ = task.ContinueWith(
                    completed =>
                    {
                        lock (_handshakeSync) _handshakeTasks.Remove(completed);
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            AppLog.Write("LAN accept loop", ex);
            _guestHello.TrySetException(ex);
            _gameReady.TrySetException(ex);
        }
    }

    private async Task HandleCandidateAsync(TcpClient candidate, bool overLimit)
    {
        SslStream? stream = null;
        bool handedOff = false;
        try
        {
            stream = new SslStream(candidate.GetStream(), leaveInnerStreamOpen: false);
            LanHello? hello;
            using (var handshakeCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token))
            {
                handshakeCts.CancelAfter(overLimit ? TimeSpan.FromSeconds(3) : LanProtocol.HelloTimeout);
                await stream.AuthenticateAsServerAsync(CreateServerAuthOptions(_certificate), handshakeCts.Token);
            }

            using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token))
            {
                readCts.CancelAfter(overLimit ? TimeSpan.FromSeconds(2) : LanProtocol.HelloTimeout);
                hello = await LanJson.ReadAsync<LanHello>(stream, readCts.Token);
            }

            if (hello is null || hello.Kind != LanProtocol.Kind || hello.ProtocolVersion != LanProtocol.Version)
            {
                await RejectAsync(stream, _cts.Token, LanErrorCode.IncompatibleClient);
                return;
            }

            if (overLimit)
            {
                await RejectAsync(stream, _cts.Token, LanErrorCode.HostBusy);
                return;
            }

            bool reconnect = _hasGuest && IsValidReconnectToken(hello.ReconnectToken);
            if (_hasGuest && !reconnect)
            {
                await RejectAsync(stream, _cts.Token, LanErrorCode.HostBusy);
                return;
            }

            string guestName;
            if (!reconnect)
            {
                IPAddress remoteIp = (candidate.Client.RemoteEndPoint as IPEndPoint)?.Address ?? IPAddress.None;
                if (IsPinLocked(remoteIp))
                {
                    await RejectAsync(stream, _cts.Token, LanErrorCode.TooManyAttempts);
                    return;
                }

                if (_pin is not null && !FixedTimeEqualsText(_pin, (hello.Pin ?? string.Empty).Trim()))
                {
                    RecordPinFailure(remoteIp);
                    await RejectAsync(stream, _cts.Token, LanErrorCode.BadPin);
                    return;
                }

                ResetPinAttempts(remoteIp);

                try
                {
                    guestName = Player.NormalizeName(hello.PlayerName);
                }
                catch (DomainException)
                {
                    await RejectAsync(stream, _cts.Token, LanErrorCode.InvalidName);
                    return;
                }

                if (string.Equals(guestName, _hostName, StringComparison.OrdinalIgnoreCase))
                {
                    await RejectAsync(stream, _cts.Token, LanErrorCode.NameTaken);
                    return;
                }

                // Reserve the single join slot before awaiting host approval so a slow
                // approval cannot be bypassed by a second simultaneous join attempt.
                bool reserved = false;
                lock (_sessionSync)
                {
                    if (!_hasGuest && _pendingJoin == 0)
                    {
                        _pendingJoin++;
                        reserved = true;
                    }
                }

                if (!reserved)
                {
                    await RejectAsync(stream, _cts.Token, LanErrorCode.HostBusy);
                    return;
                }

                bool accepted = false;
                try
                {
                    accepted = await ApproveJoinAsync(guestName);
                }
                finally
                {
                    lock (_sessionSync)
                    {
                        _pendingJoin--;
                        if (accepted)
                        {
                            _guestName = guestName;
                            _hasGuest = true;
                        }
                    }
                }

                if (!accepted)
                {
                    await RejectAsync(stream, _cts.Token, LanErrorCode.HostRejected);
                    return;
                }

                _guestHello.TrySetResult(guestName);
            }
            else
            {
                lock (_sessionSync) guestName = _guestName;
            }

            Guid gameId = await WaitForGameReadyAsync();
            using (var welcomeCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token))
            {
                welcomeCts.CancelAfter(LanProtocol.WelcomeTimeout);
                await LanJson.WriteAsync(stream, new LanWelcome
                {
                    Ok = true,
                    GameId = gameId,
                    PlayerIndex = 1,
                    HostName = _hostName,
                    GuestName = guestName,
                    ReconnectToken = _reconnectToken,
                    CertificateAuthTag = string.IsNullOrEmpty(_pin)
                        ? null
                        : LanCertificateAuth.ComputeTag(_certificate.RawData, _pin),
                    HostFingerprint = CertificateCode
                }, welcomeCts.Token);
            }

            var session = new ActiveSession(candidate, stream);
            candidate = null!;
            stream = null;
            handedOff = true;
            StartSession(session);
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is IOException or SocketException or AuthenticationException or JsonException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
        {
            // Bad probe or disconnected client: keep listening for a valid guest/reconnect.
        }
        catch (Exception ex)
        {
            AppLog.Write("LAN handshake", ex);
        }
        finally
        {
            if (!handedOff)
            {
                if (stream is not null)
                {
                    try { await stream.DisposeAsync(); } catch { }
                }
                try { candidate?.Close(); } catch { }
            }
            Interlocked.Decrement(ref _pendingHandshakes);
        }
    }

    private async Task<Guid> WaitForGameReadyAsync()
    {
        lock (_gameSync)
        {
            if (_gameId != Guid.Empty) return _gameId;
        }

        return await _gameReady.Task.WaitAsync(_cts.Token);
    }

    private async Task<bool> ApproveJoinAsync(string guestName)
    {
        if (_approveJoin is null) return true;

        try
        {
            using var approvalCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            approvalCts.CancelAfter(_joinApprovalTimeout);
            return await _approveJoin(new LanJoinRequest(guestName)).WaitAsync(approvalCts.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
        {
            return false;
        }
        catch (Exception ex)
        {
            AppLog.Write("LAN join approval", ex);
            return false;
        }
    }

    private bool IsPinLocked(IPAddress address)
    {
        lock (_pinSync)
        {
            if (!_pinAttempts.TryGetValue(address, out var state)) return false;
            if (state.LockedUntilUtc is { } until && until > DateTime.UtcNow) return true;
            if (state.LockedUntilUtc is not null) _pinAttempts.Remove(address);
            return false;
        }
    }

    private void RecordPinFailure(IPAddress address)
    {
        lock (_pinSync)
        {
            if (!_pinAttempts.TryGetValue(address, out var state))
            {
                state = new PinAttemptState();
                _pinAttempts[address] = state;
            }

            state.Failures++;
            if (state.Failures >= MaxPinAttempts)
                state.LockedUntilUtc = DateTime.UtcNow + _pinLockoutDuration;
        }
    }

    private void ResetPinAttempts(IPAddress address)
    {
        lock (_pinSync)
        {
            _pinAttempts.Remove(address);
        }
    }

    internal void SimulateGuestDisconnectForTests()
    {
        ActiveSession? active;
        lock (_sessionSync)
        {
            active = _activeSession;
            _activeSession = null;
        }
        CloseSession(active);
    }

    private static string GenerateReconnectToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    private bool IsValidReconnectToken(string? token)
    {
        if (string.IsNullOrEmpty(token)) return false;
        return FixedTimeEqualsText(token, _reconnectToken);
    }

    private static bool FixedTimeEqualsText(string left, string right)
    {
        byte[] leftHash = SHA256.HashData(Encoding.UTF8.GetBytes(left));
        byte[] rightHash = SHA256.HashData(Encoding.UTF8.GetBytes(right));
        return CryptographicOperations.FixedTimeEquals(leftHash, rightHash);
    }

    private async Task RejectAsync(SslStream stream, CancellationToken ct, LanErrorCode code, TimeSpan? timeout = null)
    {
        try
        {
            using var rejectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            rejectCts.CancelAfter(timeout ?? LanProtocol.RejectTimeout);
            await LanJson.WriteAsync(stream, new LanWelcome
            {
                Ok = false,
                ErrorCode = code,
                Error = LanException.DefaultMessage(code)
            }, rejectCts.Token);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            // Candidate may have disconnected during the handshake.
        }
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
        bool connectedNotified = false;
        try
        {
            try { GuestConnectionChanged?.Invoke(true); connectedNotified = true; }
            catch (Exception ex) { AppLog.Write("LAN guest connected event", ex); }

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
                catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or OperationCanceledException or ObjectDisposedException)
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
                    await TryWriteAsync(session.Stream, Error(request, LanErrorCode.InvalidRequest, "Too many requests."), ct);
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
            bool current = false;
            lock (_sessionSync)
            {
                if (ReferenceEquals(_activeSession, session))
                {
                    _activeSession = null;
                    current = true;
                }
            }
            session.Dispose();
            if (connectedNotified && current)
            {
                try { GuestConnectionChanged?.Invoke(false); }
                catch (Exception ex) { AppLog.Write("LAN guest disconnected event", ex); }
            }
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
                return Error(request, LanErrorCode.InvalidRequest, "Invalid request id.");

            if (!Enum.IsDefined(request.Method))
                return Error(request, LanErrorCode.UnknownRequest);

            if (request.Method == LanMethod.Ping)
                return new LanResponse { Id = request.Id, Ok = true };

            Guid currentGameId = CurrentGameId;
            if (request.Method == LanMethod.GetSession)
            {
                if (currentGameId == Guid.Empty)
                    return Error(request, LanErrorCode.NoGame);
                return new LanResponse { Id = request.Id, Ok = true, CurrentGameId = currentGameId };
            }

            if (request.Method == LanMethod.RequestRematch)
            {
                if (currentGameId == Guid.Empty || request.GameId != currentGameId)
                    return Error(request, LanErrorCode.InvalidGame);

                try { RematchRequested?.Invoke(); }
                catch (Exception ex) { AppLog.Write("LAN rematch event", ex); }
                return new LanResponse { Id = request.Id, Ok = true };
            }

            if (currentGameId == Guid.Empty || request.GameId != currentGameId)
                return Error(request, LanErrorCode.InvalidGame);

            // Host is authoritative: guest is always player index 1.
            const int guestIndex = 1;

            switch (request.Method)
            {
                case LanMethod.GetGame:
                    return Ok(request, await _gameService.GetGameAsync(request.GameId));
                case LanMethod.RollDice:
                    return Ok(request, await _gameService.RollDiceAsync(request.GameId, guestIndex));
                case LanMethod.ToggleHold:
                    if (request.DieIndex is < 0 or > 5)
                        return Error(request, LanErrorCode.InvalidRequest, "Invalid die index.");
                    return Ok(request, await _gameService.ToggleHoldAsync(request.GameId, guestIndex, request.DieIndex));
                case LanMethod.Announce:
                    if (!Enum.IsDefined(request.Row))
                        return Error(request, LanErrorCode.InvalidRequest, "Invalid row.");
                    return Ok(request, await _gameService.AnnounceAsync(request.GameId, guestIndex, request.Row));
                case LanMethod.WriteScore:
                    if (!Enum.IsDefined(request.Column) || !Enum.IsDefined(request.Row))
                        return Error(request, LanErrorCode.InvalidRequest, "Invalid move.");
                    return Ok(request, await _gameService.WriteScoreAsync(request.GameId, guestIndex, request.Column, request.Row));
                case LanMethod.GetAvailableMoves:
                    return Moves(request, await _gameService.GetAvailableMovesAsync(request.GameId, guestIndex));
                case LanMethod.GetAnnouncementCandidates:
                    return Moves(request, await _gameService.GetAnnouncementCandidatesAsync(request.GameId, guestIndex));
                case LanMethod.PreviewScore:
                    if (!Enum.IsDefined(request.Row))
                        return Error(request, LanErrorCode.InvalidRequest, "Invalid row.");
                    return Score(request, await _gameService.PreviewScoreAsync(request.GameId, guestIndex, request.Row));
                default:
                    return Error(request, LanErrorCode.UnknownRequest);
            }
        }
        catch (GameException ex)
        {
            LanErrorCode code = ex.Code switch
            {
                GameErrorCode.GameNotFound => LanErrorCode.GameNotFound,
                GameErrorCode.InvalidState => LanErrorCode.InvalidState,
                GameErrorCode.InvalidRequest => LanErrorCode.InvalidRequest,
                _ => LanErrorCode.InvalidState
            };
            return new LanResponse { Id = request.Id, Ok = false, ErrorCode = code, Error = ex.Message };
        }
        catch (DomainException ex)
        {
            LanErrorCode code = ex.Code == DomainErrorCode.GameOver ? LanErrorCode.GameOver : LanErrorCode.InvalidMove;
            return new LanResponse { Id = request.Id, Ok = false, ErrorCode = code, Error = ex.Message };
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return Error(request, LanErrorCode.InvalidRequest);
        }
        catch (Exception ex)
        {
            // Never leak internal exception details to the guest; keep them in
            // the host's local diagnostics log instead.
            AppLog.Write($"LAN request {request.Method}", ex);
            return Error(request, LanErrorCode.ServerError);
        }
    }

    private static LanResponse Ok(LanRequest request, GameDto game) =>
        new() { Id = request.Id, Ok = true, Game = game };

    private static LanResponse Moves(LanRequest request, IReadOnlyList<AvailableMoveDto> moves) =>
        new() { Id = request.Id, Ok = true, Moves = moves.ToList() };

    private static LanResponse Score(LanRequest request, int score) =>
        new() { Id = request.Id, Ok = true, PreviewScore = score };

    private static LanResponse Error(LanRequest request, LanErrorCode code, string? message = null) =>
        new()
        {
            Id = request.Id,
            Ok = false,
            ErrorCode = code,
            Error = message ?? LanException.DefaultMessage(code)
        };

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

        if (_announcer is not null)
        {
            try { await _announcer.DisposeAsync(); } catch (Exception ex) { AppLog.Write("LAN announcer dispose", ex); }
        }

        if (_acceptTask is not null)
        {
            try { await _acceptTask; } catch { }
        }

        Task[] pending;
        lock (_handshakeSync) pending = _handshakeTasks.ToArray();
        if (pending.Length > 0)
        {
            try { await Task.WhenAll(pending); } catch { }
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
