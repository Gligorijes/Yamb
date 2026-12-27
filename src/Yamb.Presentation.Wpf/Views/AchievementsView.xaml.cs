using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;

namespace Yamb.Presentation.Wpf.Views;

public partial class AchievementsView : UserControl
{
    private readonly IAchievementsService _achievementsService;
    private readonly IStatsService _statsService;
    private readonly Action _onBack;
    private bool _busy;

    public AchievementsView(
        IAchievementsService achievementsService,
        IStatsService statsService,
        Action onBack)
    {
        InitializeComponent();
        _achievementsService = achievementsService;
        _statsService = statsService;
        _onBack = onBack;
        Loaded += OnViewLoaded;
    }

    private async void OnViewLoaded(object sender, RoutedEventArgs e)
    {
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var achievements = await _achievementsService.GetAchievementsAsync();
            var players = await _statsService.GetPlayerStatsAsync();
            RenderAchievements(achievements);
            RenderPlayers(players);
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
        finally
        {
            _busy = false;
        }
    }

    private void RenderAchievements(IReadOnlyList<AchievementDto> achievements)
    {
        AchievementsPanel.Children.Clear();
        int unlockedCount = achievements.Count(item => item.Unlocked);
        UnlockedCountText.Text = Localization.Format(
            "L.Achievements.Progress",
            unlockedCount,
            achievements.Count);
        ProgressPercent.Text = achievements.Count == 0
            ? "0%"
            : $"{Math.Round(100.0 * unlockedCount / achievements.Count)}%";

        var accentBrush = (Brush)FindResource("AccentBrush");
        var borderBrush = (Brush)FindResource("BorderBrush");
        var textBrush = (Brush)FindResource("TextBrush");
        var mutedBrush = (Brush)FindResource("MutedTextBrush");
        var surfaceBrush = (Brush)FindResource("SurfaceAltBrush");
        var shadow = (Effect)FindResource("CardShadow");

        foreach (var achievement in achievements)
        {
            bool unlocked = achievement.Unlocked;

            var glyphBorder = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(13),
                Background = surfaceBrush,
                BorderBrush = unlocked ? accentBrush : borderBrush,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = achievement.Glyph,
                    FontFamily = new FontFamily("Segoe UI Symbol"),
                    FontSize = 20,
                    Foreground = unlocked ? accentBrush : mutedBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };

            var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
            text.Children.Add(new TextBlock
            {
                Text = Localization.Text(achievement.NameKey),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = unlocked ? textBrush : mutedBrush,
                TextWrapping = TextWrapping.Wrap
            });
            text.Children.Add(new TextBlock
            {
                Text = Localization.Text(achievement.DescriptionKey),
                FontSize = 11.5,
                Foreground = mutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            text.Children.Add(new TextBlock
            {
                Text = unlocked && achievement.UnlockedAt is { } unlockedAt
                    ? Localization.Format("L.Achievements.UnlockedOn", unlockedAt.ToLocalTime().ToString("dd.MM.yyyy"))
                    : Localization.Text("L.Achievements.Locked"),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = unlocked ? accentBrush : mutedBrush,
                Margin = new Thickness(0, 7, 0, 0)
            });

            var layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(glyphBorder, 0);
            Grid.SetColumn(text, 1);
            layout.Children.Add(glyphBorder);
            layout.Children.Add(text);

            var card = new Border
            {
                Width = 272,
                MinHeight = 132,
                Margin = new Thickness(0, 0, 12, 12),
                Background = surfaceBrush,
                BorderBrush = unlocked ? accentBrush : borderBrush,
                BorderThickness = new Thickness(unlocked ? 1.5 : 1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 12, 14, 12),
                Opacity = unlocked ? 1.0 : 0.72,
                Effect = unlocked ? shadow : null,
                Child = layout
            };
            AutomationProperties.SetAutomationId(card, $"Achievement_{achievement.Id}");
            AutomationProperties.SetName(card, Localization.Text(achievement.NameKey));
            AchievementsPanel.Children.Add(card);
        }
    }

    private void RenderPlayers(IReadOnlyList<PlayerStatsDto> players)
    {
        PlayersPanel.Children.Clear();
        var mutedBrush = (Brush)FindResource("MutedTextBrush");
        var textBrush = (Brush)FindResource("TextBrush");
        var accentBrush = (Brush)FindResource("AccentBrush");
        var borderBrush = (Brush)FindResource("BorderBrush");
        var surfaceBrush = (Brush)FindResource("SurfaceAltBrush");

        if (players.Count == 0)
        {
            PlayersPanel.Children.Add(new TextBlock
            {
                Text = Localization.Text("L.Achievements.NoPlayers"),
                FontSize = 13,
                Foreground = mutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 8)
            });
            return;
        }

        for (int index = 0; index < players.Count; index++)
        {
            var player = players[index];
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var badgeForeground = index < 3 ? (Brush)FindResource("OnAccentBrush") : (Brush)FindResource("TextBrush");
            var rank = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(15),
                Background = index < 3 ? accentBrush : borderBrush,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = (index + 1).ToString(),
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Foreground = badgeForeground,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(rank, 0);
            row.Children.Add(rank);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = player.Name,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = textBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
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
                FontSize = 11.5,
                Foreground = mutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });
            if (player.BotGames > 0)
            {
                info.Children.Add(new TextBlock
                {
                    Text = Localization.Format(
                        "L.Achievements.PlayersBotSummary",
                        player.BotGames,
                        player.BotWins),
                    FontSize = 11,
                    Foreground = mutedBrush,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            Grid.SetColumn(info, 1);
            row.Children.Add(info);

            var lastPlayed = new TextBlock
            {
                Text = Localization.Format(
                    "L.Achievements.PlayersLastPlayed",
                    player.LastPlayed.ToLocalTime().ToString("dd.MM.yyyy")),
                FontSize = 10.5,
                Foreground = mutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(10, 0, 0, 0)
            };
            Grid.SetColumn(lastPlayed, 2);
            row.Children.Add(lastPlayed);

            var rowBorder = new Border
            {
                Background = surfaceBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 7, 12, 7),
                Child = row
            };
            AutomationProperties.SetAutomationId(rowBorder, $"PlayerRecord_{index}");
            AutomationProperties.SetName(rowBorder, Localization.Format(
                "L.Achievements.PlayersSummary",
                player.Games,
                player.Wins,
                player.Draws,
                player.AverageScore,
                player.BestScore));
            PlayersPanel.Children.Add(rowBorder);
        }
    }

    private void OnBackClick(object sender, RoutedEventArgs e) => _onBack();
}
