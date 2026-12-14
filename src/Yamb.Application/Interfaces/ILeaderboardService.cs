using Yamb.Application.DTOs;

namespace Yamb.Application.Interfaces;

public interface ILeaderboardService
{
    Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(int columnCount, int? count = null);

    Task<bool> IsHighScoreAsync(int columnCount, int score);

    Task<bool> SubmitScoreAsync(int columnCount, string participants, int score);

    Task<bool> SubmitScoreAsync(int columnCount, Guid gameId, string participants, int score);

    Task ClearScoresAsync(int columnCount);
}
