using Yamb.Application.DTOs;
using Yamb.Application.Models;

namespace Yamb.Application.Interfaces;

public interface IAchievementsService
{
    Task<IReadOnlyList<AchievementDto>> GetAchievementsAsync();

    /// <summary>
    /// Evaluates achievements for a completed game and returns only the newly
    /// unlocked ones. Unlocks are persisted and idempotent.
    /// </summary>
    Task<IReadOnlyList<AchievementDto>> EvaluateGameCompletedAsync(GameAchievementContext context);
}

public interface IAchievementStore
{
    Task<IReadOnlyDictionary<string, DateTime>> GetAllAsync();

    /// <summary>
    /// Stores the unlock time if the achievement has not been unlocked before.
    /// Returns true only when this call unlocked it for the first time.
    /// </summary>
    Task<bool> UnlockAsync(string achievementId, DateTime unlockedAtUtc);
}
