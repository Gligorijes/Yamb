using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Views;

public partial class LeaderboardView : UserControl
{
    private readonly LeaderboardViewModel _viewModel;
    private readonly Action _onBack;
    private readonly Dictionary<int, Button> _variantButtons = new();
    private bool _filtersReady;
    private bool _clearHistoryPending;
    private bool _loaded;

    public LeaderboardView(
        ILeaderboardService leaderboardService,
        IStatsService? statsService,
        Action onBack,
        int initialColumnCount = 7)
    {
        InitializeComponent();
        _viewModel = new LeaderboardViewModel(leaderboardService, initialColumnCount, statsService);
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _onBack = onBack;
        BuildVariantTabs();
        BuildFilters();
        Loaded += OnViewLoaded;
        Unloaded += OnViewUnloaded;
    }

    private async void OnViewLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded) return;
        _loaded = true;
        await RunSafeAsync(_viewModel.LoadAsync);
    }

    private void OnViewUnloaded(object sender, RoutedEventArgs e)
    {
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        Loaded -= OnViewLoaded;
        Unloaded -= OnViewUnloaded;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LeaderboardViewModel.ColumnCount))
            UpdateVariantTabs();
        else if (e.PropertyName == nameof(LeaderboardViewModel.Entries))
            Render(_viewModel.Entries, _viewModel.ColumnCount);
        else if (e.PropertyName == nameof(LeaderboardViewModel.Stats))
            RenderStats(_viewModel.Stats);
        else if (e.PropertyName == nameof(LeaderboardViewModel.PlayerRecords))
            RenderPlayers(_viewModel.PlayerRecords);
    }

    private void BuildVariantTabs()
    {
        VariantTabs.Children.Clear();
        _variantButtons.Clear();

        foreach (int count in LeaderboardViewModel.VariantColumnCounts)
        {
            var button = new Button
            {
                Content = count.ToString(),
                Style = (Style)FindResource("HelpTabStyle"),
                Height = 40,
                MinWidth = 42,
                Padding = new Thickness(14, 0, 14, 0),
                Margin = new Thickness(0, 0, 8, 8),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                ToolTip = Localization.Format("L.Leaderboard.VariantTooltip", count)
            };
            AutomationProperties.SetAutomationId(button, $"LeaderboardVariant{count}");
            button.Click += (_, _) => _ = SelectVariantAsync(count);

            _variantButtons[count] = button;
            VariantTabs.Children.Add(button);
        }

        UpdateVariantTabs();
    }

    private void BuildFilters()
    {
        DiceFilter.Items.Add(Localization.Text("L.Leaderboard.AllDice"));
        DiceFilter.Items.Add(Localization.Format("L.Leaderboard.DiceN", 5));
        DiceFilter.Items.Add(Localization.Format("L.Leaderboard.DiceN", 6));

        ModeFilter.Items.Add(Localization.Text("L.Leaderboard.AllModes"));
        ModeFilter.Items.Add(Localization.Text("L.Leaderboard.ModeSolo"));
        ModeFilter.Items.Add(Localization.Text("L.Leaderboard.ModeLocal"));
        ModeFilter.Items.Add(Localization.Text("L.Leaderboard.ModeBot"));
        ModeFilter.Items.Add(Localization.Text("L.Leaderboard.ModeLan"));

        _filtersReady = true;
        SyncFilterSelection();
    }

    private void SyncFilterSelection()
    {
        _filtersReady = false;
        DiceFilter.SelectedIndex = _viewModel.DiceCount switch
        {
            5 => 1,
            6 => 2,
            _ => 0
        };
        ModeFilter.SelectedIndex = _viewModel.Mode switch
        {
            GameMode.SinglePlayer => 1,
            GameMode.TwoPlayer => 2,
            GameMode.VersusComputer => 3,
            GameMode.Lan => 4,
            _ => 0
        };
        _filtersReady = true;
    }

    private async Task SelectVariantAsync(int columnCount)
    {
        if (_viewModel.ColumnCount == columnCount) return;
        await RunSafeAsync(() => _viewModel.SelectVariantAsync(columnCount));
    }

    private async void OnFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_filtersReady || !_loaded) return;
        await RunSafeAsync(async () =>
        {
            int? dice = DiceFilter.SelectedIndex switch
            {
                1 => 5,
                2 => 6,
                _ => null
            };
            GameMode? mode = ModeFilter.SelectedIndex switch
            {
                1 => GameMode.SinglePlayer,
                2 => GameMode.TwoPlayer,
                3 => GameMode.VersusComputer,
                4 => GameMode.Lan,
                _ => null
            };
            if (dice != _viewModel.DiceCount) await _viewModel.SetDiceCountAsync(dice);
            if (mode != _viewModel.Mode) await _viewModel.SetModeAsync(mode);
        });
    }

    private async void OnResetFiltersClick(object sender, RoutedEventArgs e)
    {
        _filtersReady = false;
        DiceFilter.SelectedIndex = 0;
        ModeFilter.SelectedIndex = 0;
        _filtersReady = true;
        await RunSafeAsync(_viewModel.ResetFiltersAsync);
    }

    private void UpdateVariantTabs()
    {
        foreach (var (count, button) in _variantButtons)
        {
            button.Tag = count == _viewModel.ColumnCount ? "active" : null;
        }
    }

    private async Task RunSafeAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Window.GetWindow(this),
                ErrorText.From(ex),
                Localization.Text("L.App.ErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void RenderStats(GameStatsDto? stats)
    {
        if (stats is null)
        {
            StatTotal.Text = "—";
            StatBot.Text = "—";
            StatAverage.Text = "—";
            StatBest.Text = "—";
            return;
        }

        StatTotal.Text = stats.TotalGames == 0 ? "—" : stats.TotalGames.ToString();
        StatBot.Text = stats.BotGames == 0 ? "—" : $"{stats.BotWins}–{stats.BotLosses}–{stats.BotDraws}";
        StatAverage.Text = stats.TotalGames == 0 ? "—" : stats.AverageScore.ToString();
        StatBest.Text = stats.BestScore == 0 ? "—" : stats.BestScore.ToString();
    }

    private void RenderPlayers(IReadOnlyList<PlayerStatsDto> players)
    {
        PlayersPanel.Children.Clear();
        var mutedBrush = (Brush)FindResource("MutedTextBrush");
        var textBrush = (Brush)FindResource("TextBrush");
        var borderBrush = (Brush)FindResource("BorderBrush");
        var surfaceBrush = (Brush)FindResource("SurfaceAltBrush");

        if (players.Count == 0)
        {
            PlayersPanel.Children.Add(new TextBlock
            {
                Text = Localization.Text("L.Achievements.NoPlayers"),
                FontSize = 11.5,
                Foreground = mutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 4)
            });
            return;
        }

        foreach (var player in players.Take(12))
        {
            var info = new StackPanel();
            info.Children.Add(new TextBlock
            {
                Text = player.Name,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = textBrush
            });
            info.Children.Add(new TextBlock
            {
                Text = Localization.Format(
                    "L.Achievements.PlayersSummary",
                    player.Games,
                    player.Wins,
                    player.Draws,
                    player.AverageScore,
                    player.BestScore),
                FontSize = 10.5,
                Foreground = mutedBrush,
                Margin = new Thickness(0, 1, 0, 0)
            });
            PlayersPanel.Children.Add(new Border
            {
                MinWidth = 250,
                Margin = new Thickness(0, 0, 10, 6),
                Padding = new Thickness(10, 6, 10, 6),
                Background = surfaceBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Child = info
            });
        }
    }

    private void Render(IReadOnlyList<LeaderboardEntryDto> entries, int columnCount)
    {
        RowsPanel.Children.Clear();

        if (entries.Count == 0)
        {
            RowsPanel.Children.Add(new TextBlock
            {
                Text = Localization.Format("L.Leaderboard.EmptyForVariant", columnCount),
                Foreground = (Brush)FindResource("MutedTextBrush"),
                FontSize = 14,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 40, 0, 40)
            });
            return;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            RowsPanel.Children.Add(MakeRow(entries[i], i));
        }
    }

    private UIElement MakeRow(LeaderboardEntryDto entry, int index)
    {
        var textBrush = (Brush)FindResource("TextBrush");
        var mutedBrush = (Brush)FindResource("MutedTextBrush");
        var accentBrush = (Brush)FindResource("AccentBrush");
        var surfaceBrush = (Brush)FindResource("SurfaceAltBrush");
        var borderBrush = (Brush)FindResource("BorderBrush");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });

        var badge = MakeRankBadge(entry.Rank, mutedBrush);

        var players = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        players.Children.Add(MakeCellText(entry.Participants, textBrush, true, HorizontalAlignment.Left));
        players.Children.Add(new TextBlock
        {
            Text = Localization.Format(
                "L.Leaderboard.VariantLine",
                entry.ColumnCount,
                entry.DiceCount,
                ModeLabel(entry.Mode)),
            FontSize = 11,
            Foreground = mutedBrush,
            Margin = new Thickness(0, 2, 0, 0)
        });

        var scoreText = MakeCellText(entry.Score.ToString(), accentBrush, true, HorizontalAlignment.Right);
        var dateText = MakeCellText(entry.AchievedAt.ToLocalTime().ToString("dd.MM.yyyy"), mutedBrush, false, HorizontalAlignment.Right);

        foreach (var (element, column) in new[] { (badge, 0), (players, 1), (scoreText, 2), (dateText, 3) })
        {
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }

        bool podium = index < 3;
        return new Border
        {
            Background = index % 2 == 0 ? surfaceBrush : Brushes.Transparent,
            BorderBrush = podium ? accentBrush : borderBrush,
            BorderThickness = podium ? new Thickness(1) : new Thickness(0),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 2, 0, 2),
            Child = grid
        };
    }

    private static string ModeLabel(GameMode mode) => Localization.Text(mode switch
    {
        GameMode.TwoPlayer => "L.Leaderboard.ModeLocal",
        GameMode.VersusComputer => "L.Leaderboard.ModeBot",
        GameMode.Lan => "L.Leaderboard.ModeLan",
        _ => "L.Leaderboard.ModeSolo"
    });

    private UIElement MakeRankBadge(int rank, Brush mutedBrush)
    {
        Brush background = rank switch
        {
            1 => (Brush)FindResource("WarningBrush"),
            2 => MakeSolid(0xC3, 0xCB, 0xD9),
            3 => MakeSolid(0xD0, 0x8A, 0x54),
            _ => (Brush)FindResource("PanelBrush")
        };
        var foreground = rank is >= 1 and <= 3 ? MakeSolid(0x14, 0x16, 0x1E) : mutedBrush;

        return new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Background = background,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = rank.ToString(),
                Foreground = foreground,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    private static Brush MakeSolid(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static TextBlock MakeCellText(string text, Brush foreground, bool bold, HorizontalAlignment alignment) => new()
    {
        Text = text,
        Foreground = foreground,
        FontSize = 14,
        FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        HorizontalAlignment = alignment,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        _clearHistoryPending = false;
        PopupTitle.SetResourceReference(TextBlock.TextProperty, "L.Leaderboard.ClearTitle");
        PopupText.Text = Localization.Format("L.Leaderboard.ClearText", _viewModel.ColumnCount);
        PopupOverlay.Visibility = Visibility.Visible;
        UiAnimations.FadeIn(PopupOverlay, 0.16);
    }

    private void OnClearHistoryClick(object sender, RoutedEventArgs e)
    {
        _clearHistoryPending = true;
        PopupTitle.SetResourceReference(TextBlock.TextProperty, "L.Leaderboard.ClearHistoryTitle");
        PopupText.Text = Localization.Text("L.Leaderboard.ClearHistoryText");
        PopupOverlay.Visibility = Visibility.Visible;
        UiAnimations.FadeIn(PopupOverlay, 0.16);
    }

    private void OnClearCancelled(object sender, RoutedEventArgs e)
    {
        _clearHistoryPending = false;
        PopupOverlay.Visibility = Visibility.Collapsed;
    }

    private async void OnClearConfirmed(object sender, RoutedEventArgs e)
    {
        PopupOverlay.Visibility = Visibility.Collapsed;
        bool clearHistory = _clearHistoryPending;
        _clearHistoryPending = false;
        await RunSafeAsync(clearHistory ? _viewModel.ClearHistoryAsync : _viewModel.ClearAsync);
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        _onBack();
    }
}
