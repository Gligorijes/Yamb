using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Application.Services;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;
using Yamb.Domain.Events;
using Yamb.Domain.Rules;
using Yamb.Domain.Snapshots;
using Yamb.Domain.ValueObjects;
using Yamb.Infrastructure;
using Yamb.Infrastructure.Learning;
using Yamb.Infrastructure.Persistence;
using Yamb.Infrastructure.Telemetry;

namespace Yamb.Infrastructure.Tests;

internal sealed class TestDbContextFactory : IDbContextFactory<YambDbContext>
{
    private readonly DbContextOptions<YambDbContext> _options;
    public TestDbContextFactory(DbContextOptions<YambDbContext> options) => _options = options;
    public YambDbContext CreateDbContext() => new(_options);
}

public class EfLeaderboardRepositoryTests
{
    private static (IDbContextFactory<YambDbContext> Factory, SqliteConnection Connection) CreateFactory()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<YambDbContext>()
            .UseSqlite(connection)
            .Options;
        using (var db = new YambDbContext(options))
        {
            db.Database.EnsureCreated();
        }
        return (new TestDbContextFactory(options), connection);
    }

    [Fact]
    public async Task AddAndGetTop_OrdersByScoreDescending()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfLeaderboardRepository(factory);

        await repo.AddAsync(new LeaderboardEntry(Guid.NewGuid(), 7, "A", 100, DateTime.UtcNow));
        await repo.AddAsync(new LeaderboardEntry(Guid.NewGuid(), 7, "B", 300, DateTime.UtcNow));
        await repo.AddAsync(new LeaderboardEntry(Guid.NewGuid(), 7, "C", 200, DateTime.UtcNow));

        var top = await repo.GetTopAsync(7, 2);

        top.Select(e => e.Score).Should().ContainInOrder(300, 200);
    }

    [Fact]
    public async Task Qualifies_EmptyLeaderboard_ReturnsTrue()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfLeaderboardRepository(factory);

        (await repo.QualifiesAsync(7, 1, topN: 10)).Should().BeTrue();
    }

    [Fact]
    public async Task Qualifies_BelowCutoff_ReturnsFalse()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfLeaderboardRepository(factory);

        for (int i = 0; i < 10; i++)
        {
            await repo.AddAsync(new LeaderboardEntry(Guid.NewGuid(), 7, $"P{i}", 100 + i, DateTime.UtcNow));
        }

        (await repo.QualifiesAsync(7, 95, topN: 10)).Should().BeFalse();
        (await repo.QualifiesAsync(7, 999, topN: 10)).Should().BeTrue();
    }

    [Fact]
    public async Task TrimTo_RemovesEntriesBeyondMax()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfLeaderboardRepository(factory);

        for (int i = 0; i < 5; i++)
        {
            await repo.AddAsync(new LeaderboardEntry(Guid.NewGuid(), 7, $"P{i}", i * 10, DateTime.UtcNow));
        }

        await repo.TrimToAsync(7, 3);

        (await repo.GetTopAsync(7, 10)).Should().HaveCount(3);
    }

    [Fact]
    public async Task LeaderboardEntries_AreIsolatedByColumnCount()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfLeaderboardRepository(factory);

        await repo.AddAsync(new LeaderboardEntry(Guid.NewGuid(), 7, "Seven", 100, DateTime.UtcNow));
        await repo.AddAsync(new LeaderboardEntry(Guid.NewGuid(), 10, "Ten", 900, DateTime.UtcNow));

        var seven = await repo.GetTopAsync(7, 10);
        var ten = await repo.GetTopAsync(10, 10);

        seven.Should().ContainSingle().Which.Participants.Should().Be("Seven");
        ten.Should().ContainSingle().Which.Participants.Should().Be("Ten");

        await repo.ClearAsync(7);

        (await repo.GetTopAsync(7, 10)).Should().BeEmpty();
        (await repo.GetTopAsync(10, 10)).Should().ContainSingle();
    }

    [Fact]
    public async Task SubmitScore_IsIdempotentPerGameAndColumn()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfLeaderboardRepository(factory);
        Guid gameId = Guid.NewGuid();

        (await repo.SubmitScoreAsync(gameId, 7, "Ana", 100, maxEntries: 10)).Should().BeTrue();
        (await repo.SubmitScoreAsync(gameId, 7, "Ana", 100, maxEntries: 10)).Should().BeFalse();
        (await repo.SubmitScoreAsync(Guid.NewGuid(), 10, "Ana", 100, maxEntries: 10)).Should().BeTrue();

        (await repo.GetTopAsync(7, 10)).Should().ContainSingle();
        (await repo.GetTopAsync(10, 10)).Should().ContainSingle();
    }
}

public class EfGameRepositoryTests
{
    private static (IDbContextFactory<YambDbContext> Factory, SqliteConnection Connection) CreateFactory()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<YambDbContext>()
            .UseSqlite(connection)
            .Options;
        using (var db = new YambDbContext(options))
        {
            db.Database.EnsureCreated();
        }
        return (new TestDbContextFactory(options), connection);
    }

    [Fact]
    public async Task SaveAndLoad_PreservesGameState()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfGameRepository(factory, GameRuleset.Default);
        var game = new YambGame(GameMode.TwoPlayer,
            new[] { new Player("Ana"), new Player("Bog") });
        game.Roll();
        game.ToggleHold(1);
        game.Announce(Row.FullHouse);

        await repo.SaveAsync(game);
        var loaded = await repo.GetByIdAsync(game.Id);

        loaded.Should().NotBeNull();
        loaded!.Id.Should().Be(game.Id);
        loaded.Mode.Should().Be(GameMode.TwoPlayer);
        loaded.Players.Select(p => p.Name).Should().BeEquivalentTo("Ana", "Bog");
        loaded.RollNumber.Should().Be(1);
        loaded.AnnouncedRow.Should().Be(Row.FullHouse);
        loaded.CurrentDice.Dice.Should().BeEquivalentTo(game.CurrentDice.Dice);
    }

    [Fact]
    public async Task SaveAndLoad_PreservesFiveDiceRules()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfGameRepository(factory, GameRuleset.Default);
        var rules = GameRuleset.Default with { DiceCount = 5, ScoringDiceCount = 5 };
        var game = new YambGame(
            GameMode.SinglePlayer,
            new[] { new Player("Ana", rules) },
            rules);
        game.Roll();

        await repo.SaveAsync(game);
        var loaded = await repo.GetByIdAsync(game.Id);

        loaded.Should().NotBeNull();
        loaded!.Rules.DiceCount.Should().Be(5);
        loaded.Rules.ScoringDiceCount.Should().Be(5);
        loaded.CurrentDice.Dice.Should().HaveCount(5);
    }

    [Fact]
    public async Task SaveTwice_UpdatesExistingSnapshot()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfGameRepository(factory, GameRuleset.Default);
        var game = new YambGame(GameMode.SinglePlayer, new[] { new Player("Ana") });

        await repo.SaveAsync(game);
        game.Roll();
        game.WriteScore(Column.Downward, Row.Ones);
        await repo.SaveAsync(game);

        var loaded = await repo.GetByIdAsync(game.Id);
        loaded!.RollNumber.Should().Be(0);
        loaded.Players[0].Scoresheet.GetCell(Column.Downward, Row.Ones).Should().HaveValue();
    }

    [Fact]
    public async Task WriteOnLoadedGame_PersistsCorrectly()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfGameRepository(factory, GameRuleset.Default);
        var game = new YambGame(GameMode.SinglePlayer, new[] { new Player("Ana") });
        game.Roll();
        await repo.SaveAsync(game);

        var loaded = await repo.GetByIdAsync(game.Id);
        loaded!.WriteScore(Column.Downward, Row.Ones);
        await repo.SaveAsync(loaded);

        var reloaded = await repo.GetByIdAsync(game.Id);
        reloaded!.Players[0].Scoresheet.GetCell(Column.Downward, Row.Ones).Should().HaveValue();
    }

    [Fact]
    public async Task ListSummaries_ReturnsSavedGames()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfGameRepository(factory, GameRuleset.Default);
        var game = new YambGame(GameMode.SinglePlayer, new[] { new Player("Ana") });
        await repo.SaveAsync(game);

        var summaries = await repo.ListSummariesAsync();

        summaries.Should().ContainSingle();
        summaries[0].Id.Should().Be(game.Id);
        summaries[0].PlayerNames.Should().Be("Ana");
        summaries[0].Mode.Should().Be(GameMode.SinglePlayer);
        summaries[0].ColumnCount.Should().Be(7);
        summaries[0].DiceCount.Should().Be(6);
        summaries[0].TotalCells.Should().Be(91);
        summaries[0].Players.Should().ContainSingle().Which.Name.Should().Be("Ana");
    }

    [Fact]
    public async Task Delete_RemovesSavedGame()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfGameRepository(factory, GameRuleset.Default);
        var game = new YambGame(GameMode.SinglePlayer, new[] { new Player("Ana") });
        await repo.SaveAsync(game);

        await repo.DeleteAsync(game.Id);

        (await repo.GetByIdAsync(game.Id)).Should().BeNull();
        (await repo.ListSummariesAsync()).Should().BeEmpty();
    }
}

public class JsonBotExperienceStoreTests
{
    [Fact]
    public async Task CompleteGameAsync_PersistsDecisionReward()
    {
        string directory = Path.Combine(Path.GetTempPath(), "yamb-bot-experience-tests");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{Guid.NewGuid():N}.json");
        Guid gameId = Guid.NewGuid();
        const BotDecisionKind kind = BotDecisionKind.Move;
        const string state = "state";
        const string move = "move";

        try
        {
            var store = new JsonBotExperienceStore(path);
            store.RememberDecision(new BotDecisionRecord(gameId, kind, state, move, DateTime.UtcNow));
            await store.CompleteGameAsync(gameId, 0.8);

            var reloaded = new JsonBotExperienceStore(path);
            var value = reloaded.Get(kind, state, move);

            value.Should().NotBeNull();
            value!.Count.Should().Be(1);
            value.Mean.Should().BeApproximately(0.8, 0.0001);
            value.Games.Should().Be(1);
            reloaded.GamesCompleted.Should().Be(1);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task CompleteGameAsync_GroupsRepeatedDecisionsAndTracksTrainingGrowth()
    {
        string directory = Path.Combine(Path.GetTempPath(), "yamb-bot-experience-tests");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{Guid.NewGuid():N}.json");
        Guid firstGame = Guid.NewGuid();
        Guid secondGame = Guid.NewGuid();
        const BotDecisionKind kind = BotDecisionKind.Move;
        const string state = "state";
        const string move = "move";

        try
        {
            var store = new JsonBotExperienceStore(path);
            store.RememberDecision(new BotDecisionRecord(firstGame, kind, state, move, DateTime.UtcNow));
            store.RememberDecision(new BotDecisionRecord(firstGame, kind, state, move, DateTime.UtcNow));
            await store.CompleteGameAsync(firstGame, 1);

            store.RememberDecision(new BotDecisionRecord(secondGame, kind, state, move, DateTime.UtcNow));
            await store.CompleteGameAsync(secondGame, -1);

            var reloaded = new JsonBotExperienceStore(path);
            var value = reloaded.Get(kind, state, move);

            value.Should().NotBeNull();
            value!.Count.Should().Be(3);
            value.Games.Should().Be(2);
            value.Mean.Should().BeApproximately(1.0 / 3.0, 0.0001);
            reloaded.GamesCompleted.Should().Be(2);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void LoadsLegacyVersion3ExperienceFile()
    {
        string directory = Path.Combine(Path.GetTempPath(), "yamb-bot-experience-tests");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{Guid.NewGuid():N}.json");
        string entryKey = BotExperienceKeys.EntryKey(BotDecisionKind.Move, "state", "move");
        string json = JsonSerializer.Serialize(new
        {
            Version = 3,
            GamesCompleted = 2,
            Entries = new Dictionary<string, object>
            {
                [entryKey] = new { Count = 4, Mean = 0.5, Games = 2, UpdatedAtUtc = "2026-01-01T00:00:00Z" }
            }
        });
        File.WriteAllText(path, json);

        try
        {
            var store = new JsonBotExperienceStore(path);
            var value = store.Get(BotDecisionKind.Move, "state", "move");

            value.Should().NotBeNull();
            value!.Count.Should().Be(4);
            value.Mean.Should().BeApproximately(0.5, 0.0001);
            value.Games.Should().Be(2);
            store.GamesCompleted.Should().Be(2);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task SavesCurrentFileAndModelVersion()
    {
        string directory = Path.Combine(Path.GetTempPath(), "yamb-bot-experience-tests");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{Guid.NewGuid():N}.json");

        try
        {
            var store = new JsonBotExperienceStore(path);
            Guid gameId = Guid.NewGuid();
            store.RememberDecision(new BotDecisionRecord(
                gameId, BotDecisionKind.Move, "state", "move", DateTime.UtcNow));
            await store.CompleteGameAsync(gameId, 1);

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            document.RootElement.GetProperty("Version").GetInt32()
                .Should().Be(JsonBotExperienceStore.CurrentFileVersion);
            document.RootElement.GetProperty("ModelVersion").GetInt32()
                .Should().Be(BotExperienceKeys.ModelVersion);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Theory]
    [InlineData(99, 5)]
    [InlineData(4, 99)]
    public async Task FutureExperienceFile_IsLeftUntouched(int version, int modelVersion)
    {
        string directory = Path.Combine(Path.GetTempPath(), "yamb-bot-experience-tests");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{Guid.NewGuid():N}.json");
        string original = JsonSerializer.Serialize(new
        {
            Version = version,
            ModelVersion = modelVersion,
            GamesCompleted = 3,
            Entries = new Dictionary<string, object>()
        });
        File.WriteAllText(path, original);

        try
        {
            var store = new JsonBotExperienceStore(path);
            Guid gameId = Guid.NewGuid();
            store.RememberDecision(new BotDecisionRecord(
                gameId, BotDecisionKind.Move, "state", "move", DateTime.UtcNow));
            await store.CompleteGameAsync(gameId, 1);

            store.Get(BotDecisionKind.Move, "state", "move").Should().BeNull();
            store.GamesCompleted.Should().Be(0);
            File.ReadAllText(path).Should().Be(original);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

public class TelemetryTests
{
    private static string NewPath(string name) => Path.Combine(
        Path.GetTempPath(), "yamb-telemetry-tests", $"{Guid.NewGuid():N}-{name}");

    [Fact]
    public async Task JsonlEventLog_AppendsAndKeepsOnlyNewestLines()
    {
        string path = NewPath("events.jsonl");
        try
        {
            var log = new JsonlEventLog(path, maxLines: 2);
            await log.AppendAsync(new { Value = 1 });
            await log.AppendAsync(new { Value = 2 });
            await log.AppendAsync(new { Value = 3 });

            var lines = await File.ReadAllLinesAsync(path);
            lines.Should().HaveCount(2);
            lines[0].Should().Contain("\"Value\":2");
            lines[1].Should().Contain("\"Value\":3");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task JsonlEventLog_TrimsInBatchesInsteadOfOnEveryAppend()
    {
        string path = NewPath("batched.jsonl");
        try
        {
            var log = new JsonlEventLog(path, maxLines: 100);
            for (int i = 1; i <= 101; i++)
                await log.AppendAsync(new { Value = i });

            var lines = await File.ReadAllLinesAsync(path);
            lines.Should().HaveCount(101);

            for (int i = 102; i <= 111; i++)
                await log.AppendAsync(new { Value = i });

            lines = await File.ReadAllLinesAsync(path);
            lines.Should().HaveCount(100);
            lines[^1].Should().Contain("\"Value\":111");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
        }
    }

    [Fact]
    public async Task JsonFileAnalyticsService_WritesNamedEvents()
    {
        string path = NewPath("analytics.jsonl");
        try
        {
            var service = new JsonFileAnalyticsService(path);
            await service.TrackGameStartedAsync(GameMode.SinglePlayer);
            await service.TrackColumnUsageAsync(Column.Downward, Row.Ones, 3);

            var text = await File.ReadAllTextAsync(path);
            text.Should().Contain("game_started");
            text.Should().Contain("column_usage");
            text.Should().Contain("\"Column\":\"Downward\"");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task JsonFileDomainEventPublisher_WritesConcreteEventPayload()
    {
        string path = NewPath("domain-events.jsonl");
        try
        {
            var publisher = new JsonFileDomainEventPublisher(path);
            await publisher.PublishAsync(new[]
            {
                new CellFilledEvent(Column.Downward, Row.Ones, 3, DateTime.UtcNow)
            });

            var text = await File.ReadAllTextAsync(path);
            text.Should().Contain("CellFilledEvent");
            text.Should().Contain("\"Column\":\"Downward\"");
            text.Should().Contain("\"Row\":\"Ones\"");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

public class DatabaseMigrationTests
{
    [Fact]
    public async Task InitializeYambDatabaseAsync_MigratesFreshAndLegacyDatabases()
    {
        string directory = Path.Combine(Path.GetTempPath(), "yamb-migration-tests");
        Directory.CreateDirectory(directory);
        string freshPath = Path.Combine(directory, $"{Guid.NewGuid():N}.db");
        string legacyPath = Path.Combine(directory, $"{Guid.NewGuid():N}.db");

        try
        {
            await using (var provider = BuildProvider(freshPath))
                await provider.InitializeYambDatabaseAsync();

            // Simulate a database created by the old EnsureCreated runner.
            var legacyOptions = new DbContextOptionsBuilder<YambDbContext>()
                .UseSqlite($"Data Source={legacyPath}")
                .Options;
            await using (var legacyDb = new YambDbContext(legacyOptions))
                await legacyDb.Database.EnsureCreatedAsync();

            await using (var provider = BuildProvider(legacyPath))
                await provider.InitializeYambDatabaseAsync();

            foreach (string path in new[] { freshPath, legacyPath })
            {
                await using var connection = new SqliteConnection($"Data Source={path}");
                await connection.OpenAsync();
                var tables = new List<string>();
                await using (var command = connection.CreateCommand())
                {
                    command.CommandText =
                        "SELECT name FROM sqlite_master WHERE type = 'table' " +
                        "AND name IN ('LeaderboardEntries', 'SavedGames', '__EFMigrationsHistory')";
                    await using var reader = await command.ExecuteReaderAsync();
                    while (await reader.ReadAsync()) tables.Add(reader.GetString(0));
                }
                tables.Should().BeEquivalentTo(
                    "LeaderboardEntries", "SavedGames", "__EFMigrationsHistory");
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (string path in new[] { freshPath, legacyPath })
            {
                foreach (string suffix in new[] { "", "-shm", "-wal" })
                {
                    string file = path + suffix;
                    if (File.Exists(file)) File.Delete(file);
                }
            }
        }
    }

    private static ServiceProvider BuildProvider(string path)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddYambInfrastructure($"Data Source={path}");
        return services.BuildServiceProvider();
    }
}
