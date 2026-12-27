using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Yamb.Application.Interfaces;
using Yamb.Application.Options;
using Yamb.Infrastructure.Learning;
using Yamb.Infrastructure.Persistence;
using Yamb.Infrastructure.Telemetry;

namespace Yamb.Infrastructure;

public static class YambInfrastructureExtensions
{
    public static IServiceCollection AddYambInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("YambDb") ?? "Data Source=yamb.db";
        services.AddYambInfrastructure(connectionString);
        services.AddOptions<LeaderboardOptions>()
            .Bind(configuration.GetSection(LeaderboardOptions.SectionName));

        return services;
    }

    public static IServiceCollection AddYambInfrastructure(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddLogging(builder =>
        {
            string logPath = Path.Combine(InfrastructureDataPaths.DataDirectory, "logs", "infrastructure.log");
            builder.AddProvider(new InfrastructureFileLoggerProvider(logPath));
        });
        services.AddDbContextFactory<YambDbContext>(options => options.UseSqlite(connectionString));
        // Also register scoped DbContext for components that still resolve it.
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<YambDbContext>>().CreateDbContext());
        services.AddSingleton<IGameRepository, EfGameRepository>();
        services.AddSingleton<ILeaderboardRepository, EfLeaderboardRepository>();
        services.RemoveAll<IGameHistoryRepository>();
        services.AddSingleton<IGameHistoryRepository, EfGameHistoryRepository>();
        services.RemoveAll<IAchievementStore>();
        services.AddSingleton<IAchievementStore, JsonAchievementStore>();
        services.RemoveAll<IBotExperienceStore>();
        services.AddSingleton<IBotExperienceStore, JsonBotExperienceStore>();
        services.RemoveAll<IAnalyticsService>();
        services.AddSingleton<IAnalyticsService, JsonFileAnalyticsService>();
        services.RemoveAll<IDomainEventPublisher>();
        services.AddSingleton<IDomainEventPublisher, JsonFileDomainEventPublisher>();
        services.AddOptions<LeaderboardOptions>();

        return services;
    }

    // Keep in sync with the first EF Core migration file name.
    private const string InitialMigrationId = "20261129125407_InitialSchema";
    private const string InitialMigrationProductVersion = "8.0.11";

    public static async Task InitializeYambDatabaseAsync(this IServiceProvider provider)
    {
        var factory = provider.GetRequiredService<IDbContextFactory<YambDbContext>>();
        await using var db = await factory.CreateDbContextAsync();

        await StampLegacyDatabaseAsync(db);
        await db.Database.MigrateAsync();
    }

    /// <summary>
    /// Older builds used EnsureCreated plus a SchemaMetadata table. Stamp that
    /// baseline so EF Core does not try to recreate tables that already exist.
    /// </summary>
    private static async Task StampLegacyDatabaseAsync(YambDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync();

        await db.Database.ExecuteSqlRawAsync(
            "CREATE TABLE IF NOT EXISTS \"__EFMigrationsHistory\" (" +
            "\"MigrationId\" TEXT NOT NULL CONSTRAINT \"PK___EFMigrationsHistory\" PRIMARY KEY, " +
            "\"ProductVersion\" TEXT NOT NULL)");

        if (await TableExistsAsync(connection, "__EFMigrationsHistory", hasRows: true))
            return;

        bool legacySchema =
            await TableExistsAsync(connection, "SavedGames") &&
            await TableExistsAsync(connection, "LeaderboardEntries");
        if (!legacySchema) return;

        // Additive upgrades for legacy/EnsureCreated databases (no migration history).
        await EnsureColumnExistsAsync(connection, "LeaderboardEntries", "GameId", "TEXT NULL");
        await EnsureIndexExistsAsync(connection, "LeaderboardEntries", "IX_LeaderboardEntries_GameId_Participants",
            "\"GameId\", \"PlayerName\"");
        await EnsureColumnExistsAsync(connection, "LeaderboardEntries", "ColumnCount", "INTEGER NOT NULL DEFAULT 7");
        await EnsureIndexExistsAsync(connection, "LeaderboardEntries", "IX_LeaderboardEntries_ColumnCount_Score",
            "\"ColumnCount\", \"Score\"");

        await db.Database.ExecuteSqlRawAsync(
            "INSERT OR IGNORE INTO \"__EFMigrationsHistory\" " +
            "(\"MigrationId\", \"ProductVersion\") VALUES ({0}, {1})",
            InitialMigrationId,
            InitialMigrationProductVersion);

        // If schema already contains columns added by later migrations, mark them applied.
        if (await ColumnExistsAsync(connection, "LeaderboardEntries", "GameId"))
        {
            await db.Database.ExecuteSqlRawAsync(
                "INSERT OR IGNORE INTO \"__EFMigrationsHistory\" " +
                "(\"MigrationId\", \"ProductVersion\") VALUES ({0}, {1})",
                "20261210120000_AddLeaderboardGameId",
                InitialMigrationProductVersion);
        }

        if (await ColumnExistsAsync(connection, "LeaderboardEntries", "ColumnCount"))
        {
            await db.Database.ExecuteSqlRawAsync(
                "INSERT OR IGNORE INTO \"__EFMigrationsHistory\" " +
                "(\"MigrationId\", \"ProductVersion\") VALUES ({0}, {1})",
                "20261214153631_LeaderboardByColumnCount",
                InitialMigrationProductVersion);
        }

        if (await ColumnExistsAsync(connection, "LeaderboardEntries", "DiceCount") &&
            await ColumnExistsAsync(connection, "LeaderboardEntries", "Mode") &&
            await TableExistsAsync(connection, "GameHistory"))
        {
            await db.Database.ExecuteSqlRawAsync(
                "INSERT OR IGNORE INTO \"__EFMigrationsHistory\" " +
                "(\"MigrationId\", \"ProductVersion\") VALUES ({0}, {1})",
                "20261227152126_AddLeaderboardMetadataAndGameHistory",
                "10.0.16");
        }
    }

    private static async Task<bool> TableExistsAsync(
        System.Data.Common.DbConnection connection,
        string tableName,
        bool hasRows = false)
    {
        using var command = connection.CreateCommand();
        command.CommandText = hasRows
            ? $"SELECT COUNT(1) FROM \"{tableName}\""
            : "SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND name = @name";
        if (!hasRows)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@name";
            parameter.Value = tableName;
            command.Parameters.Add(parameter);
        }
        return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
    }

    private static async Task<bool> ColumnExistsAsync(System.Data.Common.DbConnection connection, string tableName, string columnName)
    {
        using var check = connection.CreateCommand();
        check.CommandText = $"PRAGMA table_info(\"{tableName}\")";
        await using var reader = await check.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static async Task EnsureColumnExistsAsync(
        System.Data.Common.DbConnection connection,
        string tableName,
        string columnName,
        string columnSqlType)
    {
        if (await ColumnExistsAsync(connection, tableName, columnName)) return;
        using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE \"{tableName}\" ADD COLUMN \"{columnName}\" {columnSqlType}";
        await alter.ExecuteNonQueryAsync();
    }

    private static async Task EnsureIndexExistsAsync(
        System.Data.Common.DbConnection connection,
        string tableName,
        string indexName,
        string columnsSql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"CREATE INDEX IF NOT EXISTS \"{indexName}\" ON \"{tableName}\" ({columnsSql})";
        await command.ExecuteNonQueryAsync();
    }
}
