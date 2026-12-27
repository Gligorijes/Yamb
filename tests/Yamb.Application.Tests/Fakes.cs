using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;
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

    public Task<IReadOnlyList<YambGame>> ListAllAsync() =>
        Task.FromResult<IReadOnlyList<YambGame>>(_games.Values.ToList());
}

internal sealed class BlockingGameRepository : IGameRepository
{
    private readonly FakeGameRepository _inner = new();
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Guid? _blockedId;

    public void BlockNextGet(Guid id) => _blockedId = id;

    public Task WaitUntilBlockedAsync() => _entered.Task.WaitAsync(TimeSpan.FromSeconds(2));

    public void Release() => _release.TrySetResult();

    public async Task<YambGame?> GetByIdAsync(Guid id)
    {
        if (id == _blockedId)
        {
            _entered.TrySetResult();
            await _release.Task;
        }

        return await _inner.GetByIdAsync(id);
    }

    public Task SaveAsync(YambGame game) => _inner.SaveAsync(game);

    public Task DeleteAsync(Guid id) => _inner.DeleteAsync(id);

    public Task<IReadOnlyList<GameSummaryDto>> ListSummariesAsync() => _inner.ListSummariesAsync();

    public Task<IReadOnlyList<YambGame>> ListAllAsync() => _inner.ListAllAsync();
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
    private readonly HashSet<string> _submittedKeys = new();

    public IReadOnlyList<LeaderboardEntry> Entries => _entries.OrderByDescending(e => e.Score).ToList();
    public int SubmitCalls { get; private set; }
    public bool ThrowOnSubmit { get; set; }

    public IReadOnlyList<LeaderboardEntry> EntriesFor(int columnCount) =>
        EntriesFor(new LeaderboardFilter(ColumnCount: columnCount));

    public IReadOnlyList<LeaderboardEntry> EntriesFor(LeaderboardFilter filter) =>
        _entries
            .Where(e => (filter.ColumnCount is null || e.ColumnCount == filter.ColumnCount) &&
                        (filter.DiceCount is null || e.DiceCount == filter.DiceCount) &&
                        (filter.Mode is null || e.Mode == filter.Mode))
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.AchievedAt)
            .ToList();

    public Task<IReadOnlyList<LeaderboardEntry>> GetTopAsync(int columnCount, int count) =>
        Task.FromResult<IReadOnlyList<LeaderboardEntry>>(EntriesFor(columnCount).Take(count).ToList());

    public Task<IReadOnlyList<LeaderboardEntry>> GetTopAsync(LeaderboardFilter filter, int count) =>
        Task.FromResult<IReadOnlyList<LeaderboardEntry>>(EntriesFor(filter).Take(count).ToList());

    public Task AddAsync(LeaderboardEntry entry)
    {
        _entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task<bool> QualifiesAsync(int columnCount, int score, int topN) =>
        QualifiesAsync(new LeaderboardFilter(ColumnCount: columnCount), score, topN);

    public Task<bool> QualifiesAsync(LeaderboardFilter filter, int score, int topN)
    {
        var entries = EntriesFor(filter);
        if (entries.Count < topN) return Task.FromResult(true);
        int cutoff = entries[topN - 1].Score;
        return Task.FromResult(score > cutoff);
    }

    public Task TrimToAsync(int columnCount, int max)
    {
        var toRemove = EntriesFor(columnCount).Skip(max).ToList();
        foreach (var entry in toRemove) _entries.Remove(entry);
        return Task.CompletedTask;
    }

    public Task ClearAsync(int columnCount)
    {
        _entries.RemoveAll(e => e.ColumnCount == columnCount);
        _submittedKeys.RemoveWhere(key => key.Contains($"|{columnCount}|", StringComparison.Ordinal));
        return Task.CompletedTask;
    }

    public Task<bool> SubmitScoreAsync(
        Guid? gameId,
        int columnCount,
        string participants,
        int score,
        int maxEntries) =>
        SubmitScoreAsync(gameId, columnCount, participants, score, maxEntries, 6, GameMode.SinglePlayer);

    public async Task<bool> SubmitScoreAsync(
        Guid? gameId,
        int columnCount,
        string participants,
        int score,
        int maxEntries,
        int diceCount,
        GameMode mode)
    {
        SubmitCalls++;
        if (ThrowOnSubmit) throw new InvalidOperationException("leaderboard boom");
        string trimmed = participants.Trim();
        string key = gameId.HasValue && gameId.Value != Guid.Empty
            ? gameId.Value + "|" + trimmed
            : Guid.NewGuid().ToString("N");
        if (gameId.HasValue && gameId.Value != Guid.Empty && !_submittedKeys.Add(key))
            return false;
        var filter = new LeaderboardFilter(columnCount, diceCount, mode);
        if (!await QualifiesAsync(filter, score, maxEntries)) return false;
        _entries.Add(new LeaderboardEntry(Guid.NewGuid(), columnCount, trimmed, score, DateTime.UtcNow, diceCount, mode));
        var toRemove = EntriesFor(filter).Skip(maxEntries).ToList();
        foreach (var entry in toRemove) _entries.Remove(entry);
        return true;
    }
}
internal sealed class ThrowingAnalytics : IAnalyticsService
{
    public bool ThrowOnTrackColumnUsage { get; set; } = true;
    public bool ThrowOnTrackGameStarted { get; set; }
    public int ColumnUsageCalls { get; private set; }

    public Task TrackGameStartedAsync(GameMode mode)
    {
        if (ThrowOnTrackGameStarted) throw new InvalidOperationException("analytics boom");
        return Task.CompletedTask;
    }

    public Task TrackGameCompletedAsync(GameMode mode, IReadOnlyList<PlayerScoreDto> finalScores) => Task.CompletedTask;
    public Task TrackHighScoreAchievedAsync(int score, string playerName) => Task.CompletedTask;
    public Task TrackColumnUsageAsync(Column column, Row row, int score)
    {
        ColumnUsageCalls++;
        if (ThrowOnTrackColumnUsage) throw new InvalidOperationException("analytics boom");
        return Task.CompletedTask;
    }
}

internal sealed class FakeAchievementStore : IAchievementStore
{
    private readonly Dictionary<string, DateTime> _unlocked = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, DateTime> Unlocked => _unlocked;

    public Task<IReadOnlyDictionary<string, DateTime>> GetAllAsync() =>
        Task.FromResult<IReadOnlyDictionary<string, DateTime>>(
            new Dictionary<string, DateTime>(_unlocked, StringComparer.Ordinal));

    public Task<bool> UnlockAsync(string achievementId, DateTime unlockedAtUtc)
    {
        if (_unlocked.ContainsKey(achievementId)) return Task.FromResult(false);
        _unlocked[achievementId] = unlockedAtUtc;
        return Task.FromResult(true);
    }
}

internal sealed class FakeGameHistoryRepository : IGameHistoryRepository
{
    private readonly List<GameHistoryEntry> _entries = new();

    public IReadOnlyList<GameHistoryEntry> Entries => _entries;
    public bool ThrowOnRecord { get; set; }
    public int RecordCalls { get; private set; }

    public Task RecordAsync(GameHistoryEntry entry)
    {
        RecordCalls++;
        if (ThrowOnRecord) throw new InvalidOperationException("history boom");
        if (_entries.All(existing => existing.GameId != entry.GameId))
            _entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<GameHistoryEntry>> GetRecentAsync(int count) =>
        Task.FromResult<IReadOnlyList<GameHistoryEntry>>(
            _entries.OrderByDescending(entry => entry.CompletedAt).Take(count).ToList());

    public Task ClearAsync()
    {
        _entries.Clear();
        return Task.CompletedTask;
    }
}
