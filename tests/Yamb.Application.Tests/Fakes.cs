using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Events;

namespace Yamb.Application.Tests;

internal sealed class FakeGameRepository : IGameRepository
{
    private readonly Dictionary<Guid, YambGame> _games = new();

    public Task<YambGame?> GetByIdAsync(Guid id) =>
        Task.FromResult(_games.TryGetValue(id, out var game) ? game : null);

    public Task SaveAsync(YambGame game)
    {
        _games[game.Id] = game;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Guid id)
    {
        _games.Remove(id);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<GameSummaryDto>> ListSummariesAsync() =>
        Task.FromResult<IReadOnlyList<GameSummaryDto>>(
            _games.Values
                .Select(g => GameSummaryDto.FromGame(g, DateTime.UtcNow))
                .ToList());
}

internal sealed class FakeDomainEventPublisher : IDomainEventPublisher
{
    public List<IReadOnlyList<IDomainEvent>> Batches { get; } = new();

    public Task PublishAsync(
        IReadOnlyList<IDomainEvent> events,
        CancellationToken cancellationToken = default)
    {
        Batches.Add(events.ToList());
        return Task.CompletedTask;
    }
}

internal sealed class FakeLeaderboardRepository : ILeaderboardRepository
{
    private readonly List<LeaderboardEntry> _entries = new();

    public IReadOnlyList<LeaderboardEntry> Entries => _entries.OrderByDescending(e => e.Score).ToList();

    public IReadOnlyList<LeaderboardEntry> EntriesFor(int columnCount) =>
        _entries
            .Where(e => e.ColumnCount == columnCount)
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.AchievedAt)
            .ToList();

    public Task<IReadOnlyList<LeaderboardEntry>> GetTopAsync(int columnCount, int count) =>
        Task.FromResult<IReadOnlyList<LeaderboardEntry>>(
            EntriesFor(columnCount).Take(count).ToList());

    public Task AddAsync(LeaderboardEntry entry)
    {
        _entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task<bool> QualifiesAsync(int columnCount, int score, int topN)
    {
        var entries = EntriesFor(columnCount);
        if (entries.Count < topN) return Task.FromResult(true);
        int cutoff = entries[topN - 1].Score;
        return Task.FromResult(score > cutoff);
    }

    public Task TrimToAsync(int columnCount, int max)
    {
        var toRemove = EntriesFor(columnCount).Skip(max).ToList();
        foreach (var entry in toRemove)
        {
            _entries.Remove(entry);
        }
        return Task.CompletedTask;
    }

    public Task ClearAsync(int columnCount)
    {
        _entries.RemoveAll(e => e.ColumnCount == columnCount);
        return Task.CompletedTask;
    }
}
