using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;

namespace Yamb.Application.Services;

public sealed class StatsService : IStatsService
{
    private const int RecentGamesShown = 10;
    private readonly IGameHistoryRepository _repository;

    public StatsService(IGameHistoryRepository repository)
    {
        _repository = repository;
    }

    public async Task<GameStatsDto> GetStatsAsync()
    {
        if (_repository is IGameHistoryAggregateRepository aggregate)
            return await aggregate.GetStatsAggregateAsync(RecentGamesShown);

        // In-memory fallback for simple/test repositories. Statistics are
        // cumulative over the whole history.
        var history = await _repository.GetRecentAsync(int.MaxValue);
        var ordered = history.OrderByDescending(entry => entry.CompletedAt).ToList();

        int solo = 0, local = 0, bot = 0, lan = 0;
        int botWins = 0, botLosses = 0, botDraws = 0;
        var humanScores = new List<int>();
        int currentStreak = 0;
        bool streakOpen = true;

        foreach (var entry in ordered)
        {
            switch (entry.Mode)
            {
                case GameMode.SinglePlayer:
                    solo++;
                    break;
                case GameMode.TwoPlayer:
                    local++;
                    break;
                case GameMode.VersusComputer:
                    bot++;
                    break;
                case GameMode.Lan:
                    lan++;
                    break;
            }

            if (entry.Mode == GameMode.VersusComputer && entry.Players.Count >= 2)
            {
                int human = entry.Players[0].Score;
                int opponent = entry.Players[1].Score;
                if (human > opponent) botWins++;
                else if (human < opponent) botLosses++;
                else botDraws++;

                if (streakOpen)
                {
                    if (human > opponent) currentStreak++;
                    else streakOpen = false;
                }

                humanScores.Add(human);
            }
            else
            {
                humanScores.AddRange(entry.Players.Select(player => player.Score));
            }
        }

        int best = humanScores.Count == 0 ? 0 : humanScores.Max();
        int average = humanScores.Count == 0 ? 0 : (int)Math.Round(humanScores.Average());

        var recent = ordered.Take(RecentGamesShown)
            .Select(entry => new GameHistoryEntryDto(
                entry.GameId,
                entry.Mode,
                entry.ColumnCount,
                entry.DiceCount,
                entry.CompletedAt,
                entry.Players))
            .ToList();

        return new GameStatsDto(
            ordered.Count,
            solo,
            local,
            bot,
            lan,
            botWins,
            botLosses,
            botDraws,
            best,
            average,
            currentStreak,
            recent);
    }

    public async Task<IReadOnlyList<PlayerStatsDto>> GetPlayerStatsAsync()
    {
        if (_repository is IGameHistoryAggregateRepository aggregate)
            return await aggregate.GetPlayerStatsAggregateAsync();

        var history = await _repository.GetRecentAsync(int.MaxValue);
        var byName = new Dictionary<string, MutablePlayerStats>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in history)
        {
            if (entry.Players.Count == 0) continue;

            int best = entry.Players.Max(player => player.Score);
            int bestCount = entry.Players.Count(player => player.Score == best);
            bool versusBot = entry.Mode == GameMode.VersusComputer && entry.Players.Count >= 2;

            for (int index = 0; index < entry.Players.Count; index++)
            {
                // The second player in bot games is the computer opponent.
                if (versusBot && index != 0) continue;

                var player = entry.Players[index];
                string name = player.Name?.Trim() ?? string.Empty;
                if (name.Length == 0) continue;

                if (!byName.TryGetValue(name, out var stats))
                {
                    stats = new MutablePlayerStats(name, entry.CompletedAt);
                    byName[name] = stats;
                }

                stats.Games++;
                stats.TotalScore += player.Score;
                stats.BestScore = Math.Max(stats.BestScore, player.Score);
                if (entry.CompletedAt > stats.LastPlayed) stats.LastPlayed = entry.CompletedAt;

                if (player.Score == best)
                {
                    if (bestCount == 1) stats.Wins++;
                    else stats.Draws++;
                }

                if (versusBot)
                {
                    stats.BotGames++;
                    int opponentScore = entry.Players[1].Score;
                    if (player.Score > opponentScore) stats.BotWins++;
                }
            }
        }

        return byName.Values
            .Select(stats => new PlayerStatsDto(
                stats.Name,
                stats.Games,
                stats.Wins,
                stats.Draws,
                (int)Math.Round(stats.TotalScore / (double)stats.Games),
                stats.BestScore,
                stats.LastPlayed,
                stats.BotGames,
                stats.BotWins))
            .OrderByDescending(stats => stats.Wins)
            .ThenByDescending(stats => stats.Games)
            .ThenByDescending(stats => stats.AverageScore)
            .ThenBy(stats => stats.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public Task ClearHistoryAsync() => _repository.ClearAsync();

    private sealed class MutablePlayerStats
    {
        public MutablePlayerStats(string name, DateTime firstPlayed)
        {
            Name = name;
            LastPlayed = firstPlayed;
        }

        public string Name { get; }
        public int Games { get; set; }
        public int Wins { get; set; }
        public int Draws { get; set; }
        public int TotalScore { get; set; }
        public int BestScore { get; set; }
        public DateTime LastPlayed { get; set; }
        public int BotGames { get; set; }
        public int BotWins { get; set; }
    }
}

public sealed class NullGameHistoryRepository : IGameHistoryRepository
{
    public Task RecordAsync(GameHistoryEntry entry) => Task.CompletedTask;

    public Task<IReadOnlyList<GameHistoryEntry>> GetRecentAsync(int count) =>
        Task.FromResult<IReadOnlyList<GameHistoryEntry>>(Array.Empty<GameHistoryEntry>());

    public Task ClearAsync() => Task.CompletedTask;
}
