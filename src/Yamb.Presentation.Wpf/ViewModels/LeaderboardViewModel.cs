using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;

namespace Yamb.Presentation.Wpf.ViewModels;

public sealed class LeaderboardViewModel : ObservableObject
{
    private readonly ILeaderboardService _leaderboardService;
    private readonly IStatsService? _statsService;
    private int _columnCount;
    private int? _diceCount;
    private GameMode? _mode;
    private IReadOnlyList<LeaderboardEntryDto> _entries = Array.Empty<LeaderboardEntryDto>();
    private GameStatsDto? _stats;
    private IReadOnlyList<PlayerStatsDto> _playerRecords = Array.Empty<PlayerStatsDto>();
    private bool _busy;
    private bool _reloadRequested;

    public LeaderboardViewModel(
        ILeaderboardService leaderboardService,
        int initialColumnCount = 7,
        IStatsService? statsService = null)
    {
        _leaderboardService = leaderboardService;
        _columnCount = initialColumnCount is >= 4 and <= 10 ? initialColumnCount : 7;
        _statsService = statsService;
    }

    public static IReadOnlyList<int> VariantColumnCounts { get; } = new[] { 4, 5, 6, 7, 8, 9, 10 };
    public static IReadOnlyList<int?> DiceCountOptions { get; } = new int?[] { null, 5, 6 };
    public static IReadOnlyList<GameMode?> ModeOptions { get; } = new GameMode?[]
    {
        null,
        GameMode.SinglePlayer,
        GameMode.TwoPlayer,
        GameMode.VersusComputer,
        GameMode.Lan
    };

    public int ColumnCount => _columnCount;

    public int? DiceCount
    {
        get => _diceCount;
        private set
        {
            if (!SetProperty(ref _diceCount, value)) return;
            OnPropertyChanged(nameof(Filter));
        }
    }

    public GameMode? Mode
    {
        get => _mode;
        private set
        {
            if (!SetProperty(ref _mode, value)) return;
            OnPropertyChanged(nameof(Filter));
        }
    }

    public LeaderboardFilter Filter => new(_columnCount, _diceCount, _mode);

    public IReadOnlyList<LeaderboardEntryDto> Entries
    {
        get => _entries;
        private set => SetProperty(ref _entries, value);
    }

    public GameStatsDto? Stats
    {
        get => _stats;
        private set => SetProperty(ref _stats, value);
    }

    public IReadOnlyList<PlayerStatsDto> PlayerRecords
    {
        get => _playerRecords;
        private set => SetProperty(ref _playerRecords, value);
    }

    public bool IsBusy => _busy;

    public async Task LoadAsync()
    {
        if (_busy)
        {
            _reloadRequested = true;
            return;
        }

        _busy = true;
        OnPropertyChanged(nameof(IsBusy));
        try
        {
            do
            {
                _reloadRequested = false;
                var filter = Filter;
                var loaded = filter.DiceCount is null && filter.Mode is null
                    ? await _leaderboardService.GetTopScoresAsync(filter.ColumnCount!.Value)
                    : await _leaderboardService.GetTopScoresAsync(filter);
                if (filter != Filter)
                {
                    _reloadRequested = true;
                    continue;
                }

                Entries = loaded;
                if (_statsService is not null)
                {
                    Stats = await _statsService.GetStatsAsync();
                    PlayerRecords = await _statsService.GetPlayerStatsAsync();
                }
            } while (_reloadRequested);
        }
        finally
        {
            _busy = false;
            OnPropertyChanged(nameof(IsBusy));
        }
    }

    public async Task SelectVariantAsync(int columnCount)
    {
        if (columnCount is < 4 or > 10 || columnCount == _columnCount) return;

        _columnCount = columnCount;
        OnPropertyChanged(nameof(ColumnCount));
        OnPropertyChanged(nameof(Filter));
        await LoadAsync();
    }

    public async Task SetDiceCountAsync(int? diceCount)
    {
        if (diceCount is not (null or 5 or 6) || diceCount == _diceCount) return;
        DiceCount = diceCount;
        await LoadAsync();
    }

    public async Task SetModeAsync(GameMode? mode)
    {
        if (mode is not null && !Enum.IsDefined(mode.Value)) return;
        if (mode == _mode) return;
        Mode = mode;
        await LoadAsync();
    }

    public async Task ResetFiltersAsync()
    {
        bool changed = false;
        if (_diceCount is not null)
        {
            _diceCount = null;
            OnPropertyChanged(nameof(DiceCount));
            changed = true;
        }
        if (_mode is not null)
        {
            _mode = null;
            OnPropertyChanged(nameof(Mode));
            changed = true;
        }
        if (changed)
        {
            OnPropertyChanged(nameof(Filter));
            await LoadAsync();
        }
    }

    public async Task ClearAsync()
    {
        await _leaderboardService.ClearScoresAsync(_columnCount);
        await LoadAsync();
    }

    public async Task ClearHistoryAsync()
    {
        if (_statsService is null) return;
        await _statsService.ClearHistoryAsync();
        await LoadAsync();
    }
}
