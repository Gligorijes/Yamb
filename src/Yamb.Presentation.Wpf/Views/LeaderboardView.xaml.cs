using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Domain.Exceptions;

namespace Yamb.Presentation.Wpf.Views;

public partial class LeaderboardView : UserControl
{
    private static readonly int[] VariantColumnCounts = { 4, 5, 6, 7, 8, 9, 10 };

    private readonly ILeaderboardService _leaderboardService;
    private readonly Action _onBack;
    private readonly Dictionary<int, Button> _variantButtons = new();
    private int _columnCount;
    private bool _busy;

    public LeaderboardView(
        ILeaderboardService leaderboardService,
        Action onBack,
        int initialColumnCount = 7)
    {
        InitializeComponent();
        _leaderboardService = leaderboardService;
        _onBack = onBack;
        _columnCount = initialColumnCount is >= 4 and <= 10 ? initialColumnCount : 7;
        BuildVariantTabs();
        Loaded += OnViewLoaded;
    }

    private async void OnViewLoaded(object sender, RoutedEventArgs e)
    {
        await LoadAsync();
    }

    private void BuildVariantTabs()
    {
        VariantTabs.Children.Clear();
        _variantButtons.Clear();

        foreach (int count in VariantColumnCounts)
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
            button.Click += (_, _) => SelectVariant(count);

            _variantButtons[count] = button;
            VariantTabs.Children.Add(button);
        }

        UpdateVariantTabs();
    }

    private async void SelectVariant(int columnCount)
    {
        if (_columnCount == columnCount) return;

        _columnCount = columnCount;
        UpdateVariantTabs();
        await LoadAsync();
    }

    private void UpdateVariantTabs()
    {
        foreach (var (count, button) in _variantButtons)
        {
            button.Tag = count == _columnCount ? "active" : null;
        }
    }

    private async Task LoadAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            while (true)
            {
                int requested = _columnCount;
                var entries = await _leaderboardService.GetTopScoresAsync(requested);
                if (requested != _columnCount) continue;

                Render(entries);
                break;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), ErrorText.From(ex), Localization.Text("L.App.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
        }
    }

    private void Render(IReadOnlyList<LeaderboardEntryDto> entries)
    {
        RowsPanel.Children.Clear();

        if (entries.Count == 0)
        {
            RowsPanel.Children.Add(new TextBlock
            {
                Text = Localization.Format("L.Leaderboard.EmptyForVariant", _columnCount),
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
        var nameText = MakeCellText(entry.Participants, textBrush, true, HorizontalAlignment.Left);
        var scoreText = MakeCellText(entry.Score.ToString(), accentBrush, true, HorizontalAlignment.Right);
        var dateText = MakeCellText(entry.AchievedAt.ToLocalTime().ToString("dd.MM.yyyy"), mutedBrush, false, HorizontalAlignment.Right);

        foreach (var (element, column) in new[] { (badge, 0), (nameText, 1), (scoreText, 2), (dateText, 3) })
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
        PopupText.Text = Localization.Format("L.Leaderboard.ClearText", _columnCount);
        PopupOverlay.Visibility = Visibility.Visible;
        UiAnimations.FadeIn(PopupOverlay, 0.16);
    }

    private void OnClearCancelled(object sender, RoutedEventArgs e)
    {
        PopupOverlay.Visibility = Visibility.Collapsed;
    }

    private async void OnClearConfirmed(object sender, RoutedEventArgs e)
    {
        PopupOverlay.Visibility = Visibility.Collapsed;
        try
        {
            await _leaderboardService.ClearScoresAsync(_columnCount);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), ErrorText.From(ex), Localization.Text("L.App.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        _onBack();
    }
}
