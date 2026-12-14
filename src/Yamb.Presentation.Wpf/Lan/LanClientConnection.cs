using System.IO;
using System.Net.Sockets;

namespace Yamb.Presentation.Wpf.Lan;

public sealed class LanClientConnection : IAsyncDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private Guid _gameId;
    private Task? _heartbeatTask;
    private volatile bool _broken;
    private int _disposed;

    private LanClientConnection(TcpClient client)
    {
        _client = client;
        _stream = client.GetStream();
        _client.ReceiveTimeout = LanProtocol.ClientSocketTimeoutMs;
        _client.SendTimeout = LanProtocol.ClientSocketTimeoutMs;
    }

    public bool IsBroken => _broken;

    public static async Task<(LanClientConnection Connection, LanWelcome Welcome)> ConnectAsync(
        string host,
        int port,
        string playerName,
        string? pin,
        CancellationToken ct)
    {
        var client = new TcpClient();
        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(LanProtocol.ConnectTimeout);
        await client.ConnectAsync(host, port, connectCts.Token);
        var connection = new LanClientConnection(client);
        try
        {
            await LanJson.WriteAsync(connection._stream, new LanHello
            {
                Kind = LanProtocol.Kind,
                ProtocolVersion = LanProtocol.Version,
                PlayerName = playerName,
                Pin = pin
            }, connectCts.Token);

            // Host may take a moment to accept/reject the guest; allow a longer read here.
            using var welcomeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            welcomeCts.CancelAfter(LanProtocol.WelcomeReadTimeout);
            var welcome = await LanJson.ReadAsync<LanWelcome>(connection._stream, welcomeCts.Token)
                ?? throw new InvalidOperationException("Host did not respond.");
            if (!welcome.Ok)
                throw new InvalidOperationException(welcome.Error ?? "Host rejected the connection.");

            connection._gameId = welcome.GameId;
            connection._heartbeatTask = Task.Run(() => connection.HeartbeatLoopAsync(connection._lifetime.Token));
            return (connection, welcome);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task<LanResponse> SendAsync(LanRequest request, CancellationToken ct = default)
    {
        if (_broken)
            throw new IOException("LAN connection is closed.");

        await _gate.WaitAsync(ct);
        try
        {
            if (_broken)
                throw new IOException("LAN connection is closed.");

            using var ioCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            ioCts.CancelAfter(LanProtocol.ClientIoTimeout);
            try
            {
                await LanJson.WriteAsync(_stream, request, ioCts.Token);
                var response = await LanJson.ReadAsync<LanResponse>(_stream, ioCts.Token)
                    ?? throw new IOException("No response from host.");
                if (!string.Equals(response.Id, request.Id, StringComparison.Ordinal))
                    throw new IOException("Unexpected LAN response.");
                return response;
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                _broken = true;
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task HeartbeatLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(LanProtocol.HeartbeatInterval, ct);
                if (_broken) break;

                var response = await SendAsync(new LanRequest
                {
                    Method = LanMethod.Ping,
                    GameId = _gameId
                }, ct);
                if (!response.Ok) break;
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException or InvalidOperationException)
        {
            if (!ct.IsCancellationRequested)
                _broken = true;
        }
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
        _client.Dispose();
        _gate.Dispose();
    }
}
