using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Domain.Enums;
using Yamb.Domain.Exceptions;
using Yamb.Domain.Rules;

namespace Yamb.Presentation.Wpf.Views;

public partial class GameView : UserControl
{
    private void UpdateAll(GameDto game)
    {
        for (int i = 0; i < _sheets.Count; i++)
        {
            UpdateSheet(_sheets[i], game.Players[i], game);
        }

        TurnText.Text = Localization.Format("L.Game.Turn", game.Players[game.CurrentPlayerIndex].Name);
        bool waiting = IsWaitingForRemote(game);
        bool lanWaiting = IsLan && waiting;
        ThinkingPill.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        ThinkingPillText.Text = lanWaiting ? L("L.Game.WaitingOpponent") : L("L.Game.BotThinking");

        var current = game.Players[game.CurrentPlayerIndex].Scoresheet;
        if (_statusProgress is not null)
        {
            _statusProgress.Text = Localization.Format("L.Game.Progress", current.FilledCells, current.TotalCells);
        }

        if (_statusRolls is not null)
        {
            _statusRolls.Text = waiting ? (lanWaiting ? L("L.Game.WaitingOpponent") : L("L.Game.BotThinking")) : RollsText(game.RollNumber);
            if (IsLan && _lanSession?.HostServer is not null && _lanGuestDisconnected && !game.IsGameOver)
                _statusRolls.Text = L("L.Game.LanGuestReconnecting");
        }

        string hint = BuildHint(game, waiting, lanWaiting);
        if (_statusHint is not null)
        {
            _statusHint.Text = hint;
        }
        if (!game.IsGameOver)
        {
            AutomationProperties.SetName(TurnText, Localization.Format(
                "L.Game.LiveTurn",
                game.Players[game.CurrentPlayerIndex].Name,
                hint));
        }

        if (_rollButton is not null)
        {
            _rollButton.IsEnabled = game.RollNumber < _rules.MaxRollsPerTurn
                && !game.IsGameOver
                && IsLocalTurn(game);
        }

        if (_selectedCell is { } selected &&
            (selected.PlayerIndex != game.CurrentPlayerIndex ||
             !IsLocalTurn(game) ||
             game.IsGameOver ||
             !_viewModel.ContainsMove(selected.PlayerIndex, selected.Column, selected.Row)))
        {
            _selectedCell = null;
        }

        UpdateDice(game);
        UpdateMultiPlayer(game);
    }

    private string BuildHint(GameDto game, bool waiting, bool lanWaiting)
    {
        if (game.IsGameOver) return string.Empty;
        if (waiting) return lanWaiting ? L("L.Game.WaitingOpponent") : L("L.Game.BotThinking");
        if (game.RollNumber == 0) return L("L.Game.HintRoll");
        if (game.RollNumber >= _rules.MaxRollsPerTurn) return L("L.Game.HintWrite");

        bool canAnnounce = game.RollNumber == 1 && game.AnnouncedRow is null &&
            _viewModel.HasAvailableColumn(game.CurrentPlayerIndex, Column.Announcement);
        return canAnnounce ? L("L.Game.HintAnnounce") : L("L.Game.HintHold");
    }

    private void UpdateMultiPlayer(GameDto game)
    {
        if (game.Players.Count <= 2) return;

        if (_multiSheetHost is not null)
        {
            var activeCard = _sheets[game.CurrentPlayerIndex].Card;
            if (!ReferenceEquals(_multiSheetHost.Child, activeCard))
                _multiSheetHost.Child = activeCard;
        }

        if (_standingsPanel is null) return;
        _standingsPanel.Children.Clear();
        for (int i = 0; i < game.Players.Count; i++)
        {
            var player = game.Players[i];
            bool active = i == game.CurrentPlayerIndex;
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            left.Children.Add(new TextBlock
            {
                Text = player.Name,
                FontSize = 12.5,
                FontWeight = active ? FontWeights.Bold : FontWeights.SemiBold,
                Foreground = active ? _accentBrush : _textBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            left.Children.Add(new TextBlock
            {
                Text = Localization.Format(
                    "L.Game.StandingLine",
                    player.Scoresheet.FilledCells,
                    player.Scoresheet.TotalCells,
                    _autoCalculate ? player.Scoresheet.CurrentScore : (player.Scoresheet.FinalScore ?? 0)),
                FontSize = 10.5,
                Foreground = _mutedBrush
            });
            Grid.SetColumn(left, 0);
            row.Children.Add(left);

            var total = new TextBlock
            {
                Text = (_autoCalculate ? player.Scoresheet.CurrentScore : player.Scoresheet.FinalScore ?? 0).ToString(),
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = _greenBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(total, 1);
            row.Children.Add(total);

            _standingsPanel.Children.Add(new Border
            {
                Background = active ? _accentTintBrush : (Brush)FindResource("SurfaceAltBrush"),
                BorderBrush = active ? _accentBrush : _borderBrush,
                BorderThickness = new Thickness(active ? 1.5 : 1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 6),
                Child = row
            });
        }
    }

    private void UpdateSheet(SheetView view, PlayerDto player, GameDto game)
    {
        var sheet = player.Scoresheet;
        bool active = view.PlayerIndex == game.CurrentPlayerIndex;
        bool interactive = active && !game.IsGameOver && IsLocalTurn(game);

        view.NameText.Text = player.Name;
        view.AvatarText.Text = string.IsNullOrWhiteSpace(player.Name)
            ? "?"
            : player.Name.Trim()[..1].ToUpperInvariant();
        view.Card.BorderBrush = active ? _accentBrush : _borderBrush;
        view.Card.BorderThickness = new Thickness(active ? 2 : 1);
        view.Card.Effect = active ? _accentGlow : _cardShadow;
        view.Card.Opacity = active ? 1.0 : 0.72;
        view.ActiveBadge.Visibility = active ? Visibility.Visible : Visibility.Collapsed;

        foreach (var ((column, row), button) in view.Cells)
        {
            bool filled = sheet.Cells[column].TryGetValue(row, out var value) && value.HasValue;
            bool announced = active && game.AnnouncedRow == row && column == Column.Announcement && !filled;
            bool canAnnounce = interactive && column == Column.Announcement &&
                               game.RollNumber == 1 && game.AnnouncedRow is null;
            bool writable = _viewModel.ContainsMove(view.PlayerIndex, column, row);
            bool enabled = interactive && (writable || canAnnounce);

            if (filled)
            {
                button.Content = value!.Value.ToString();
                button.Tag = "filled";
                button.IsEnabled = false;
            }
            else if (announced)
            {
                button.Content = "";
                button.Tag = "announced";
                button.IsEnabled = enabled;
            }
            else
            {
                button.Content = "";
                button.Tag = "empty";
                button.IsEnabled = enabled;
            }
        }

        foreach (var (bonusType, cells) in view.SectionTotals)
        {
            int? grandTotal = null;
            foreach (var (column, text) in cells)
            {
                var sectionTotal = GetSectionTotal(sheet, column, bonusType);
                text.Text = sectionTotal?.ToString() ?? "";
                if (sectionTotal is int value)
                    grandTotal = (grandTotal ?? 0) + value;
            }

            view.SectionGrandTotals[bonusType].Text = grandTotal?.ToString() ?? "";
        }

        foreach (var (row, text) in view.RowTotals)
        {
            text.Text = sheet.RowTotals[row]?.ToString() ?? "";
        }

        view.TotalText.Text = _autoCalculate
            ? sheet.CurrentScore.ToString()
            : (sheet.FinalScore?.ToString() ?? "");
    }

    private static int? GetSectionTotal(ScoresheetDto sheet, Column column, BonusType type)
    {
        var bonuses = sheet.Bonuses[column];
        var cells = sheet.Cells[column];
        return type switch
        {
            BonusType.NumbersBonus => bonuses.NumbersBonus ?? SumFilled(cells, NumberRows),
            BonusType.MaxMinBonus => bonuses.MaxMinBonus,
            BonusType.CombinationsBonus => bonuses.CombinationsBonus ?? SumFilled(cells, CombinationRows),
            _ => null
        };
    }

    private static int? SumFilled(IReadOnlyDictionary<Row, int?> cells, IReadOnlyList<Row> rows)
    {
        int total = 0;
        bool any = false;
        foreach (var row in rows)
        {
            if (cells.TryGetValue(row, out var value) && value.HasValue)
            {
                total += value.Value;
                any = true;
            }
        }

        return any ? total : null;
    }

    private void UpdateDice(GameDto game)
    {
        bool singleTrayMultiplayer = game.Players.Count > 2;
        for (int trayIndex = 0; trayIndex < _diceRows.Count; trayIndex++)
        {
            var stack = _diceRows[trayIndex];
            int owner = singleTrayMultiplayer ? game.CurrentPlayerIndex : trayIndex;
            var dice = singleTrayMultiplayer
                ? game.Dice
                : (_diceCache.TryGetValue(trayIndex, out var cached) ? cached : game.Dice);
            bool canHold = owner == game.CurrentPlayerIndex
                && game.RollNumber >= 1
                && !game.IsGameOver
                && IsLocalTurn(game)
                && (game.RollNumber < _rules.MaxRollsPerTurn || dice.Dice.Any(die => die.IsHeld));
            string signature = $"{owner}|{WpfSettings.DieSize}|{WpfSettings.FaceStyle}|{canHold}|" +
                string.Join(',', dice.Dice.Select(die => $"{die.Value}:{die.IsHeld}"));
            if (_diceViewSignatures.TryGetValue(trayIndex, out string? previous) && previous == signature)
                continue;
            _diceViewSignatures[trayIndex] = signature;

            stack.Children.Clear();
            for (int i = 0; i < dice.Dice.Count; i++)
            {
                stack.Children.Add(CreateDie(owner, i, dice.Dice[i], canHold));
            }
        }
    }

    private FrameworkElement CreateDie(int playerIndex, int dieIndex, DieDto die, bool canHold)
    {
        double size = WpfSettings.DieSize;
        var face = new Border
        {
            Background = _dieSurfaces[dieIndex % _dieSurfaces.Length],
            CornerRadius = new CornerRadius(size * 0.18),
            Opacity = die.IsHeld ? 0.55 : 1.0,
            Effect = _dieShadow,
            Child = DiceVisuals.BuildFace(die.Value, size, WpfSettings.FaceStyle)
        };

        var content = new Grid { Width = size, Height = size };
        content.Children.Add(face);
        if (die.IsHeld)
        {
            content.Children.Add(new Border
            {
                BorderBrush = _accentBrush,
                BorderThickness = new Thickness(2.5),
                CornerRadius = new CornerRadius(size * 0.18),
                Background = _accentTintBrush
            });
        }

        var button = new Button
        {
            Style = (Style)FindResource("DieButtonStyle"),
            Content = content,
            Width = size,
            Height = size,
            Margin = new Thickness(4, 0, 4, 0),
            IsEnabled = canHold,
            Cursor = canHold ? Cursors.Hand : Cursors.Arrow,
            ToolTip = canHold ? L(die.IsHeld ? "L.Game.HoldTooltip" : "L.Game.HoldHint") : null
        };
        AutomationProperties.SetAutomationId(button, $"Die{playerIndex}_{dieIndex}");
        AutomationProperties.SetName(button, $"{DieName(dieIndex)}: {die.Value}|{die.IsHeld}");
        button.Click += async (_, _) => await OnDieClick(playerIndex, dieIndex);
        return button;
    }

    private static Brush MakeAccentTint(Brush accent)
    {
        if (accent is not SolidColorBrush solid) return Brushes.Transparent;

        var tint = new SolidColorBrush(solid.Color) { Opacity = 0.18 };
        tint.Freeze();
        return tint;
    }

    private static string RollsText(int rolls) => rolls switch
    {
        0 => L("L.Game.Rolls0"),
        1 => L("L.Game.Rolls1"),
        _ => Localization.Format("L.Game.RollsN", rolls)
    };
}
