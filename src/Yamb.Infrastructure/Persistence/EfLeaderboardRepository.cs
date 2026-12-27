using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;

namespace Yamb.Infrastructure.Persistence;

public sealed class EfLeaderboardRepository : ILeaderboardRepository
{
    private readonly IDbContextFactory<YambDbContext> _dbFactory;
    private readonly ILogger<EfLeaderboardRepository> _logger;

    public EfLeaderboardRepository(
        IDbContextFactory<YambDbContext> dbFactory,
        ILogger<EfLeaderboardRepository>? logger = null)
    {
        _dbFactory = dbFactory;
        _logger = logger ?? NullLogger<EfLeaderboardRepository>.Instance;
    }

    public Task<IReadOnlyList<LeaderboardEntry>> GetTopAsync(int columnCount, int count) =>
        GetTopAsync(new LeaderboardFilter(ColumnCount: columnCount), count);

    public async Task<IReadOnlyList<LeaderboardEntry>> GetTopAsync(LeaderboardFilter filter, int count)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = BuildFiltered(db.LeaderboardEntries.AsNoTracking(), filter);
        return await query
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.AchievedAt)
            .Take(count)
            .Select(e => new LeaderboardEntry(
                e.Id,
                e.ColumnCount,
                e.Participants,
                e.Score,
                e.AchievedAt,
                e.DiceCount,
                e.Mode))
            .ToListAsync();
    }

    public async Task<bool> QualifiesAsync(int columnCount, int score, int topN)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await QualifiesInternalAsync(db, new LeaderboardFilter(ColumnCount: columnCount), score, topN);
    }

    public async Task<bool> QualifiesAsync(LeaderboardFilter filter, int score, int topN)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await QualifiesInternalAsync(db, filter, score, topN);
    }

    public async Task AddAsync(LeaderboardEntry entry)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        db.LeaderboardEntries.Add(ToEntity(entry));
        await db.SaveChangesAsync();
    }

    public async Task TrimToAsync(int columnCount, int max)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await TrimInternalAsync(db, new LeaderboardFilter(ColumnCount: columnCount), max);
        await db.SaveChangesAsync();
    }

    public async Task ClearAsync(int columnCount)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await db.LeaderboardEntries
            .Where(e => e.ColumnCount == columnCount)
            .ExecuteDeleteAsync();
    }

    public Task<bool> SubmitScoreAsync(
        Guid? gameId,
        int columnCount,
        string participants,
        int score,
        int maxEntries) =>
        SubmitScoreInternalAsync(
            gameId, columnCount, participants, score, maxEntries, diceCount: 6, mode: GameMode.SinglePlayer);

    public Task<bool> SubmitScoreAsync(
        Guid? gameId,
        int columnCount,
        string participants,
        int score,
        int maxEntries,
        int diceCount,
        GameMode mode) =>
        SubmitScoreInternalAsync(
            gameId,
            Math.Clamp(columnCount, 4, 10),
            participants,
            score,
            maxEntries,
            Math.Clamp(diceCount, 5, 6),
            mode);

    private async Task<bool> SubmitScoreInternalAsync(
        Guid? gameId,
        int columnCount,
        string participants,
        int score,
        int maxEntries,
        int diceCount,
        GameMode mode)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

        var trimmed = participants.Trim();
        if (trimmed.Length > 50) trimmed = trimmed[..50];
        var filter = new LeaderboardFilter(columnCount, diceCount, mode);

        if (gameId.HasValue && gameId.Value != Guid.Empty)
        {
            bool alreadySubmitted = await db.LeaderboardEntries
                .AsNoTracking()
                .AnyAsync(e => e.GameId == gameId.Value && e.Participants == trimmed);
            if (alreadySubmitted)
            {
                await tx.CommitAsync();
                return false;
            }
        }

        if (!await QualifiesInternalAsync(db, filter, score, maxEntries))
        {
            await tx.CommitAsync();
            return false;
        }

        db.LeaderboardEntries.Add(new LeaderboardEntryEntity
        {
            Id = Guid.NewGuid(),
            GameId = gameId is { } g && g != Guid.Empty ? g : null,
            ColumnCount = columnCount,
            DiceCount = diceCount,
            Mode = mode,
            Participants = trimmed,
            Score = score,
            AchievedAt = DateTime.UtcNow
        });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteErrorCode: 19 })
        {
            _logger.LogWarning(ex, "Ignored duplicate leaderboard submission for game {GameId}.", gameId);
            db.ChangeTracker.Clear();
            await tx.RollbackAsync();
            return false;
        }

        await TrimInternalAsync(db, filter, maxEntries);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return true;
    }

    private static IQueryable<LeaderboardEntryEntity> BuildFiltered(
        IQueryable<LeaderboardEntryEntity> query,
        LeaderboardFilter filter)
    {
        if (filter.ColumnCount is int columns) query = query.Where(e => e.ColumnCount == columns);
        if (filter.DiceCount is int dice) query = query.Where(e => e.DiceCount == dice);
        if (filter.Mode is GameMode mode) query = query.Where(e => e.Mode == mode);
        return query;
    }

    private static async Task<bool> QualifiesInternalAsync(
        YambDbContext db,
        LeaderboardFilter filter,
        int score,
        int topN)
    {
        var query = BuildFiltered(db.LeaderboardEntries, filter);
        int count = await query.CountAsync();
        if (count < topN) return true;

        int cutoff = await query
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.AchievedAt)
            .Skip(topN - 1)
            .Select(e => e.Score)
            .FirstOrDefaultAsync();

        return score > cutoff;
    }

    private static async Task TrimInternalAsync(
        YambDbContext db,
        LeaderboardFilter filter,
        int max)
    {
        var query = BuildFiltered(db.LeaderboardEntries, filter);
        var toRemove = await query
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.AchievedAt)
            .Skip(max)
            .ToListAsync();

        if (toRemove.Count == 0) return;
        db.LeaderboardEntries.RemoveRange(toRemove);
    }

    private static LeaderboardEntryEntity ToEntity(LeaderboardEntry entry) => new()
    {
        Id = entry.Id,
        ColumnCount = entry.ColumnCount,
        DiceCount = entry.DiceCount,
        Mode = entry.Mode,
        Participants = entry.Participants,
        Score = entry.Score,
        AchievedAt = entry.AchievedAt
    };
}
