using System.Data.Common;
using System.Diagnostics;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Application.Services;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;
using Yamb.Infrastructure;
using Yamb.Infrastructure.Persistence;

namespace Yamb.Infrastructure.Tests;

public class StatsAggregateTests
{
    private static (IDbContextFactory<YambDbContext> Factory, SqliteConnection Connection) CreateFactory()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<YambDbContext>()
            .UseSqlite(connection)
            .Options;
        using (var db = new YambDbContext(options))
            db.Database.EnsureCreated();
        return (new TestDbContextFactory(options), connection);
    }

    private static GameHistoryEntry Entry(GameMode mode, DateTime when, params (string Name, int Score)[] players) =>
        new(Guid.NewGuid(), mode, 7, 6, when,
            players.Select(player => new PlayerScoreDto(player.Name, player.Score)).ToList());

    private static async Task SeedAsync(EfGameHistoryRepository repo)
    {
        var now = DateTime.UtcNow;
        await repo.RecordAsync(Entry(GameMode.VersusComputer, now.AddMinutes(-10), ("Ana", 500), ("Bot", 400)));
        await repo.RecordAsync(Entry(GameMode.VersusComputer, now.AddMinutes(-9), ("Ana", 300), ("Bot", 400)));
        await repo.RecordAsync(Entry(GameMode.TwoPlayer, now.AddMinutes(-8), ("Ana", 600), ("Bane", 500), ("Ceca", 400)));
        await repo.RecordAsync(Entry(GameMode.SinglePlayer, now.AddMinutes(-7), ("Solo", 300)));
        await repo.RecordAsync(Entry(GameMode.VersusComputer, now.AddMinutes(-6), ("Ana", 450), ("Bot", 400)));
        await repo.RecordAsync(Entry(GameMode.VersusComputer, now.AddMinutes(-5), ("Ana", 400), ("Bot", 400)));
    }

    [Fact]
    public async Task AggregateStats_MatchesExpectedAcrossModesAndStreak()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfGameHistoryRepository(factory);
        await SeedAsync(repo);

        var stats = await repo.GetStatsAggregateAsync(3);

        stats.TotalGames.Should().Be(6);
        stats.SoloGames.Should().Be(1);
        stats.LocalGames.Should().Be(1);
        stats.BotGames.Should().Be(4);
        stats.LanGames.Should().Be(0);
        stats.BotWins.Should().Be(2);
        stats.BotLosses.Should().Be(1);
        stats.BotDraws.Should().Be(1);
        stats.CurrentBotWinStreak.Should().Be(0);
        stats.BestScore.Should().Be(600);
        stats.AverageScore.Should().Be(431);
        stats.RecentGames.Should().HaveCount(3);
        stats.RecentGames[0].Mode.Should().Be(GameMode.VersusComputer);
        stats.RecentGames[0].Players[0].Score.Should().Be(400);
    }

    [Fact]
    public async Task AggregateStats_CurrentBotWinStreak_CountsOnlyNewestWinningRun()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfGameHistoryRepository(factory);
        var now = DateTime.UtcNow;
        await repo.RecordAsync(Entry(GameMode.VersusComputer, now.AddMinutes(-5), ("Ana", 100), ("Bot", 400)));
        await repo.RecordAsync(Entry(GameMode.VersusComputer, now.AddMinutes(-4), ("Ana", 500), ("Bot", 400)));
        await repo.RecordAsync(Entry(GameMode.VersusComputer, now.AddMinutes(-3), ("Ana", 600), ("Bot", 400)));
        await repo.RecordAsync(Entry(GameMode.SinglePlayer, now.AddMinutes(-1), ("Ana", 700)));

        var stats = await repo.GetStatsAggregateAsync(10);

        stats.CurrentBotWinStreak.Should().Be(2);
        stats.BotWins.Should().Be(2);
        stats.BotLosses.Should().Be(1);
        stats.BestScore.Should().Be(700);
        stats.AverageScore.Should().Be(475);
    }

    [Fact]
    public async Task StatsService_UsesAggregateRepositoryAndMatchesInMemorySemantics()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var efRepo = new EfGameHistoryRepository(factory);
        await SeedAsync(efRepo);

        var fromEf = await new StatsService(efRepo).GetStatsAsync();
        var memory = new MemoryHistoryRepository(await efRepo.GetRecentAsync(int.MaxValue));
        var fromMemory = await new StatsService(memory).GetStatsAsync();

        fromEf.Should().BeEquivalentTo(fromMemory, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task PlayerStatsAggregate_MatchesExpectedRecords()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfGameHistoryRepository(factory);
        await SeedAsync(repo);

        var players = await repo.GetPlayerStatsAggregateAsync();

        players.Select(player => player.Name).Should().Equal("Ana", "Solo", "Bane", "Ceca");
        var ana = players[0];
        ana.Games.Should().Be(5);
        ana.Wins.Should().Be(3);
        ana.Draws.Should().Be(1);
        ana.AverageScore.Should().Be(450);
        ana.BestScore.Should().Be(600);
        ana.BotGames.Should().Be(4);
        ana.BotWins.Should().Be(2);
        players.Should().NotContain(player => player.Name == "Bot");
    }

    [Fact]
    public async Task PlayerStatsAggregate_CountsSharedTopScoreAsDraw()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfGameHistoryRepository(factory);
        await repo.RecordAsync(Entry(GameMode.TwoPlayer, DateTime.UtcNow, ("Ana", 500), ("Bane", 500)));

        var players = await repo.GetPlayerStatsAggregateAsync();

        players.Should().HaveCount(2);
        players.Should().OnlyContain(player => player.Draws == 1 && player.Wins == 0);
    }

    [Fact]
    public async Task StatsService_UsesAggregatePlayerStats()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfGameHistoryRepository(factory);
        await SeedAsync(repo);

        var stats = await new StatsService(repo).GetPlayerStatsAsync();
        var aggregate = await repo.GetPlayerStatsAggregateAsync();
        stats.Should().BeEquivalentTo(aggregate, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task AggregateStats_MatchesInMemoryFallback_OnCorruptHistoryRows()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var now = DateTime.UtcNow;
        using (var db = factory.CreateDbContext())
        {
            db.GameHistory.AddRange(
                new GameHistoryEntity
                {
                    GameId = Guid.NewGuid(),
                    Mode = GameMode.SinglePlayer,
                    ColumnCount = 7,
                    DiceCount = 6,
                    CompletedAt = now.AddMinutes(-7),
                    PlayersJson = "not json"
                },
                new GameHistoryEntity
                {
                    GameId = Guid.NewGuid(),
                    Mode = GameMode.TwoPlayer,
                    ColumnCount = 7,
                    DiceCount = 6,
                    CompletedAt = now.AddMinutes(-6),
                    PlayersJson = "{}"
                },
                new GameHistoryEntity
                {
                    GameId = Guid.NewGuid(),
                    Mode = GameMode.SinglePlayer,
                    ColumnCount = 7,
                    DiceCount = 6,
                    CompletedAt = now.AddMinutes(-5),
                    PlayersJson = "[{\"Name\":\"Ana\"}]"
                },
                new GameHistoryEntity
                {
                    GameId = Guid.NewGuid(),
                    Mode = GameMode.TwoPlayer,
                    ColumnCount = 7,
                    DiceCount = 6,
                    CompletedAt = now.AddMinutes(-4),
                    PlayersJson = "[{\"Score\":500},{\"Name\":\"Bane\"}]"
                },
                new GameHistoryEntity
                {
                    GameId = Guid.NewGuid(),
                    Mode = GameMode.VersusComputer,
                    ColumnCount = 7,
                    DiceCount = 6,
                    CompletedAt = now.AddMinutes(-3),
                    PlayersJson = "[{\"Name\":\"Ana\",\"Score\":500},{\"Name\":\"Bot\"}]"
                },
                new GameHistoryEntity
                {
                    GameId = Guid.NewGuid(),
                    Mode = GameMode.VersusComputer,
                    ColumnCount = 7,
                    DiceCount = 6,
                    CompletedAt = now.AddMinutes(-2),
                    PlayersJson = "[{\"Name\":\"Ceca\",\"Score\":300},{\"Name\":\"Bot\",\"Score\":200}]"
                },
                new GameHistoryEntity
                {
                    GameId = Guid.NewGuid(),
                    Mode = GameMode.TwoPlayer,
                    ColumnCount = 7,
                    DiceCount = 6,
                    CompletedAt = now.AddMinutes(-1),
                    PlayersJson = "[{\"Name\":\"Ana\",\"Score\":10},5]"
                });
            await db.SaveChangesAsync();
        }

        var repo = new EfGameHistoryRepository(factory);
        var entries = await repo.GetRecentAsync(int.MaxValue);
        var memory = new MemoryHistoryRepository(entries);

        var sqlStats = await repo.GetStatsAggregateAsync(10);
        var memoryStats = await new StatsService(memory).GetStatsAsync();
        sqlStats.Should().BeEquivalentTo(memoryStats, options => options.WithStrictOrdering());

        var sqlPlayers = await repo.GetPlayerStatsAggregateAsync();
        var memoryPlayers = await new StatsService(memory).GetPlayerStatsAsync();
        sqlPlayers.Should().BeEquivalentTo(memoryPlayers, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task AggregateStats_HandlesTenThousandHistoryRows()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var now = DateTime.UtcNow;
        using (var db = factory.CreateDbContext())
        {
            var rows = new List<GameHistoryEntity>(10_000);
            for (int i = 0; i < 10_000; i++)
            {
                int score = i % 1000;
                rows.Add(new GameHistoryEntity
                {
                    GameId = Guid.NewGuid(),
                    Mode = GameMode.SinglePlayer,
                    ColumnCount = 7,
                    DiceCount = 6,
                    CompletedAt = now.AddSeconds(-i),
                    PlayersJson = System.Text.Json.JsonSerializer.Serialize(
                        new[] { new PlayerScoreDto("Bulk", score) })
                });
            }

            db.GameHistory.AddRange(rows);
            await db.SaveChangesAsync();
        }

        var repo = new EfGameHistoryRepository(factory);
        var stopwatch = Stopwatch.StartNew();
        var stats = await repo.GetStatsAggregateAsync(10);
        var players = await repo.GetPlayerStatsAggregateAsync();
        stopwatch.Stop();

        stats.TotalGames.Should().Be(10_000);
        stats.SoloGames.Should().Be(10_000);
        stats.BestScore.Should().Be(999);
        stats.RecentGames.Should().HaveCount(10);
        players.Should().ContainSingle();
        players[0].Name.Should().Be("Bulk");
        players[0].Games.Should().Be(10_000);
        players[0].Wins.Should().Be(10_000);
        players[0].BestScore.Should().Be(999);
        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(15));
    }

    private sealed class MemoryHistoryRepository(IReadOnlyList<GameHistoryEntry> entries) : IGameHistoryRepository
    {
        public Task RecordAsync(GameHistoryEntry entry) => Task.CompletedTask;
        public Task<IReadOnlyList<GameHistoryEntry>> GetRecentAsync(int count) =>
            Task.FromResult<IReadOnlyList<GameHistoryEntry>>(entries.OrderByDescending(e => e.CompletedAt).Take(count).ToList());
        public Task ClearAsync() => Task.CompletedTask;
    }
}

public class LeaderboardConcurrencyTests
{
    private static (IDbContextFactory<YambDbContext> Factory, SqliteConnection Connection) CreateFactory()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<YambDbContext>()
            .UseSqlite(connection)
            .Options;
        using (var db = new YambDbContext(options))
            db.Database.EnsureCreated();
        return (new TestDbContextFactory(options), connection);
    }

    [Fact]
    public async Task UniqueFilteredIndex_RejectsDuplicateGamePlayerRows()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfLeaderboardRepository(factory);
        var gameId = Guid.NewGuid();

        (await repo.SubmitScoreAsync(gameId, 7, "Ana", 100, 50, 6, GameMode.SinglePlayer)).Should().BeTrue();

        await using var db = factory.CreateDbContext();
        db.LeaderboardEntries.Add(new LeaderboardEntryEntity
        {
            Id = Guid.NewGuid(),
            GameId = gameId,
            Participants = "Ana",
            Score = 100,
            AchievedAt = DateTime.UtcNow,
            ColumnCount = 7,
            DiceCount = 6,
            Mode = GameMode.SinglePlayer
        });
        var act = () => db.SaveChangesAsync();
        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task UniqueFilteredIndex_AllowsMultipleRowsWithoutGameId()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfLeaderboardRepository(factory);

        (await repo.SubmitScoreAsync((Guid?)null, 7, "Ana", 100, 50, 6, GameMode.SinglePlayer)).Should().BeTrue();
        (await repo.SubmitScoreAsync((Guid?)null, 7, "Ana", 90, 50, 6, GameMode.SinglePlayer)).Should().BeTrue();
        (await repo.GetTopAsync(7, 10)).Should().HaveCount(2);
    }

    [Fact]
    public async Task LeaderboardService_DoesNotShareStaticSubmitGateAcrossInstances()
    {
        var (factory, connection) = CreateFactory();
        using var _ = connection;
        var repo = new EfLeaderboardRepository(factory);
        var gateField = typeof(LeaderboardService).GetField(
            "_submitGate",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        gateField.Should().NotBeNull();
        static Microsoft.Extensions.Options.IOptions<Yamb.Application.Options.LeaderboardOptions> Options() =>
            Microsoft.Extensions.Options.Options.Create(new Yamb.Application.Options.LeaderboardOptions());
        var first = new LeaderboardService(repo, Options());
        var second = new LeaderboardService(repo, Options());

        gateField!.GetValue(first).Should().NotBeSameAs(gateField.GetValue(second));
        (await first.SubmitScoreAsync(7, Guid.Empty, "A", 10)).Should().BeTrue();
        (await second.SubmitScoreAsync(7, Guid.Empty, "B", 20)).Should().BeTrue();
    }
}

public class AchievementStoreHardeningTests
{
    private static string NewDirectory(string prefix)
    {
        string directory = Path.Combine(Path.GetTempPath(), prefix + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    [Fact]
    public async Task CorruptPrimary_RecoversBackupAndRewritesValidFile()
    {
        string directory = NewDirectory("yamb-achievements-recovery");
        string path = Path.Combine(directory, "achievements.json");
        try
        {
            var store = new JsonAchievementStore(path);
            var first = new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);
            (await store.UnlockAsync("first_game", first)).Should().BeTrue();
            (await store.UnlockAsync("second_game", first.AddMinutes(1))).Should().BeTrue();
            File.Exists(path + ".bak").Should().BeTrue();
            File.WriteAllText(path, "{ corrupted");

            var recovered = new JsonAchievementStore(path);
            var all = await recovered.GetAllAsync();
            all.Should().ContainKey("first_game");

            (await recovered.UnlockAsync("third_game", first.AddMinutes(2))).Should().BeTrue();
            var reloaded = new JsonAchievementStore(path);
            var persisted = await reloaded.GetAllAsync();
            persisted.Should().ContainKeys("first_game", "third_game");
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task CorruptPrimaryWithoutBackup_StartsEmptyAndRepairsOnNextSave()
    {
        string directory = NewDirectory("yamb-achievements-corrupt");
        string path = Path.Combine(directory, "achievements.json");
        try
        {
            File.WriteAllText(path, "not json at all");
            var store = new JsonAchievementStore(path);
            (await store.GetAllAsync()).Should().BeEmpty();

            (await store.UnlockAsync("first_game", DateTime.UtcNow)).Should().BeTrue();
            var reloaded = new JsonAchievementStore(path);
            (await reloaded.GetAllAsync()).Should().ContainKey("first_game");
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveFailure_ReturnsFalseAndDoesNotReportUnlock()
    {
        string directory = NewDirectory("yamb-achievements-failure");
        string path = Path.Combine(directory, "achievements.json");
        Directory.CreateDirectory(path);
        try
        {
            var store = new JsonAchievementStore(path);
            (await store.UnlockAsync("first_game", DateTime.UtcNow)).Should().BeFalse();
            (await store.GetAllAsync()).Should().NotContainKey("first_game");
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }
}

public class InMemoryGameRepositoryTests
{
    [Fact]
    public async Task SaveListGetAndDelete_RoundTripsGames()
    {
        var repository = new InMemoryGameRepository();
        var first = new YambGame(GameMode.SinglePlayer, new[] { new Player("Ana") });
        var second = new YambGame(GameMode.TwoPlayer, new[] { new Player("Bane"), new Player("Ceca") });

        await repository.SaveAsync(first);
        await repository.SaveAsync(second);
        (await repository.GetByIdAsync(first.Id)).Should().BeSameAs(first);
        (await repository.GetByIdAsync(Guid.NewGuid())).Should().BeNull();

        var summaries = await repository.ListSummariesAsync();
        summaries.Select(summary => summary.Id).Should().BeEquivalentTo(new[] { first.Id, second.Id });
        summaries[0].SavedAt.Should().BeOnOrAfter(summaries[1].SavedAt);

        await repository.DeleteAsync(first.Id);
        (await repository.GetByIdAsync(first.Id)).Should().BeNull();
        (await repository.ListSummariesAsync()).Should().ContainSingle().Which.Id.Should().Be(second.Id);
    }
}

public class InfrastructureFileLoggerTests
{
    [Fact]
    public void Logger_TrimsLargeFileAndRespectsLevelAndScope()
    {
        string directory = Path.Combine(Path.GetTempPath(), "yamb-infra-log-trim-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "infrastructure.log");
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(path, new string('x', InfrastructureFileLoggerProvider.MaxLogCharacters * 2 + 1000));
            var provider = new InfrastructureFileLoggerProvider(path);
            var logger = provider.CreateLogger("Test.Category");

            logger.IsEnabled(LogLevel.Debug).Should().BeFalse();
            logger.IsEnabled(LogLevel.Warning).Should().BeTrue();
            logger.BeginScope("scope").Should().BeNull();
            logger.LogWarning("after-trim");
            provider.Dispose();

            string text = File.ReadAllText(path);
            text.Should().Contain("after-trim");
            text.Length.Should().BeLessThan(InfrastructureFileLoggerProvider.MaxLogCharacters + 1000);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Logger_WriteFailure_DoesNotThrow()
    {
        string directory = Path.Combine(Path.GetTempPath(), "yamb-infra-log-fail-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var provider = new InfrastructureFileLoggerProvider(directory);
            var logger = provider.CreateLogger("Test.Category");

            var act = () => logger.LogError("cannot write");

            act.Should().NotThrow();
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Logger_WritesWarningsAndErrorsToFile()
    {
        string directory = Path.Combine(Path.GetTempPath(), "yamb-infra-log-tests-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "logs", "infrastructure.log");
        try
        {
            var provider = new InfrastructureFileLoggerProvider(path);
            var logger = provider.CreateLogger("Test.Category");
            logger.LogDebug("ignored-debug");
            logger.LogWarning("careful {Value}", 42);
            logger.LogError(new InvalidOperationException("boom"), "failed");

            string text = File.ReadAllText(path);
            text.Should().NotContain("ignored-debug");
            text.Should().Contain("careful 42");
            text.Should().Contain("failed");
            text.Should().Contain("InvalidOperationException");
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }
}


public class MigrationHardeningTests
{
    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
    private static ServiceProvider BuildProvider(string path)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddYambInfrastructure($"Data Source={path}");
        return services.BuildServiceProvider();
    }

    private static async Task WithDatabaseAsync(string path, Func<DbConnection, Task> action)
    {
        await using var connection = new SqliteConnection($"Data Source={path}");
        await connection.OpenAsync();
        await action(connection);
    }

    private static async Task<bool> TableExistsAsync(DbConnection connection, string table)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@name";
        AddParameter(command, "@name", table);
        return Convert.ToInt32(await command.ExecuteScalarAsync()) == 1;
    }

    private static async Task<bool> ColumnExistsAsync(DbConnection connection, string table, string column)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info(\"{table}\")";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static async Task<bool> IndexIsUniquePartialAsync(SqliteConnection connection, string name)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA index_list('LeaderboardEntries')";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            if (!string.Equals(reader.GetString(1), name, StringComparison.Ordinal)) continue;
            return reader.GetInt32(2) == 1 && reader.FieldCount > 4 && reader.GetInt32(4) == 1;
        }
        return false;
    }

    private static async Task<string> IntegrityCheckAsync(SqliteConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check";
        return Convert.ToString(await command.ExecuteScalarAsync()) ?? string.Empty;
    }

    [Fact]
    public async Task FreshDatabase_AppliesAllMigrationsAndHasMergedSchema()
    {
        string path = Path.Combine(Path.GetTempPath(), "yamb-migration-tests", $"{Guid.NewGuid():N}.db");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            await using (var provider = BuildProvider(path))
                await provider.InitializeYambDatabaseAsync();

            var options = new DbContextOptionsBuilder<YambDbContext>().UseSqlite($"Data Source={path}").Options;
            await using (var db = new YambDbContext(options))
            {
                (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
                db.Database.HasPendingModelChanges().Should().BeFalse();
            }

            await using var connection = new SqliteConnection($"Data Source={path}");
            await connection.OpenAsync();
            (await IntegrityCheckAsync(connection)).Should().Be("ok");
            (await TableExistsAsync(connection, "GameHistory")).Should().BeTrue();
            (await ColumnExistsAsync(connection, "LeaderboardEntries", "DiceCount")).Should().BeTrue();
            (await ColumnExistsAsync(connection, "LeaderboardEntries", "Mode")).Should().BeTrue();
            (await IndexIsUniquePartialAsync(connection, "IX_LeaderboardEntries_GameId_Participants")).Should().BeTrue();

            await using var history = connection.CreateCommand();
            history.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId";
            var migrations = new List<string>();
            await using (var reader = await history.ExecuteReaderAsync())
                while (await reader.ReadAsync()) migrations.Add(reader.GetString(0));
            migrations.Should().Equal(
                "20261129125407_InitialSchema",
                "20261210120000_AddLeaderboardGameId",
                "20261214153631_LeaderboardByColumnCount",
                "20261227152126_AddLeaderboardMetadataAndGameHistory");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (string suffix in new[] { "", "-shm", "-wal" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
        }
    }

    [Fact]
    public async Task Legacy100Database_WithoutMigrationHistory_UpgradesToMergedSchema()
    {
        string path = Path.Combine(Path.GetTempPath(), "yamb-migration-tests", $"{Guid.NewGuid():N}.db");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            await WithDatabaseAsync(path, async connection =>
            {
                await using var create = connection.CreateCommand();
                create.CommandText = """
                    CREATE TABLE SavedGames (Id TEXT PRIMARY KEY, Mode INTEGER NOT NULL, SnapshotJson TEXT NOT NULL, PlayerNames TEXT NOT NULL, SavedAt TEXT NOT NULL);
                    CREATE TABLE LeaderboardEntries (Id TEXT PRIMARY KEY, PlayerName TEXT NOT NULL, Score INTEGER NOT NULL, AchievedAt TEXT NOT NULL);
                    CREATE TABLE SchemaMetadata (Id INTEGER PRIMARY KEY, Version INTEGER NOT NULL);
                    INSERT INTO LeaderboardEntries (Id, PlayerName, Score, AchievedAt) VALUES ('id-1', 'Ana', 100, '2026-01-01T00:00:00Z');
                    """;
                await create.ExecuteNonQueryAsync();
            });

            await using (var provider = BuildProvider(path))
                await provider.InitializeYambDatabaseAsync();

            await WithDatabaseAsync(path, async connection =>
            {
                (await TableExistsAsync(connection, "GameHistory")).Should().BeTrue();
                (await ColumnExistsAsync(connection, "LeaderboardEntries", "ColumnCount")).Should().BeTrue();
                (await ColumnExistsAsync(connection, "LeaderboardEntries", "DiceCount")).Should().BeTrue();
                (await ColumnExistsAsync(connection, "LeaderboardEntries", "Mode")).Should().BeTrue();
                (await IndexIsUniquePartialAsync((SqliteConnection)connection, "IX_LeaderboardEntries_GameId_Participants")).Should().BeTrue();
                (await IntegrityCheckAsync((SqliteConnection)connection)).Should().Be("ok");
            });
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (string suffix in new[] { "", "-shm", "-wal" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
        }
    }

    [Fact]
    public async Task Database123_UpgradesThroughColumnCountAndMergedMetadata()
    {
        string path = Path.Combine(Path.GetTempPath(), "yamb-migration-tests", $"{Guid.NewGuid():N}.db");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            var options = new DbContextOptionsBuilder<YambDbContext>().UseSqlite($"Data Source={path}").Options;
            await using (var db = new YambDbContext(options))
            {
                var migrator = db.GetService<IMigrator>();
                await migrator.MigrateAsync("20261210120000_AddLeaderboardGameId");
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO LeaderboardEntries (Id, GameId, PlayerName, Score, AchievedAt) VALUES ({0}, {1}, 'Ana', 100, '2026-01-01T00:00:00Z')",
                    Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
            }

            await using (var provider = BuildProvider(path))
                await provider.InitializeYambDatabaseAsync();

            await WithDatabaseAsync(path, async connection =>
            {
                (await TableExistsAsync(connection, "GameHistory")).Should().BeTrue();
                (await ColumnExistsAsync(connection, "LeaderboardEntries", "ColumnCount")).Should().BeTrue();
                (await ColumnExistsAsync(connection, "LeaderboardEntries", "DiceCount")).Should().BeTrue();
                (await ColumnExistsAsync(connection, "LeaderboardEntries", "Mode")).Should().BeTrue();
                await using var count = connection.CreateCommand();
                count.CommandText = "SELECT COUNT(*) FROM LeaderboardEntries";
                Convert.ToInt32(await count.ExecuteScalarAsync()).Should().Be(1);
            });

            await using (var db = new YambDbContext(options))
            {
                (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
                db.Database.HasPendingModelChanges().Should().BeFalse();
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (string suffix in new[] { "", "-shm", "-wal" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
        }
    }

    [Fact]
    public async Task Database126_DeduplicatesLeaderboardAndCreatesUniquePartialIndex()
    {
        string path = Path.Combine(Path.GetTempPath(), "yamb-migration-tests", $"{Guid.NewGuid():N}.db");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            var options = new DbContextOptionsBuilder<YambDbContext>().UseSqlite($"Data Source={path}").Options;
            string gameId = Guid.NewGuid().ToString();
            await using (var db = new YambDbContext(options))
            {
                var migrator = db.GetService<IMigrator>();
                await migrator.MigrateAsync("20261214153631_LeaderboardByColumnCount");
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO LeaderboardEntries (Id, GameId, PlayerName, Score, AchievedAt, ColumnCount) VALUES ({0}, {1}, 'Ana', 100, '2026-01-01T00:00:00Z', 7)",
                    Guid.NewGuid().ToString(), gameId);
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO LeaderboardEntries (Id, GameId, PlayerName, Score, AchievedAt, ColumnCount) VALUES ({0}, {1}, 'Ana', 120, '2026-01-02T00:00:00Z', 7)",
                    Guid.NewGuid().ToString(), gameId);
            }

            await using (var provider = BuildProvider(path))
                await provider.InitializeYambDatabaseAsync();

            await WithDatabaseAsync(path, async connection =>
            {
                await using var count = connection.CreateCommand();
                count.CommandText = "SELECT COUNT(*) FROM LeaderboardEntries WHERE GameId = @game AND PlayerName = 'Ana'";
                AddParameter(count, "@game", gameId);
                Convert.ToInt32(await count.ExecuteScalarAsync()).Should().Be(1);
                (await IndexIsUniquePartialAsync((SqliteConnection)connection, "IX_LeaderboardEntries_GameId_Participants")).Should().BeTrue();
                (await IntegrityCheckAsync((SqliteConnection)connection)).Should().Be("ok");
            });

            await using (var db = new YambDbContext(options))
            {
                (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
                db.Database.HasPendingModelChanges().Should().BeFalse();
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (string suffix in new[] { "", "-shm", "-wal" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
        }
    }
}
