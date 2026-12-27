using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace Yamb.Presentation.Wpf.Lan;

public sealed class LanClientConnection : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly string _host;
    private readonly int _port;
    private readonly string _playerName;
    private readonly string? _pin;

    private TcpClient _client;
    private SslStream _stream;
    private string? _reconnectToken;
    private Guid _gameId;
    private Task? _heartbeatTask;
    private volatile bool _broken;
    private int _disposed;

    private LanClientConnection(
        TcpClient client,
        SslStream stream,
        string host,
        int port,
        string playerName,
        string? pin)
    {
        _client = client;
        _stream = stream;
        _host = host;
        _port = port;
        _playerName = playerName;
        _pin = pin;
    }

    public bool IsBroken => _broken;

    public static async Task<(LanClientConnection Connection, LanWelcome Welcome)> ConnectAsync(
        string host,
        int port,
        string playerName,
        string? pin,
        CancellationToken ct,
        string? reconnectToken = null)
    {
        var client = new TcpClient();
        SslStream? stream = null;
        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(LanProtocol.ConnectTimeout);
        try
        {
            await client.ConnectAsync(host, port, connectCts.Token);
            stream = await OpenTlsAsync(client, host, playerName, pin, reconnectToken, connectCts.Token);

            // Host may take a moment to accept/reject the guest; allow a longer read here.
            using var welcomeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            welcomeCts.CancelAfter(LanProtocol.WelcomeReadTimeout);
            var welcome = await LanJson.ReadAsync<LanWelcome>(stream, welcomeCts.Token)
                ?? throw new LanException(LanErrorCode.NoResponse, "Host did not respond.");
            if (!welcome.Ok)
                throw Rejection(welcome);
            if (!LanCertificateAuth.Verify(stream.RemoteCertificate?.GetRawCertData(), pin, welcome.CertificateAuthTag))
                throw new LanException(LanErrorCode.BadPin, "Host authentication failed. Check the PIN.");

            var connection = new LanClientConnection(client, stream, host, port, playerName, pin)
            {
                _gameId = welcome.GameId,
                _reconnectToken = welcome.ReconnectToken
            };
            client = null!;
            stream = null;
            connection._heartbeatTask = Task.Run(() => connection.HeartbeatLoopAsync(connection._lifetime.Token));
            return (connection, welcome);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await CleanupAsync(stream, client);
            throw;
        }
        catch (LanException)
        {
            await CleanupAsync(stream, client);
            throw;
        }
        catch (OperationCanceledException ex)
        {
            await CleanupAsync(stream, client);
            throw new LanException(LanErrorCode.NoResponse, "Host did not respond.", ex);
        }
        catch (JsonException ex)
        {
            await CleanupAsync(stream, client);
            throw new LanException(LanErrorCode.InvalidMessage, "Invalid LAN message.", ex);
        }
        catch (IOException ex) when (IsInvalidMessage(ex))
        {
            await CleanupAsync(stream, client);
            throw new LanException(LanErrorCode.InvalidMessage, "Invalid LAN message.", ex);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or AuthenticationException)
        {
            await CleanupAsync(stream, client);
            throw new LanException(LanErrorCode.ConnectionClosed, "LAN connection closed.", ex);
        }
        catch
        {
            await CleanupAsync(stream, client);
            throw;
        }
    }

    private static async Task CleanupAsync(SslStream? stream, TcpClient? client)
    {
        if (stream is not null)
        {
            try { await stream.DisposeAsync(); } catch { }
        }
        try { client?.Dispose(); } catch { }
    }

    private static async Task<SslStream> OpenTlsAsync(
        TcpClient client,
        string host,
        string playerName,
        string? pin,
        string? reconnectToken,
        CancellationToken ct)
    {
        var stream = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
        try
        {
            await stream.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = host,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                // LAN hosts use an ephemeral self-signed certificate; TLS still protects
                // the traffic from passive sniffing on the local network and the host
                // authenticates itself with the certificate-bound PIN tag or verification code.
                RemoteCertificateValidationCallback = static (_, _, _, _) => true
            }, ct);

            await LanJson.WriteAsync(stream, new LanHello
            {
                Kind = LanProtocol.Kind,
                ProtocolVersion = LanProtocol.Version,
                PlayerName = playerName,
                Pin = pin,
                ReconnectToken = reconnectToken
            }, ct);
            return stream;
        }
        catch
        {
            try { await stream.DisposeAsync(); } catch { }
            throw;
        }
    }

    public async Task<LanResponse> SendAsync(LanRequest request, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_disposed != 0)
                throw new ObjectDisposedException(nameof(LanClientConnection));

            if (_broken && !await ReconnectLockedAsync(ct))
                throw new LanException(LanErrorCode.ConnectionClosed);

            try
            {
                return await ExchangeLockedAsync(request, ct);
            }
            catch (Exception ex) when (IsTransportFailure(ex) && !ct.IsCancellationRequested)
            {
                _broken = true;
                bool reconnected = await ReconnectLockedAsync(ct);

                // Mutating methods are never replayed: the host may already have applied
                // the move before the response was lost. Restore the connection so the UI
                // can resync, then report the uncertain outcome.
                if (!CanRetryAfterReconnect(request.Method))
                    throw new LanRequestOutcomeUnknownException(request.Method);

                if (!reconnected)
                    throw new LanException(LanErrorCode.ConnectionClosed, null, ex);

                try
                {
                    return await ExchangeLockedAsync(request, ct);
                }
                catch (Exception retryEx) when (IsTransportFailure(retryEx) && !ct.IsCancellationRequested)
                {
                    _broken = true;
                    throw new LanException(LanErrorCode.ConnectionClosed, null, retryEx);
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<LanResponse> ExchangeLockedAsync(LanRequest request, CancellationToken ct)
    {
        using var ioCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        ioCts.CancelAfter(LanProtocol.ClientIoTimeout);
        try
        {
            await LanJson.WriteAsync(_stream, request, ioCts.Token);
            var response = await LanJson.ReadAsync<LanResponse>(_stream, ioCts.Token)
                ?? throw new LanException(LanErrorCode.NoResponse, "No response from host.");
            if (!string.Equals(response.Id, request.Id, StringComparison.Ordinal))
            {
                _broken = true;
                throw new LanException(LanErrorCode.InvalidMessage, "Unexpected LAN response.");
            }
            return response;
        }
        catch (JsonException ex)
        {
            _broken = true;
            throw new LanException(LanErrorCode.InvalidMessage, "Invalid LAN message.", ex);
        }
        catch (IOException ex) when (IsInvalidMessage(ex))
        {
            _broken = true;
            throw new LanException(LanErrorCode.InvalidMessage, "Invalid LAN message.", ex);
        }
    }

    private async Task<bool> ReconnectLockedAsync(CancellationToken ct)
    {
        if (string.IsNullOrEmpty(_reconnectToken)) return false;

        for (int attempt = 0; attempt < LanProtocol.ReconnectAttempts; attempt++)
        {
            if (ct.IsCancellationRequested) return false;
            TcpClient? client = null;
            SslStream? stream = null;
            try
            {
                client = new TcpClient();
                using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                connectCts.CancelAfter(LanProtocol.ReconnectConnectTimeout);
                await client.ConnectAsync(_host, _port, connectCts.Token);
                stream = await OpenTlsAsync(client, _host, _playerName, _pin, _reconnectToken, connectCts.Token);

                using var welcomeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                welcomeCts.CancelAfter(LanProtocol.WelcomeTimeout);
                var welcome = await LanJson.ReadAsync<LanWelcome>(stream, welcomeCts.Token);
                if (welcome is null || !welcome.Ok)
                    throw new InvalidOperationException(welcome?.Error ?? "Reconnect rejected.");
                if (!LanCertificateAuth.Verify(stream.RemoteCertificate?.GetRawCertData(), _pin, welcome.CertificateAuthTag))
                    throw new InvalidOperationException("Host authentication failed. Check the PIN.");

                var oldClient = _client;
                var oldStream = _stream;
                _client = client;
                _stream = stream;
                client = null;
                stream = null;
                _gameId = welcome.GameId;
                _reconnectToken = welcome.ReconnectToken ?? _reconnectToken;
                _broken = false;
                try { await oldStream.DisposeAsync(); } catch { }
                try { oldClient.Dispose(); } catch { }
                return true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await CleanupAsync(stream, client);
                return false;
            }
            catch (Exception ex) when (IsTransportFailure(ex) || ex is InvalidOperationException or JsonException)
            {
                await CleanupAsync(stream, client);
                if (ct.IsCancellationRequested) return false;
                if (attempt + 1 < LanProtocol.ReconnectAttempts)
                {
                    try { await Task.Delay(LanProtocol.ReconnectDelay * (attempt + 1), ct); }
                    catch (OperationCanceledException) { return false; }
                }
            }
        }

        return false;
    }

    // Read-only requests are safe to replay after reconnect. Mutating requests are not.
    private static bool CanRetryAfterReconnect(LanMethod method) =>
        method is LanMethod.Ping or LanMethod.GetGame or LanMethod.GetAvailableMoves
            or LanMethod.GetAnnouncementCandidates or LanMethod.GetSession or LanMethod.PreviewScore;

    private static bool IsTransportFailure(Exception ex) =>
        ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException;

    private static bool IsInvalidMessage(IOException ex) =>
        ex.Message.StartsWith("Invalid LAN message", StringComparison.Ordinal) ||
        ex.Message.StartsWith("LAN message is too large", StringComparison.Ordinal);

    private static LanException Rejection(LanWelcome welcome)
    {
        LanErrorCode code = welcome.ErrorCode != LanErrorCode.None
            ? welcome.ErrorCode
            : LanException.FromLegacyMessage(welcome.Error);
        if (code == LanErrorCode.None) code = LanErrorCode.HostRejected;
        return new LanException(code, welcome.Error);
    }

    private async Task HeartbeatLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(LanProtocol.HeartbeatInterval, ct);
                if (_disposed != 0) break;

                try
                {
                    var response = await SendAsync(new LanRequest
                    {
                        Method = LanMethod.Ping,
                        GameId = _gameId
                    }, ct);
                    if (!response.Ok) _broken = true;
                }
                catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException or InvalidOperationException or LanException)
                {
                    if (ct.IsCancellationRequested) break;
                    _broken = true;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    internal void SimulateDisconnectForTests()
    {
        _broken = true;
        try { _client.Client.Shutdown(SocketShutdown.Both); } catch { }
        try { _stream.Dispose(); } catch { }
        try { _client.Close(); } catch { }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _lifetime.Cancel();
        if (_heartbeatTask is not null)
        {
            try { await _heartbeatTask; } catch { }
        }
        _lifetime.Dispose();
        try { await _stream.DisposeAsync(); } catch { }
        try { _client.Dispose(); } catch { }
        _gate.Dispose();
    }
}
