using Microsoft.Extensions.Options;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Application.Options;

namespace Yamb.Application.Services;

public sealed class LeaderboardService : ILeaderboardService
{
    private readonly ILeaderboardRepository _repository;
    private readonly LeaderboardOptions _options;
    private static readonly SemaphoreSlim SubmitGate = new(1, 1);

    public LeaderboardService(ILeaderboardRepository repository, IOptions<LeaderboardOptions> options)
    {
        _repository = repository;
        _options = options.Value;
    }

    public async Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(
        int columnCount,
        int? count = null)
    {
        EnsureColumnCount(columnCount);
        int requested = Math.Clamp(count ?? _options.MaxEntries, 1, _options.MaxEntries);
        var entries = await _repository.GetTopAsync(columnCount, requested);
        return entries
            .Select((entry, index) => new LeaderboardEntryDto(
                index + 1,
                entry.ColumnCount,
                entry.Participants,
                entry.Score,
                entry.AchievedAt))
            .ToList();
    }

    public Task<bool> IsHighScoreAsync(int columnCount, int score)
    {
        EnsureColumnCount(columnCount);
        return _repository.QualifiesAsync(columnCount, score, _options.MaxEntries);
    }

    public async Task<bool> SubmitScoreAsync(int columnCount, string participants, int score)
    {
        EnsureColumnCount(columnCount);
        if (string.IsNullOrWhiteSpace(participants))
            throw new ArgumentException("Participants cannot be empty.", nameof(participants));

        await SubmitGate.WaitAsync();
        try
        {
            if (!await _repository.QualifiesAsync(columnCount, score, _options.MaxEntries))
                return false;

            var trimmed = participants.Trim();
            if (trimmed.Length > 50) trimmed = trimmed[..50];

            await _repository.AddAsync(new LeaderboardEntry(
                Guid.NewGuid(),
                columnCount,
                trimmed,
                score,
                DateTime.UtcNow));
            await _repository.TrimToAsync(columnCount, _options.MaxEntries);
            return true;
        }
        finally
        {
            SubmitGate.Release();
        }
    }

    public Task ClearScoresAsync(int columnCount)
    {
        EnsureColumnCount(columnCount);
        return _repository.ClearAsync(columnCount);
    }

    private static void EnsureColumnCount(int columnCount)
    {
        if (columnCount is < 4 or > 10)
            throw new ArgumentOutOfRangeException(
                nameof(columnCount),
                "Column count must be between 4 and 10.");
    }
}
