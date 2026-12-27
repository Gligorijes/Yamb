using Microsoft.Extensions.Options;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Application.Options;
using Yamb.Domain.Enums;

namespace Yamb.Application.Services;

public sealed class LeaderboardService : ILeaderboardService
{
    private readonly ILeaderboardRepository _repository;
    private readonly LeaderboardOptions _options;
    private readonly SemaphoreSlim _submitGate = new(1, 1);

    public LeaderboardService(ILeaderboardRepository repository, IOptions<LeaderboardOptions> options)
    {
        _repository = repository;
        _options = options.Value;
    }

    public async Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(int columnCount, int? count = null)
    {
        EnsureColumnCount(columnCount);
        return await GetTopScoresAsync(new LeaderboardFilter(ColumnCount: columnCount), count);
    }

    public async Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(LeaderboardFilter filter, int? count = null)
    {
        if (filter.ColumnCount is int columns) EnsureColumnCount(columns);
        int requested = Math.Clamp(count ?? _options.MaxEntries, 1, _options.MaxEntries);
        var entries = await _repository.GetTopAsync(filter, requested);
        return entries
            .Select((entry, index) => new LeaderboardEntryDto(
                index + 1,
                entry.ColumnCount,
                entry.Participants,
                entry.Score,
                entry.AchievedAt,
                entry.DiceCount,
                entry.Mode))
            .ToList();
    }

    public Task<bool> IsHighScoreAsync(int columnCount, int score)
    {
        EnsureColumnCount(columnCount);
        return _repository.QualifiesAsync(columnCount, score, _options.MaxEntries);
    }

    public Task<bool> SubmitScoreAsync(int columnCount, string participants, int score) =>
        SubmitScoreAsync(columnCount, Guid.Empty, participants, score);

    public Task<bool> SubmitScoreAsync(int columnCount, Guid gameId, string participants, int score) =>
        SubmitScoreInternalAsync(
            gameId == Guid.Empty ? null : gameId,
            participants,
            score,
            columnCount,
            diceCount: 6,
            mode: GameMode.SinglePlayer);

    public Task<bool> SubmitScoreAsync(Guid gameId, string participants, int score, int columnCount, int diceCount, GameMode mode) =>
        SubmitScoreInternalAsync(gameId == Guid.Empty ? null : gameId, participants, score, columnCount, diceCount, mode);

    private async Task<bool> SubmitScoreInternalAsync(
        Guid? gameId,
        string participants,
        int score,
        int columnCount,
        int diceCount,
        GameMode mode)
    {
        EnsureColumnCount(columnCount);
        if (string.IsNullOrWhiteSpace(participants))
            throw new ArgumentException("Participants cannot be empty.", nameof(participants));

        await _submitGate.WaitAsync();
        try
        {
            return await _repository.SubmitScoreAsync(
                gameId,
                columnCount,
                participants,
                score,
                _options.MaxEntries,
                Math.Clamp(diceCount, 5, 6),
                mode);
        }
        finally
        {
            _submitGate.Release();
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
