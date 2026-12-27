using FluentAssertions;
using Xunit;
using Yamb.Application.DTOs;
using Yamb.Application.Models;
using Yamb.Domain.Enums;
using Yamb.Application.Interfaces;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Tests;

public class LeaderboardViewModelTests
{
    [Fact]
    public async Task LoadAsync_LoadsEntriesForSelectedColumnCount()
    {
        var service = new FakeLeaderboardService();
        service.Add(7, "Seven", 100);
        service.Add(10, "Ten", 900);
        var viewModel = new LeaderboardViewModel(service, initialColumnCount: 7);

        await viewModel.LoadAsync();

        viewModel.ColumnCount.Should().Be(7);
        viewModel.Entries.Should().ContainSingle(e => e.Participants == "Seven");
    }

    [Fact]
    public async Task SelectVariantAsync_SwitchesEntriesAndClearAffectsOnlySelectedVariant()
    {
        var service = new FakeLeaderboardService();
        service.Add(7, "Seven", 100);
        service.Add(10, "Ten", 900);
        var viewModel = new LeaderboardViewModel(service, initialColumnCount: 7);
        await viewModel.LoadAsync();

        await viewModel.SelectVariantAsync(10);

        viewModel.ColumnCount.Should().Be(10);
        viewModel.Entries.Should().ContainSingle(e => e.Participants == "Ten");

        await viewModel.ClearAsync();

        service.Cleared.Should().Equal(10);
        viewModel.Entries.Should().BeEmpty();
        (await service.GetTopScoresAsync(7)).Should().ContainSingle(e => e.Participants == "Seven");
    }

    [Theory]
    [InlineData(3, 7)]
    [InlineData(11, 7)]
    [InlineData(4, 4)]
    [InlineData(10, 10)]
    public async Task Constructor_ClampsInitialColumnCount(int initial, int expected)
    {
        var viewModel = new LeaderboardViewModel(new FakeLeaderboardService(), initial);
        await viewModel.LoadAsync();
        viewModel.ColumnCount.Should().Be(expected);
    }

    [Fact]
    public async Task SelectVariantAsync_IgnoresOutOfRangeVariants()
    {
        var viewModel = new LeaderboardViewModel(new FakeLeaderboardService(), 7);
        await viewModel.SelectVariantAsync(99);
        viewModel.ColumnCount.Should().Be(7);
    }

    [Fact]
    public async Task FiltersAndStats_AreAppliedAndExposePlayerRecords()
    {
        var service = new RecordingLeaderboardService();
        var stats = new FakeStatsService();
        var viewModel = new LeaderboardViewModel(service, 7, stats);
        await viewModel.LoadAsync();
        service.Requested.Should().ContainSingle().Which.Should().Be(new LeaderboardFilter(7, null, null));

        await viewModel.SetDiceCountAsync(5);
        service.Requested.Last().Should().Be(new LeaderboardFilter(7, 5, null));

        await viewModel.SetModeAsync(GameMode.VersusComputer);
        service.Requested.Last().Should().Be(new LeaderboardFilter(7, 5, GameMode.VersusComputer));
        viewModel.Stats.Should().NotBeNull();
        viewModel.Stats!.TotalGames.Should().Be(3);
        viewModel.PlayerRecords.Should().ContainSingle(p => p.Name == "Ana");

        await viewModel.ResetFiltersAsync();
        viewModel.DiceCount.Should().BeNull();
        viewModel.Mode.Should().BeNull();
        service.Requested.Last().Should().Be(new LeaderboardFilter(7, null, null));

        await viewModel.ClearHistoryAsync();
        stats.HistoryCleared.Should().BeTrue();
    }

    private sealed class RecordingLeaderboardService : ILeaderboardService
    {
        public List<LeaderboardFilter> Requested { get; } = new();

        public Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(int columnCount, int? count = null)
        {
            Requested.Add(new LeaderboardFilter(ColumnCount: columnCount));
            return Task.FromResult<IReadOnlyList<LeaderboardEntryDto>>(Array.Empty<LeaderboardEntryDto>());
        }

        public Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(LeaderboardFilter filter, int? count = null)
        {
            Requested.Add(filter);
            return Task.FromResult<IReadOnlyList<LeaderboardEntryDto>>(Array.Empty<LeaderboardEntryDto>());
        }

        public Task<bool> IsHighScoreAsync(int columnCount, int score) => Task.FromResult(false);
        public Task<bool> SubmitScoreAsync(int columnCount, string participants, int score) => Task.FromResult(true);
        public Task<bool> SubmitScoreAsync(int columnCount, Guid gameId, string participants, int score) => Task.FromResult(true);
        public Task<bool> SubmitScoreAsync(Guid gameId, string participants, int score, int columnCount, int diceCount, GameMode mode) => Task.FromResult(true);
        public Task ClearScoresAsync(int columnCount) => Task.CompletedTask;
    }

    private sealed class FakeStatsService : IStatsService
    {
        public bool HistoryCleared { get; private set; }

        public Task<GameStatsDto> GetStatsAsync() =>
            Task.FromResult(new GameStatsDto(3, 1, 1, 1, 0, 1, 0, 0, 200, 120, 1, Array.Empty<GameHistoryEntryDto>()));

        public Task<IReadOnlyList<PlayerStatsDto>> GetPlayerStatsAsync() =>
            Task.FromResult<IReadOnlyList<PlayerStatsDto>>(new[]
            {
                new PlayerStatsDto("Ana", 2, 1, 0, 120, 200, DateTime.UtcNow, 1, 1)
            });

        public Task ClearHistoryAsync()
        {
            HistoryCleared = true;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeLeaderboardService : ILeaderboardService
    {
        private readonly Dictionary<int, List<LeaderboardEntryDto>> _entries = new();
        public List<int> Cleared { get; } = new();

        public void Add(int columnCount, string name, int score)
        {
            if (!_entries.TryGetValue(columnCount, out var list))
                _entries[columnCount] = list = new List<LeaderboardEntryDto>();
            list.Add(new LeaderboardEntryDto(list.Count + 1, columnCount, name, score, DateTime.UtcNow));
        }

        public Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(int columnCount, int? count = null) =>
            Task.FromResult<IReadOnlyList<LeaderboardEntryDto>>(
                _entries.TryGetValue(columnCount, out var list)
                    ? list.Take(count ?? int.MaxValue).ToList()
                    : Array.Empty<LeaderboardEntryDto>());

        public Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(LeaderboardFilter filter, int? count = null) =>
            Task.FromResult<IReadOnlyList<LeaderboardEntryDto>>(_entries.Values.SelectMany(list => list).Take(count ?? int.MaxValue).ToList());

        public Task<bool> IsHighScoreAsync(int columnCount, int score) => Task.FromResult(false);

        public Task<bool> SubmitScoreAsync(int columnCount, string participants, int score) => Task.FromResult(true);

        public Task<bool> SubmitScoreAsync(int columnCount, Guid gameId, string participants, int score) => Task.FromResult(true);

        public Task<bool> SubmitScoreAsync(Guid gameId, string participants, int score, int columnCount, int diceCount, GameMode mode) => Task.FromResult(true);

        public Task ClearScoresAsync(int columnCount)
        {
            Cleared.Add(columnCount);
            if (_entries.TryGetValue(columnCount, out var list)) list.Clear();
            return Task.CompletedTask;
        }
    }
}
