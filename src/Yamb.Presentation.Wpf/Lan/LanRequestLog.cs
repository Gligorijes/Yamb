using Yamb.Infrastructure.Telemetry;

namespace Yamb.Presentation.Wpf.Lan;

/// <summary>Structured local JSONL log for LAN requests, correlated by protocol request Id.</summary>
public sealed class LanRequestLog
{
    private readonly JsonlEventLog _log;

    public LanRequestLog(string path, int maxLines = 5000)
    {
        _log = new JsonlEventLog(path, maxLines);
    }

    public Task AppendAsync(
        string requestId,
        string method,
        bool ok,
        long durationMs,
        CancellationToken cancellationToken = default) =>
        _log.AppendAsync(new
        {
            Type = "lan_request",
            RequestId = requestId,
            Method = method,
            Ok = ok,
            DurationMs = Math.Max(0, durationMs),
            TimestampUtc = DateTime.UtcNow
        }, cancellationToken);
}
