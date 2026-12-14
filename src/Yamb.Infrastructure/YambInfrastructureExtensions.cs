using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
        services.AddLogging();
        services.AddDbContextFactory<YambDbContext>(options => options.UseSqlite(connectionString));
        services.AddScoped<IGameRepository, EfGameRepository>();
        services.AddScoped<ILeaderboardRepository, EfLeaderboardRepository>();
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
        using var scope = provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<YambDbContext>>();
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

        await db.Database.ExecuteSqlRawAsync(
            "INSERT OR IGNORE INTO \"__EFMigrationsHistory\" " +
            "(\"MigrationId\", \"ProductVersion\") VALUES ({0}, {1})",
            InitialMigrationId,
            InitialMigrationProductVersion);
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
}
