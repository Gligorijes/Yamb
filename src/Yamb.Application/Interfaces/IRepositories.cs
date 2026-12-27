using Yamb.Application.DTOs;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;

namespace Yamb.Application.Interfaces;

public interface IGameRepository
{
    Task<YambGame?> GetByIdAsync(Guid id);

    Task SaveAsync(YambGame game);

    Task DeleteAsync(Guid id);

    Task<IReadOnlyList<GameSummaryDto>> ListSummariesAsync();

    Task<IReadOnlyList<YambGame>> ListAllAsync();
}

public interface ILeaderboardRepository
{
    Task<IReadOnlyList<Models.LeaderboardEntry>> GetTopAsync(int columnCount, int count);

    Task<IReadOnlyList<Models.LeaderboardEntry>> GetTopAsync(Models.LeaderboardFilter filter, int count);

    Task AddAsync(Models.LeaderboardEntry entry);

    Task<bool> QualifiesAsync(int columnCount, int score, int topN);

    Task<bool> QualifiesAsync(Models.LeaderboardFilter filter, int score, int topN);

    Task TrimToAsync(int columnCount, int max);

    Task ClearAsync(int columnCount);

    /// <summary>
    /// Atomically submits a score if it qualifies for the given column count. When gameId
    /// is provided, submission is idempotent for the same (gameId, participants) pair.
    /// </summary>
    Task<bool> SubmitScoreAsync(Guid? gameId, int columnCount, string participants, int score, int maxEntries);

    Task<bool> SubmitScoreAsync(
        Guid? gameId,
        int columnCount,
        string participants,
        int score,
        int maxEntries,
        int diceCount,
        GameMode mode);
}

public interface IGameHistoryRepository
{
    Task RecordAsync(Models.GameHistoryEntry entry);

    Task<IReadOnlyList<Models.GameHistoryEntry>> GetRecentAsync(int count);

    Task ClearAsync();
}

/// <summary>
/// Optional fast path implemented by databases that can aggregate history with
/// SQL instead of loading every row into memory.
/// </summary>
public interface IGameHistoryAggregateRepository
{
    Task<GameStatsDto> GetStatsAggregateAsync(int recentCount);

    Task<IReadOnlyList<PlayerStatsDto>> GetPlayerStatsAggregateAsync();
}

public interface IStatsService
{
    Task<GameStatsDto> GetStatsAsync();

    Task<IReadOnlyList<PlayerStatsDto>> GetPlayerStatsAsync();

    Task ClearHistoryAsync();
}

public interface IAnalyticsService
{
    Task TrackGameStartedAsync(GameMode mode);

    Task TrackGameCompletedAsync(GameMode mode, IReadOnlyList<PlayerScoreDto> finalScores);

    Task TrackHighScoreAchievedAsync(int score, string playerName);

    Task TrackColumnUsageAsync(Column column, Row row, int score);
}
