using Yamb.Application.DTOs;
using Yamb.Application.Models;
using Yamb.Domain.Enums;

namespace Yamb.Application.Interfaces;

public interface ILeaderboardService
{
    Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(int columnCount, int? count = null);

    Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(LeaderboardFilter filter, int? count = null);

    Task<bool> IsHighScoreAsync(int columnCount, int score);

    Task<bool> SubmitScoreAsync(int columnCount, string participants, int score);

    Task<bool> SubmitScoreAsync(int columnCount, Guid gameId, string participants, int score);

    Task<bool> SubmitScoreAsync(Guid gameId, string participants, int score, int columnCount, int diceCount, GameMode mode);

    Task ClearScoresAsync(int columnCount);
}
