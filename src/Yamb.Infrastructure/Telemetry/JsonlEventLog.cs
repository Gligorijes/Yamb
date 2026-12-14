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
        _maxLines = maxLines;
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
                _lineCount = await CountLinesAsync(cancellationToken);

            string line = JsonSerializer.Serialize(payload, payload.GetType(), SerializerOptions);
            await File.AppendAllTextAsync(_path, line + Environment.NewLine, cancellationToken);
            _lineCount++;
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

    private async Task<int> CountLinesAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path)) return 0;

        int count = 0;
        using var reader = new StreamReader(_path);
        while (await reader.ReadLineAsync(cancellationToken) is not null)
            count++;

        return count;
    }

    private async Task TrimAsync(CancellationToken cancellationToken)
    {
        // Only rewrite the file once the log has grown past the maximum plus a
        // small batch. Rewriting after every appended line keeps the file at the
        // limit, but turns each new event into a full read+write of the whole log.
        int batch = _maxLines >= 20 ? _maxLines / 10 : 0;
        if (_lineCount <= _maxLines + batch) return;

        string[] lines = await File.ReadAllLinesAsync(_path, cancellationToken);
        if (lines.Length <= _maxLines)
        {
            _lineCount = lines.Length;
            return;
        }

        string temporary = _path + ".tmp";
        await File.WriteAllLinesAsync(temporary, lines.TakeLast(_maxLines), cancellationToken);
        File.Move(temporary, _path, true);
        _lineCount = _maxLines;
    }
}
