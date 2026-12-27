using FluentAssertions;
using Microsoft.Extensions.Options;
using Xunit;
using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Application.Options;
using Yamb.Application.Services;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;
using Yamb.Domain.Exceptions;
using Yamb.Domain.Rules;
using Yamb.Domain.Snapshots;
using Yamb.Domain.ValueObjects;

namespace Yamb.Application.Tests;

public class IntegratedStatsTests
{
    [Fact]
    public async Task GetStats_ComputesRecordAverageBestAndStreak()
    {
        var repository = new FakeGameHistoryRepository();
        var now = DateTime.UtcNow;
        await repository.RecordAsync(new GameHistoryEntry(Guid.NewGuid(), GameMode.VersusComputer, 7, 6, now.AddMinutes(-5),
            new[] { new PlayerScoreDto("Human", 500), new PlayerScoreDto("Bot", 400) }));
        await repository.RecordAsync(new GameHistoryEntry(Guid.NewGuid(), GameMode.VersusComputer, 7, 6, now.AddMinutes(-4),
            new[] { new PlayerScoreDto("Human", 450), new PlayerScoreDto("Bot", 300) }));
        await repository.RecordAsync(new GameHistoryEntry(Guid.NewGuid(), GameMode.VersusComputer, 7, 6, now.AddMinutes(-3),
            new[] { new PlayerScoreDto("Human", 350), new PlayerScoreDto("Bot", 500) }));
        await repository.RecordAsync(new GameHistoryEntry(Guid.NewGuid(), GameMode.TwoPlayer, 10, 6, now.AddMinutes(-2),
            new[] { new PlayerScoreDto("Ana", 800), new PlayerScoreDto("Bane", 600) }));
        await repository.RecordAsync(new GameHistoryEntry(Guid.NewGuid(), GameMode.SinglePlayer, 4, 5, now.AddMinutes(-1),
            new[] { new PlayerScoreDto("Solo", 240) }));

        var stats = await new StatsService(repository).GetStatsAsync();

        stats.TotalGames.Should().Be(5);
        stats.SoloGames.Should().Be(1);
        stats.LocalGames.Should().Be(1);
        stats.BotGames.Should().Be(3);
        stats.BotWins.Should().Be(2);
        stats.BotLosses.Should().Be(1);
        stats.BotDraws.Should().Be(0);
        stats.BestScore.Should().Be(800);
        stats.RecentGames.Should().HaveCount(5);
        stats.CurrentBotWinStreak.Should().Be(0);
    }

    [Fact]
    public async Task GetPlayerStats_AggregatesGamesWinsAndBotRecord()
    {
        var repository = new FakeGameHistoryRepository();
        var now = DateTime.UtcNow;
        await repository.RecordAsync(new GameHistoryEntry(
            Guid.NewGuid(), GameMode.VersusComputer, 7, 6, now.AddMinutes(-4),
            new[] { new PlayerScoreDto("Ana", 500), new PlayerScoreDto("Bot", 400) }));
        await repository.RecordAsync(new GameHistoryEntry(
            Guid.NewGuid(), GameMode.VersusComputer, 7, 6, now.AddMinutes(-3),
            new[] { new PlayerScoreDto("Ana", 300), new PlayerScoreDto("Bot", 400) }));
        await repository.RecordAsync(new GameHistoryEntry(
            Guid.NewGuid(), GameMode.TwoPlayer, 7, 6, now.AddMinutes(-2),
            new[] { new PlayerScoreDto("Ana", 600), new PlayerScoreDto("Bane", 500), new PlayerScoreDto("Ceca", 400) }));

        var players = await new StatsService(repository).GetPlayerStatsAsync();

        players.Select(player => player.Name).Should().Equal("Ana", "Bane", "Ceca");
        players.Should().NotContain(player => player.Name == "Bot");
        var ana = players[0];
        ana.Games.Should().Be(3);
        ana.Wins.Should().Be(2);
        ana.Draws.Should().Be(0);
        ana.AverageScore.Should().Be(467);
        ana.BestScore.Should().Be(600);
        ana.BotGames.Should().Be(2);
        ana.BotWins.Should().Be(1);
    }

    [Fact]
    public async Task GetPlayerStats_CountsSharedTopScoreAsDraw()
    {
        var repository = new FakeGameHistoryRepository();
        await repository.RecordAsync(new GameHistoryEntry(
            Guid.NewGuid(), GameMode.TwoPlayer, 7, 6, DateTime.UtcNow,
            new[] { new PlayerScoreDto("Ana", 500), new PlayerScoreDto("Bane", 500) }));

        var players = await new StatsService(repository).GetPlayerStatsAsync();

        players.Should().HaveCount(2);
        players.Should().OnlyContain(player => player.Draws == 1 && player.Wins == 0);
    }
}

public class IntegratedAchievementsTests
{
    [Fact]
    public async Task EvaluateGame_UnlocksFourBotLevelsAndIsIdempotent()
    {
        var store = new FakeAchievementStore();
        var stats = new StatsService(new FakeGameHistoryRepository());
        var service = new AchievementsService(store, stats);
        AchievementCatalog.All.Should().HaveCount(16);

        foreach (var difficulty in new[] { BotDifficulty.Normal, BotDifficulty.Hard, BotDifficulty.Expert, BotDifficulty.Master })
        {
            var context = new GameAchievementContext(
                Guid.NewGuid(), GameMode.VersusComputer, 7, 6, difficulty, 2,
                HumanWonVersusBot: true, AnyYamb: false, HandYamb: false,
                UpperBonus: false, MaxMinBonus: false, AnyStraight: false);
            var unlocked = await service.EvaluateGameCompletedAsync(context);
            string expectedId = difficulty switch
            {
                BotDifficulty.Normal => AchievementIds.BotNormal,
                BotDifficulty.Hard => AchievementIds.BotHard,
                BotDifficulty.Expert => AchievementIds.BotExpert,
                _ => AchievementIds.BotMaster
            };
            unlocked.Should().Contain(item => item.Id == expectedId);
        }

        var all = await service.GetAchievementsAsync();
        all.Where(item => item.Id.StartsWith("bot_", StringComparison.Ordinal)).Should().OnlyContain(item => item.Unlocked);

        var again = await service.EvaluateGameCompletedAsync(new GameAchievementContext(
            Guid.NewGuid(), GameMode.VersusComputer, 7, 6, BotDifficulty.Master, 2,
            true, false, false, false, false, false));
        again.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAchievements_BackfillsCumulativeMilestonesFromHistory()
    {
        var history = new FakeGameHistoryRepository();
        var now = DateTime.UtcNow;
        for (int i = 0; i < 10; i++)
        {
            await history.RecordAsync(new GameHistoryEntry(
                Guid.NewGuid(), GameMode.SinglePlayer, 7, 6, now.AddMinutes(-i),
                new[] { new PlayerScoreDto("Solo", 100 + i) }));
        }

        var service = new AchievementsService(new FakeAchievementStore(), new StatsService(history));
        var all = await service.GetAchievementsAsync();

        all.Should().Contain(item => item.Id == AchievementIds.FirstGame && item.Unlocked);
        all.Should().Contain(item => item.Id == AchievementIds.TenGames && item.Unlocked);
        all.Should().Contain(item => item.Id == AchievementIds.HundredGames && !item.Unlocked);
    }
}

public class IntegratedCompletionTests
{
    private static async Task<Guid> SaveNearlyCompleteGameAsync(FakeGameRepository gameRepo, bool lowUpperSection = false)
    {
        var columns = SheetDefinitions.GetColumns(SheetVariant.Ten);
        var cells = columns
            .SelectMany(column => Enum.GetValues<Row>().Select(row =>
            {
                int? value = column == Column.Free && row == Row.Yamb ? null : 0;
                if (lowUpperSection && column == Column.Downward && row is >= Row.Ones and <= Row.Sixes)
                    value = 1;
                return new CellSnapshot(column, row, value);
            }))
            .ToList();
        var gameId = Guid.NewGuid();
        await gameRepo.SaveAsync(YambGame.FromSnapshot(new GameSnapshot(
            gameId,
            GameMode.SinglePlayer,
            0,
            new[] { new PlayerSnapshot("Ana", cells) },
            new[] { 1, 1, 1, 1, 1 }.Select(value => new Die(value)).ToList(),
            1,
            null,
            true,
            columns,
            DiceCount: 5)));
        return gameId;
    }

    private static GameService CreateService(
        FakeGameRepository gameRepo,
        FakeLeaderboardRepository leaderboardRepo,
        FakeGameHistoryRepository history,
        FakeAchievementStore? store = null)
    {
        var leaderboard = new LeaderboardService(
            leaderboardRepo, Microsoft.Extensions.Options.Options.Create(new LeaderboardOptions { MaxEntries = 10 }));
        var achievements = new AchievementsService(store ?? new FakeAchievementStore(), new StatsService(history));
        return new GameService(
            gameRepo,
            leaderboard,
            new NoOpAnalyticsService(),
            GameRuleset.Default,
            history: history,
            achievements: achievements);
    }

    [Fact]
    public async Task CompletingGame_RecordsHistoryOnceAndUnlocksAchievements()
    {
        var gameRepo = new FakeGameRepository();
        var history = new FakeGameHistoryRepository();
        var leaderboardRepo = new FakeLeaderboardRepository();
        var service = CreateService(gameRepo, leaderboardRepo, history);
        var gameId = await SaveNearlyCompleteGameAsync(gameRepo);

        var finished = await service.WriteScoreAsync(gameId, 0, Column.Free, Row.Yamb);

        finished.IsGameOver.Should().BeTrue();
        finished.CompletionRecorded.Should().BeTrue();
        history.Entries.Should().ContainSingle();
        history.Entries[0].ColumnCount.Should().Be(10);
        history.Entries[0].DiceCount.Should().Be(5);
        finished.UnlockedAchievements.Select(item => item.Id).Should().Contain(new[]
        {
            AchievementIds.FirstGame, AchievementIds.FirstJamb, AchievementIds.FullBoard, AchievementIds.FiveDice
        });
        await service.GetGameAsync(gameId);
        history.Entries.Should().ContainSingle();
        history.RecordCalls.Should().Be(1);
    }

    [Fact]
    public async Task Completion_RetriesLeaderboardAndHistoryAfterTransientFailures()
    {
        var gameRepo = new FakeGameRepository();
        var leaderboardRepo = new FakeLeaderboardRepository { ThrowOnSubmit = true };
        var history = new FakeGameHistoryRepository();
        var service = CreateService(gameRepo, leaderboardRepo, history);
        var gameId = await SaveNearlyCompleteGameAsync(gameRepo);

        var finished = await service.WriteScoreAsync(gameId, 0, Column.Free, Row.Yamb);
        finished.CompletionRecorded.Should().BeFalse();
        history.Entries.Should().ContainSingle();

        leaderboardRepo.ThrowOnSubmit = false;
        history.ThrowOnRecord = true;
        var second = await service.GetGameAsync(gameId);
        second.CompletionRecorded.Should().BeFalse();

        history.ThrowOnRecord = false;
        var reloaded = await service.GetGameAsync(gameId);
        reloaded.CompletionRecorded.Should().BeTrue();
        leaderboardRepo.Entries.Should().ContainSingle();
        history.Entries.Should().ContainSingle();
    }

    [Fact]
    public async Task Completion_DoesNotUnlockSixtyClubForLowUpperSection()
    {
        var gameRepo = new FakeGameRepository();
        var history = new FakeGameHistoryRepository();
        var service = CreateService(gameRepo, new FakeLeaderboardRepository(), history);
        var gameId = await SaveNearlyCompleteGameAsync(gameRepo, lowUpperSection: true);

        var finished = await service.WriteScoreAsync(gameId, 0, Column.Free, Row.Yamb);

        finished.UnlockedAchievements.Select(item => item.Id).Should().NotContain(AchievementIds.SixtyClub);
        finished.UnlockedAchievements.Select(item => item.Id).Should().Contain(AchievementIds.FirstGame);
    }

    [Fact]
    public async Task StartGame_ValidatesNamesAndAllowsUpToFourLocalPlayers()
    {
        var gameRepo = new FakeGameRepository();
        var service = new GameService(
            gameRepo,
            new LeaderboardService(new FakeLeaderboardRepository(), Microsoft.Extensions.Options.Options.Create(new LeaderboardOptions())),
            new NoOpAnalyticsService(),
            GameRuleset.Default);

        var four = await service.StartGameAsync(new StartGameCommand(
            GameMode.TwoPlayer, new[] { "A", "B", "C", "D" }));
        four.Players.Should().HaveCount(4);

        Func<Task> duplicate = () => service.StartGameAsync(new StartGameCommand(
            GameMode.TwoPlayer, new[] { "Ana", " ana " }));
        await duplicate.Should().ThrowAsync<GameException>();

        Func<Task> tooLong = () => service.StartGameAsync(new StartGameCommand(
            GameMode.SinglePlayer, new[] { new string('x', 33) }));
        await tooLong.Should().ThrowAsync<DomainException>();

        Func<Task> five = () => service.StartGameAsync(new StartGameCommand(
            GameMode.TwoPlayer, new[] { "A", "B", "C", "D", "E" }));
        await five.Should().ThrowAsync<DomainException>();
    }

    [Fact]
    public void GameResult_ReportsThirdAndFourthWinner()
    {
        var rules = GameRuleset.Default;
        var players = new[] { new Player("P1", rules), new Player("P2", rules), new Player("P3", rules), new Player("P4", rules) };
        foreach (var player in players)
        {
            foreach (var column in player.Scoresheet.Columns)
            {
                foreach (var row in Enum.GetValues<Row>())
                {
                    int score = player == players[2] ? 1 : 0;
                    player.Scoresheet.WriteScore(column, row, score);
                }
            }
        }

        var game = new YambGame(GameMode.TwoPlayer, players, rules);
        game.GetResult().Should().Be(GameResult.PlayerThreeWins);
    }
}
