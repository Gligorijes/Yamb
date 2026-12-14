using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Yamb.Infrastructure.Telemetry;

/// <summary>
/// Small append-only JSONL log used for local analytics and domain events.
/// Telemetry is best-effort: a full disk or locked file never breaks a game.
/// </summary>
public sealed class JsonlEventLog
{
    private readonly string _path;
    private readonly int _maxLines;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ILogger _logger;
    private int _lineCount = -1;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public JsonlEventLog(string path, int maxLines = 5000, ILogger? logger = null)
    {
        _path = path;
        _maxLines = Math.Max(1, maxLines);
        _logger = logger ?? NullLogger.Instance;
    }

    public async Task AppendAsync(object payload, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            if (_lineCount < 0)
                _lineCount = File.Exists(_path) ? File.ReadLines(_path).Count() : 0;

            string line = JsonSerializer.Serialize(payload, payload.GetType(), SerializerOptions);
            await File.AppendAllTextAsync(_path, line + Environment.NewLine, cancellationToken);
            _lineCount++;

            if (_lineCount > _maxLines)
                await TrimAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Telemetry could not be written to {Path}.", _path);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task TrimAsync(CancellationToken cancellationToken)
    {
        string[] lines = await File.ReadAllLinesAsync(_path, cancellationToken);
        if (lines.Length <= _maxLines)
        {
            _lineCount = lines.Length;
            return;
        }

        var kept = lines.TakeLast(_maxLines).ToArray();
        string temporary = _path + ".tmp";
        await File.WriteAllLinesAsync(temporary, kept, cancellationToken);
        File.Move(temporary, _path, true);
        _lineCount = kept.Length;
    }
}
