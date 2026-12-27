using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;

namespace Yamb.Application.Services;

public sealed class AchievementsService : IAchievementsService
{
    private readonly IAchievementStore _store;
    private readonly IStatsService _stats;

    public AchievementsService(IAchievementStore store, IStatsService stats)
    {
        _store = store;
        _stats = stats;
    }

    public async Task<IReadOnlyList<AchievementDto>> GetAchievementsAsync()
    {
        var unlocked = new Dictionary<string, DateTime>(
            await _store.GetAllAsync(),
            StringComparer.Ordinal);
        var stats = await _stats.GetStatsAsync();

        // Idempotently backfill cumulative milestones for history created before
        // achievements existed. Uses the same evaluator as game completion.
        await UnlockSatisfiedAsync(stats, context: null, unlocked, collectNew: null);

        return AchievementCatalog.All.Select(definition => ToDto(definition, unlocked)).ToList();
    }

    public async Task<IReadOnlyList<AchievementDto>> EvaluateGameCompletedAsync(GameAchievementContext context)
    {
        var stats = await _stats.GetStatsAsync();
        var unlocked = new Dictionary<string, DateTime>(
            await _store.GetAllAsync(),
            StringComparer.Ordinal);
        var newlyUnlocked = new List<AchievementDto>();

        await UnlockSatisfiedAsync(stats, context, unlocked, newlyUnlocked);
        return newlyUnlocked;
    }

    private async Task UnlockSatisfiedAsync(
        GameStatsDto stats,
        GameAchievementContext? context,
        Dictionary<string, DateTime> unlocked,
        List<AchievementDto>? collectNew)
    {
        IEnumerable<(string Id, bool Condition)> conditions = new (string, bool)[]
        {
            (AchievementIds.FirstGame, stats.TotalGames >= 1),
            (AchievementIds.TenGames, stats.TotalGames >= 10),
            (AchievementIds.HundredGames, stats.TotalGames >= 100)
        };

        if (context is not null)
        {
            conditions = conditions.Concat(new (string, bool)[]
            {
                (AchievementIds.FirstJamb, context.AnyYamb),
                (AchievementIds.HandJamb, context.HandYamb),
                (AchievementIds.SixtyClub, context.UpperBonus),
                (AchievementIds.PerfectBalance, context.MaxMinBonus),
                (AchievementIds.StraightShooter, context.AnyStraight),
                (AchievementIds.BotNormal, context.Mode == GameMode.VersusComputer && context.HumanWonVersusBot && context.BotDifficulty == BotDifficulty.Normal),
                (AchievementIds.BotHard, context.Mode == GameMode.VersusComputer && context.HumanWonVersusBot && context.BotDifficulty == BotDifficulty.Hard),
                (AchievementIds.BotExpert, context.Mode == GameMode.VersusComputer && context.HumanWonVersusBot && context.BotDifficulty == BotDifficulty.Expert),
                (AchievementIds.BotMaster, context.Mode == GameMode.VersusComputer && context.HumanWonVersusBot && context.BotDifficulty == BotDifficulty.Master),
                (AchievementIds.FullTable, context.Mode == GameMode.TwoPlayer && context.PlayerCount >= 4),
                (AchievementIds.FullBoard, context.ColumnCount >= 10),
                (AchievementIds.FiveDice, context.DiceCount == 5),
                (AchievementIds.LanGame, context.Mode == GameMode.Lan)
            });
        }

        foreach (var (id, condition) in conditions)
        {
            if (!condition || unlocked.ContainsKey(id)) continue;

            DateTime now = DateTime.UtcNow;
            if (!await _store.UnlockAsync(id, now)) continue;

            unlocked[id] = now;
            if (collectNew is null) continue;

            var definition = AchievementCatalog.All.First(item => item.Id == id);
            collectNew.Add(new AchievementDto(
                definition.Id,
                definition.NameKey,
                definition.DescriptionKey,
                definition.Glyph,
                true,
                now));
        }
    }

    private static AchievementDto ToDto(
        AchievementDefinition definition,
        IReadOnlyDictionary<string, DateTime> unlocked)
    {
        unlocked.TryGetValue(definition.Id, out DateTime unlockedAt);
        bool isUnlocked = unlocked.ContainsKey(definition.Id);
        return new AchievementDto(
            definition.Id,
            definition.NameKey,
            definition.DescriptionKey,
            definition.Glyph,
            isUnlocked,
            isUnlocked ? unlockedAt : null);
    }
}

public sealed class NullAchievementStore : IAchievementStore
{
    public Task<IReadOnlyDictionary<string, DateTime>> GetAllAsync() =>
        Task.FromResult<IReadOnlyDictionary<string, DateTime>>(new Dictionary<string, DateTime>());

    public Task<bool> UnlockAsync(string achievementId, DateTime unlockedAtUtc) =>
        Task.FromResult(false);
}

public sealed class NullAchievementsService : IAchievementsService
{
    public static readonly NullAchievementsService Instance = new();

    public Task<IReadOnlyList<AchievementDto>> GetAchievementsAsync() =>
        Task.FromResult<IReadOnlyList<AchievementDto>>(Array.Empty<AchievementDto>());

    public Task<IReadOnlyList<AchievementDto>> EvaluateGameCompletedAsync(GameAchievementContext context) =>
        Task.FromResult<IReadOnlyList<AchievementDto>>(Array.Empty<AchievementDto>());
}
