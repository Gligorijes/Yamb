using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Exceptions;
using Yamb.Domain.Rules;
using Yamb.Domain.Snapshots;

namespace Yamb.Infrastructure.Persistence;

public sealed class EfGameRepository : IGameRepository
{
    private readonly IDbContextFactory<YambDbContext> _dbFactory;
    private readonly GameRuleset _rules;
    private readonly ILogger<EfGameRepository> _logger;

    public EfGameRepository(
        IDbContextFactory<YambDbContext> dbFactory,
        GameRuleset rules,
        ILogger<EfGameRepository>? logger = null)
    {
        _dbFactory = dbFactory;
        _rules = rules;
        _logger = logger ?? NullLogger<EfGameRepository>.Instance;
    }

    public async Task<YambGame?> GetByIdAsync(Guid id)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var entity = await db.SavedGames.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id);
        if (entity is null) return null;

        try
        {
            var snapshot = JsonSerializer.Deserialize<GameSnapshot>(entity.SnapshotJson);
            return snapshot is null ? null : YambGame.FromSnapshot(snapshot, _rules);
        }
        catch (Exception ex) when (ex is JsonException or DomainException or ArgumentException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Saved game {GameId} could not be restored.", id);
            throw new GameException("This saved game is damaged and cannot be loaded.", ex);
        }
    }

    public async Task SaveAsync(YambGame game)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var json = JsonSerializer.Serialize(game.ToSnapshot());

        var entity = await db.SavedGames.FirstOrDefaultAsync(g => g.Id == game.Id);
        if (entity is null)
        {
            db.SavedGames.Add(new SavedGameEntity
            {
                Id = game.Id,
                Mode = game.Mode,
                SnapshotJson = json,
                PlayerNames = string.Join(" vs ", game.Players.Select(p => p.Name)),
                SavedAt = DateTime.UtcNow
            });
        }
        else
        {
            entity.Mode = game.Mode;
            entity.SnapshotJson = json;
            entity.PlayerNames = string.Join(" vs ", game.Players.Select(p => p.Name));
            entity.SavedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();
    }

    public async Task DeleteAsync(Guid id)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var entity = await db.SavedGames.FirstOrDefaultAsync(g => g.Id == id);
        if (entity is null) return;

        db.SavedGames.Remove(entity);
        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<GameSummaryDto>> ListSummariesAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var rows = await db.SavedGames
            .AsNoTracking()
            .OrderByDescending(g => g.SavedAt)
            .Select(g => new { g.SnapshotJson, g.SavedAt })
            .ToListAsync();

        var summaries = new List<GameSummaryDto>(rows.Count);
        foreach (var row in rows)
        {
            try
            {
                var snapshot = JsonSerializer.Deserialize<GameSnapshot>(row.SnapshotJson);
                if (snapshot is null) continue;
                summaries.Add(GameSummaryDto.FromGame(
                    YambGame.FromSnapshot(snapshot, _rules), row.SavedAt));
            }
            catch (Exception ex) when (ex is JsonException or DomainException or ArgumentException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "Skipping unreadable saved game summary.");
            }
        }

        return summaries;
    }

    public async Task<IReadOnlyList<YambGame>> ListAllAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var rows = await db.SavedGames
            .AsNoTracking()
            .OrderByDescending(g => g.SavedAt)
            .Select(g => g.SnapshotJson)
            .ToListAsync();

        var games = new List<YambGame>(rows.Count);
        foreach (string json in rows)
        {
            try
            {
                var snapshot = JsonSerializer.Deserialize<GameSnapshot>(json);
                if (snapshot is null) continue;
                games.Add(YambGame.FromSnapshot(snapshot, _rules));
            }
            catch (Exception ex) when (ex is JsonException or DomainException or ArgumentException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "Skipping unreadable saved game while exporting.");
            }
        }

        return games;
    }
}
