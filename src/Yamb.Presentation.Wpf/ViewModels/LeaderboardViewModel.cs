using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;

namespace Yamb.Presentation.Wpf.ViewModels;

public sealed class LeaderboardViewModel : ObservableObject
{
    private readonly ILeaderboardService _leaderboardService;
    private int _columnCount;
    private IReadOnlyList<LeaderboardEntryDto> _entries = Array.Empty<LeaderboardEntryDto>();
    private bool _busy;

    public LeaderboardViewModel(ILeaderboardService leaderboardService, int initialColumnCount = 7)
    {
        _leaderboardService = leaderboardService;
        _columnCount = initialColumnCount is >= 4 and <= 10 ? initialColumnCount : 7;
    }

    public static IReadOnlyList<int> VariantColumnCounts { get; } = new[] { 4, 5, 6, 7, 8, 9, 10 };

    public int ColumnCount => _columnCount;

    public IReadOnlyList<LeaderboardEntryDto> Entries
    {
        get => _entries;
        private set => SetProperty(ref _entries, value);
    }

    public bool IsBusy => _busy;

    public async Task LoadAsync()
    {
        if (_busy) return;
        _busy = true;
        OnPropertyChanged(nameof(IsBusy));
        try
        {
            while (true)
            {
                int requested = _columnCount;
                var loaded = await _leaderboardService.GetTopScoresAsync(requested);
                if (requested != _columnCount) continue;

                Entries = loaded;
                break;
            }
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
        await LoadAsync();
    }

    public async Task ClearAsync()
    {
        await _leaderboardService.ClearScoresAsync(_columnCount);
        await LoadAsync();
    }
}
