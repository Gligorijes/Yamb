using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Yamb.Presentation.Wpf.Lan;

public sealed record LanHostAdvertisement(string Name, string Address, int Port)
{
    public string Display => $"{Name} ({Address}:{Port})";
    public string AddressText => $"{Address}:{Port}";
}

/// <summary>
/// Small UDP responder that lets guests on the same LAN find hosted games without
/// typing the host address manually. Discovery is best effort only.
/// </summary>
public sealed class LanDiscoveryAnnouncer : IAsyncDisposable
{
    public const int DiscoveryPort = 47777;
    public const string Query = "yamb-discover-v1";
    private readonly string _hostName;
    private readonly int _tcpPort;
    private readonly CancellationTokenSource _cts = new();
    private UdpClient? _udp;
    private Task? _loop;

    public LanDiscoveryAnnouncer(string hostName, int tcpPort)
    {
        _hostName = hostName;
        _tcpPort = tcpPort;
    }

    public void Start()
    {
        try
        {
            _udp = new UdpClient();
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udp.EnableBroadcast = true;
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
            _loop = Task.Run(RunAsync);
        }
        catch (SocketException)
        {
            // Discovery is optional; the host can still share the address manually.
            _udp?.Dispose();
            _udp = null;
        }
    }

    private async Task RunAsync()
    {
        if (_udp is null) return;
        var payload = JsonSerializer.SerializeToUtf8Bytes(new LanDiscoveryReply
        {
            Name = _hostName,
            Port = _tcpPort
        });

        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var received = await _udp.ReceiveAsync(_cts.Token);
                string text = Encoding.UTF8.GetString(received.Buffer);
                if (!string.Equals(text.Trim(), Query, StringComparison.Ordinal)) continue;
                await _udp.SendAsync(payload, payload.Length, received.RemoteEndPoint);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { _udp?.Dispose(); } catch { }
        if (_loop is not null)
        {
            try { await _loop; } catch { }
        }
        _cts.Dispose();
    }

    private sealed class LanDiscoveryReply
    {
        public string Kind { get; set; } = "yamb-lan-host";
        public string Name { get; set; } = string.Empty;
        public int Port { get; set; }
    }
}

public static class LanDiscoveryClient
{
    public static async Task<IReadOnlyList<LanHostAdvertisement>> DiscoverAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var results = new Dictionary<string, LanHostAdvertisement>(StringComparer.Ordinal);
        using var udp = new UdpClient();
        udp.EnableBroadcast = true;
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
        byte[] query = Encoding.UTF8.GetBytes(LanDiscoveryAnnouncer.Query);

        try
        {
            await udp.SendAsync(query, query.Length, new IPEndPoint(IPAddress.Broadcast, LanDiscoveryAnnouncer.DiscoveryPort));
            await udp.SendAsync(query, query.Length, new IPEndPoint(IPAddress.Loopback, LanDiscoveryAnnouncer.DiscoveryPort));
        }
        catch (SocketException)
        {
            return Array.Empty<LanHostAdvertisement>();
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);
        while (!timeoutCts.IsCancellationRequested)
        {
            try
            {
                var received = await udp.ReceiveAsync(timeoutCts.Token);
                var reply = JsonSerializer.Deserialize<LanDiscoveryReply>(received.Buffer);
                if (reply is null || reply.Kind != "yamb-lan-host" ||
                    string.IsNullOrWhiteSpace(reply.Name) || reply.Port is <= 0 or > 65535)
                    continue;

                string address = received.RemoteEndPoint.Address.ToString();
                var advertisement = new LanHostAdvertisement(reply.Name.Trim(), address, reply.Port);
                results[advertisement.AddressText] = advertisement;
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (JsonException)
            {
            }
            catch (SocketException)
            {
                break;
            }
        }

        return results.Values.ToList();
    }

    private sealed class LanDiscoveryReply
    {
        public string Kind { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int Port { get; set; }
    }
}
