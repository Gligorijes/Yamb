using Microsoft.EntityFrameworkCore;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;

namespace Yamb.Infrastructure.Persistence;

public sealed class EfLeaderboardRepository : ILeaderboardRepository
{
    private readonly IDbContextFactory<YambDbContext> _dbFactory;

    public EfLeaderboardRepository(IDbContextFactory<YambDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task<IReadOnlyList<LeaderboardEntry>> GetTopAsync(int columnCount, int count)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.LeaderboardEntries
            .AsNoTracking()
            .Where(e => e.ColumnCount == columnCount)
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.AchievedAt)
            .Take(count)
            .Select(e => new LeaderboardEntry(
                e.Id,
                e.ColumnCount,
                e.Participants,
                e.Score,
                e.AchievedAt))
            .ToListAsync();
    }

    public async Task<bool> QualifiesAsync(int columnCount, int score, int topN)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = db.LeaderboardEntries.Where(e => e.ColumnCount == columnCount);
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

    public async Task AddAsync(LeaderboardEntry entry)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        db.LeaderboardEntries.Add(new LeaderboardEntryEntity
        {
            Id = entry.Id,
            ColumnCount = entry.ColumnCount,
            Participants = entry.Participants,
            Score = entry.Score,
            AchievedAt = entry.AchievedAt
        });
        await db.SaveChangesAsync();
    }

    public async Task TrimToAsync(int columnCount, int max)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var toRemove = await db.LeaderboardEntries
            .Where(e => e.ColumnCount == columnCount)
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.AchievedAt)
            .Skip(max)
            .ToListAsync();

        if (toRemove.Count == 0) return;

        db.LeaderboardEntries.RemoveRange(toRemove);
        await db.SaveChangesAsync();
    }

    public async Task ClearAsync(int columnCount)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await db.LeaderboardEntries
            .Where(e => e.ColumnCount == columnCount)
            .ExecuteDeleteAsync();
    }
}
