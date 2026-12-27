using System.Data;
using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;

namespace Yamb.Infrastructure.Persistence;

public sealed class EfGameHistoryRepository : IGameHistoryRepository, IGameHistoryAggregateRepository
{
    private readonly IDbContextFactory<YambDbContext> _dbFactory;
    private readonly ILogger<EfGameHistoryRepository> _logger;

    public EfGameHistoryRepository(
        IDbContextFactory<YambDbContext> dbFactory,
        ILogger<EfGameHistoryRepository>? logger = null)
    {
        _dbFactory = dbFactory;
        _logger = logger ?? NullLogger<EfGameHistoryRepository>.Instance;
    }

    public async Task RecordAsync(GameHistoryEntry entry)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (await db.GameHistory.AsNoTracking().AnyAsync(item => item.GameId == entry.GameId))
            return;

        db.GameHistory.Add(new GameHistoryEntity
        {
            GameId = entry.GameId,
            Mode = entry.Mode,
            ColumnCount = entry.ColumnCount,
            DiceCount = entry.DiceCount,
            CompletedAt = entry.CompletedAt,
            PlayersJson = JsonSerializer.Serialize(entry.Players)
        });
        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<GameHistoryEntry>> GetRecentAsync(int count)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var rows = await db.GameHistory
            .AsNoTracking()
            .OrderByDescending(item => item.CompletedAt)
            .Take(count)
            .ToListAsync();

        var result = new List<GameHistoryEntry>(rows.Count);
        foreach (var row in rows)
        {
            IReadOnlyList<PlayerScoreDto> players;
            try
            {
                players = JsonSerializer.Deserialize<List<PlayerScoreDto>>(row.PlayersJson)
                    ?? new List<PlayerScoreDto>();
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Skipping unreadable players JSON for history game {GameId}.", row.GameId);
                players = new List<PlayerScoreDto>();
            }

            result.Add(new GameHistoryEntry(
                row.GameId,
                row.Mode,
                row.ColumnCount,
                row.DiceCount,
                row.CompletedAt,
                players));
        }

        return result;
    }

    public async Task ClearAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await db.GameHistory.ExecuteDeleteAsync();
    }

    public async Task<GameStatsDto> GetStatsAggregateAsync(int recentCount)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();
        int botMode = (int)GameMode.VersusComputer;

        int solo = 0, local = 0, bot = 0, lan = 0, total = 0;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Mode, COUNT(*) FROM GameHistory GROUP BY Mode";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                int mode = reader.GetInt32(0);
                int count = reader.GetInt32(1);
                total += count;
                switch ((GameMode)mode)
                {
                    case GameMode.SinglePlayer: solo = count; break;
                    case GameMode.TwoPlayer: local = count; break;
                    case GameMode.VersusComputer: bot = count; break;
                    case GameMode.Lan: lan = count; break;
                }
            }
        }

        int botWins = 0, botLosses = 0, botDraws = 0, botHumanCount = 0, botHumanMax = 0;
        long botHumanSum = 0;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT
                    COALESCE(SUM(CASE WHEN h > o THEN 1 ELSE 0 END), 0),
                    COALESCE(SUM(CASE WHEN h < o THEN 1 ELSE 0 END), 0),
                    COALESCE(SUM(CASE WHEN h = o THEN 1 ELSE 0 END), 0),
                    COUNT(*),
                    COALESCE(SUM(h), 0),
                    COALESCE(MAX(h), 0)
                FROM (
                    SELECT COALESCE(CAST(json_extract(PlayersJson, '$[0].Score') AS INTEGER), 0) AS h,
                           COALESCE(CAST(json_extract(PlayersJson, '$[1].Score') AS INTEGER), 0) AS o
                    FROM GameHistory
                    WHERE Mode = @bot AND json_valid(PlayersJson) AND json_type(PlayersJson) = 'array'
                      AND json_array_length(PlayersJson) >= 2
                      AND NOT EXISTS (
                          SELECT 1 FROM json_each(GameHistory.PlayersJson) jc
                          WHERE json_type(jc.value) <> 'object')
                )
                """;
            AddParameter(command, "@bot", botMode);
            await using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                botWins = Convert.ToInt32(reader.GetValue(0));
                botLosses = Convert.ToInt32(reader.GetValue(1));
                botDraws = Convert.ToInt32(reader.GetValue(2));
                botHumanCount = Convert.ToInt32(reader.GetValue(3));
                botHumanSum = Convert.ToInt64(reader.GetValue(4));
                botHumanMax = Convert.ToInt32(reader.GetValue(5));
            }
        }

        int streak = 0;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                WITH bot AS (
                    SELECT CompletedAt,
                           COALESCE(CAST(json_extract(PlayersJson, '$[0].Score') AS INTEGER), 0) AS h,
                           COALESCE(CAST(json_extract(PlayersJson, '$[1].Score') AS INTEGER), 0) AS o
                    FROM GameHistory
                    WHERE Mode = @bot AND json_valid(PlayersJson) AND json_type(PlayersJson) = 'array'
                      AND json_array_length(PlayersJson) >= 2
                      AND NOT EXISTS (
                          SELECT 1 FROM json_each(GameHistory.PlayersJson) jc
                          WHERE json_type(jc.value) <> 'object')
                ),
                ranked AS (
                    SELECT h, o, ROW_NUMBER() OVER (ORDER BY CompletedAt DESC) AS rn FROM bot
                )
                SELECT COALESCE(
                    (SELECT MIN(rn) - 1 FROM ranked WHERE h <= o),
                    (SELECT COUNT(*) FROM ranked))
                """;
            AddParameter(command, "@bot", botMode);
            object? value = await command.ExecuteScalarAsync();
            streak = value is null or DBNull ? 0 : Convert.ToInt32(value);
        }

        int humanCount = botHumanCount;
        long humanSum = botHumanSum;
        int best = botHumanMax;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT COUNT(*),
                       COALESCE(SUM(COALESCE(CAST(json_extract(j.value, '$.Score') AS INTEGER), 0)), 0),
                       COALESCE(MAX(COALESCE(CAST(json_extract(j.value, '$.Score') AS INTEGER), 0)), 0)
                FROM GameHistory h, json_each(h.PlayersJson) j
                WHERE h.Mode != @bot AND json_valid(h.PlayersJson) AND json_type(h.PlayersJson) = 'array'
                  AND NOT EXISTS (
                      SELECT 1 FROM json_each(h.PlayersJson) jc
                      WHERE json_type(jc.value) <> 'object')
                """;
            AddParameter(command, "@bot", botMode);
            await using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                humanCount += Convert.ToInt32(reader.GetValue(0));
                humanSum += Convert.ToInt64(reader.GetValue(1));
                best = Math.Max(best, Convert.ToInt32(reader.GetValue(2)));
            }
        }

        int average = humanCount == 0 ? 0 : (int)Math.Round(humanSum / (double)humanCount);
        var recent = (await GetRecentAsync(recentCount))
            .Select(entry => new GameHistoryEntryDto(
                entry.GameId,
                entry.Mode,
                entry.ColumnCount,
                entry.DiceCount,
                entry.CompletedAt,
                entry.Players))
            .ToList();

        return new GameStatsDto(
            total, solo, local, bot, lan,
            botWins, botLosses, botDraws,
            best, average, streak, recent);
    }

    public async Task<IReadOnlyList<PlayerStatsDto>> GetPlayerStatsAggregateAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();
        int botMode = (int)GameMode.VersusComputer;

        var result = new List<PlayerStatsDto>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                WITH games AS (
                    SELECT GameId, Mode, CompletedAt, PlayersJson,
                           CAST(json_array_length(PlayersJson) AS INTEGER) AS PlayerCount
                    FROM GameHistory
                    WHERE json_valid(PlayersJson) AND json_type(PlayersJson) = 'array'
                      AND json_array_length(PlayersJson) > 0
                      AND NOT EXISTS (
                          SELECT 1 FROM json_each(GameHistory.PlayersJson) jc
                          WHERE json_type(jc.value) <> 'object')
                ),
                expanded AS (
                    SELECT g.GameId, g.Mode, g.CompletedAt, g.PlayersJson, g.PlayerCount,
                           CAST(j.key AS INTEGER) AS Idx,
                           TRIM(CAST(json_extract(j.value, '$.Name') AS TEXT)) AS Name,
                           COALESCE(CAST(json_extract(j.value, '$.Score') AS INTEGER), 0) AS Score,
                           CASE WHEN g.PlayerCount >= 2
                                THEN COALESCE(CAST(json_extract(g.PlayersJson, '$[1].Score') AS INTEGER), 0)
                                ELSE NULL END AS OpponentScore
                    FROM games g, json_each(g.PlayersJson) j
                ),
                per_game AS (
                    SELECT e.*,
                           COALESCE((SELECT MAX(COALESCE(CAST(json_extract(j2.value, '$.Score') AS INTEGER), 0))
                            FROM json_each(e.PlayersJson) j2), 0) AS GameBest,
                           (SELECT COUNT(*)
                            FROM json_each(e.PlayersJson) j3
                            WHERE COALESCE(CAST(json_extract(j3.value, '$.Score') AS INTEGER), 0) =
                                  COALESCE((SELECT MAX(COALESCE(CAST(json_extract(j4.value, '$.Score') AS INTEGER), 0))
                                   FROM json_each(e.PlayersJson) j4), 0)) AS BestCount
                    FROM expanded e
                ),
                filtered AS (
                    SELECT * FROM per_game
                    WHERE Name IS NOT NULL AND LENGTH(Name) > 0
                      AND NOT (Mode = @bot AND PlayerCount >= 2 AND Idx <> 0)
                ),
                canonical AS (
                    SELECT LOWER(Name) AS Key, Name,
                           ROW_NUMBER() OVER (PARTITION BY LOWER(Name) ORDER BY CompletedAt DESC) AS rn
                    FROM filtered
                ),
                agg AS (
                    SELECT LOWER(Name) AS Key,
                           COUNT(*) AS Games,
                           SUM(CASE WHEN Score = GameBest AND BestCount = 1 THEN 1 ELSE 0 END) AS Wins,
                           SUM(CASE WHEN Score = GameBest AND BestCount > 1 THEN 1 ELSE 0 END) AS Draws,
                           SUM(Score) AS TotalScore,
                           MAX(Score) AS BestScore,
                           MAX(CompletedAt) AS LastPlayed,
                           SUM(CASE WHEN Mode = @bot AND PlayerCount >= 2 THEN 1 ELSE 0 END) AS BotGames,
                           SUM(CASE WHEN Mode = @bot AND PlayerCount >= 2 AND Score > OpponentScore
                                    THEN 1 ELSE 0 END) AS BotWins
                    FROM filtered
                    GROUP BY LOWER(Name)
                )
                SELECT c.Name, a.Games, a.Wins, a.Draws, a.TotalScore, a.BestScore, a.LastPlayed,
                       a.BotGames, a.BotWins
                FROM agg a JOIN canonical c ON c.Key = a.Key AND c.rn = 1
                """;
            AddParameter(command, "@bot", botMode);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                int games = Convert.ToInt32(reader.GetValue(1));
                int totalScore = Convert.ToInt32(reader.GetValue(4));
                result.Add(new PlayerStatsDto(
                    reader.GetString(0),
                    games,
                    Convert.ToInt32(reader.GetValue(2)),
                    Convert.ToInt32(reader.GetValue(3)),
                    games == 0 ? 0 : (int)Math.Round(totalScore / (double)games),
                    Convert.ToInt32(reader.GetValue(5)),
                    reader.GetDateTime(6),
                    Convert.ToInt32(reader.GetValue(7)),
                    Convert.ToInt32(reader.GetValue(8))));
            }
        }

        return result
            .OrderByDescending(stats => stats.Wins)
            .ThenByDescending(stats => stats.Games)
            .ThenByDescending(stats => stats.AverageScore)
            .ThenBy(stats => stats.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
