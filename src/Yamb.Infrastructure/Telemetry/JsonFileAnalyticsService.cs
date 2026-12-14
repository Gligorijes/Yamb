using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Domain.Enums;

namespace Yamb.Infrastructure.Telemetry;

/// <summary>
/// Persists local-only telemetry events so the analytics interface is no
/// longer a no-op. No data leaves the machine. Events may contain player
/// names entered in the game, so this is not anonymous telemetry.
/// </summary>
public sealed class JsonFileAnalyticsService : IAnalyticsService
{
    private readonly JsonlEventLog _log;

    public JsonFileAnalyticsService(string? path = null, ILogger<JsonFileAnalyticsService>? logger = null)
    {
        ILogger effective = logger ?? NullLogger<JsonFileAnalyticsService>.Instance;
        _log = new JsonlEventLog(
            path ?? Path.Combine(InfrastructureDataPaths.DataDirectory, "analytics.jsonl"),
            logger: effective);
    }

    public Task TrackGameStartedAsync(GameMode mode) =>
        _log.AppendAsync(new { Type = "game_started", Mode = mode.ToString(), RecordedAtUtc = DateTime.UtcNow });

    public Task TrackGameCompletedAsync(GameMode mode, IReadOnlyList<PlayerScoreDto> finalScores) =>
        _log.AppendAsync(new
        {
            Type = "game_completed",
            Mode = mode.ToString(),
            Scores = finalScores.Select(score => new { score.Name, score.Score }).ToList(),
            RecordedAtUtc = DateTime.UtcNow
        });

    public Task TrackHighScoreAchievedAsync(int score, string playerName) =>
        _log.AppendAsync(new
        {
            Type = "high_score",
            Score = score,
            PlayerName = playerName,
            RecordedAtUtc = DateTime.UtcNow
        });

    public Task TrackColumnUsageAsync(Column column, Row row, int score) =>
        _log.AppendAsync(new
        {
            Type = "column_usage",
            Column = column.ToString(),
            Row = row.ToString(),
            Score = score,
            RecordedAtUtc = DateTime.UtcNow
        });
}
