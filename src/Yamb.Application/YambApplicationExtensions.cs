using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Yamb.Application.Interfaces;
using Yamb.Application.Services;
using Yamb.Domain.Rules;

namespace Yamb.Application;

public static class YambApplicationExtensions
{
    public static IServiceCollection AddYambApplication(this IServiceCollection services)
    {
        services.AddSingleton(GameRuleset.Default);
        // Singleton: thread-safe (internal gate) and safe to share across UI/LAN/bot.
        services.AddSingleton<IGameService, GameService>();
        services.AddSingleton<ILeaderboardService, LeaderboardService>();
        services.AddSingleton<IBotAdvisor, BotAdvisor>();
        // Infrastructure explicitly replaces this with the JSON-backed store.
        services.TryAddSingleton<IBotExperienceStore, NullBotExperienceStore>();
        services.TryAddSingleton<IDomainEventPublisher, NoOpDomainEventPublisher>();
        services.TryAddSingleton<IAnalyticsService, NoOpAnalyticsService>();
        services.TryAddSingleton<IGameHistoryRepository, NullGameHistoryRepository>();
        services.AddSingleton<IStatsService, StatsService>();
        services.TryAddSingleton<IAchievementStore, NullAchievementStore>();
        services.AddSingleton<IAchievementsService, AchievementsService>();
        return services;
    }
}
