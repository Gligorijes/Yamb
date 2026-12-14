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
using Yamb.Application.Models;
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
        string waitingText = lanWaiting ? L("L.Game.WaitingOpponent") : BotThinkingText();
        ThinkingPill.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        ThinkingPillText.Text = waitingText;

        var current = game.Players[game.CurrentPlayerIndex].Scoresheet;
        if (_statusProgress is not null)
        {
            _statusProgress.Text = Localization.Format("L.Game.Progress", current.FilledCells, current.TotalCells);
        }

        if (_statusRolls is not null)
        {
            _statusRolls.Text = waiting ? waitingText : RollsText(game.RollNumber);
        }

        if (_rollButton is not null)
        {
            _rollButton.IsEnabled = game.RollNumber < _rules.MaxRollsPerTurn
                && !game.IsGameOver
                && IsLocalTurn(game);
        }

        UpdateDice(game);
    }

    private string BotThinkingText()
    {
        string difficulty = Localization.Text(_botAdvisor.Difficulty switch
        {
            BotDifficulty.Normal => "L.Settings.BotNormal",
            BotDifficulty.Expert => "L.Settings.BotExpert",
            BotDifficulty.Master => "L.Settings.BotMaster",
            _ => "L.Settings.BotHard"
        });
        return Localization.Format("L.Game.BotThinkingDifficulty", difficulty);
    }

    private void UpdateSheet(SheetView view, PlayerDto player, GameDto game)
    {
        var sheet = player.Scoresheet;
        bool active = view.PlayerIndex == game.CurrentPlayerIndex;
        bool interactive = active && !game.IsGameOver && IsLocalTurn(game);

        view.NameText.Text = player.Name;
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
            bool writable = _availableMoves.ContainsKey((view.PlayerIndex, column, row));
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
        for (int p = 0; p < _diceRows.Count; p++)
        {
            var stack = _diceRows[p];
            var dice = _diceCache.TryGetValue(p, out var cached) ? cached : game.Dice;
            bool canHold = p == game.CurrentPlayerIndex
                && game.RollNumber >= 1
                && !game.IsGameOver
                && IsLocalTurn(game)
                && (game.RollNumber < _rules.MaxRollsPerTurn || dice.Dice.Any(die => die.IsHeld));
            string signature = $"{WpfSettings.DieSize}|{WpfSettings.FaceStyle}|{canHold}|" +
                string.Join(',', dice.Dice.Select(die => $"{die.Value}:{die.IsHeld}"));
            if (_diceViewSignatures.TryGetValue(p, out string? previous) && previous == signature)
                continue;
            _diceViewSignatures[p] = signature;

            stack.Children.Clear();
            for (int i = 0; i < dice.Dice.Count; i++)
            {
                stack.Children.Add(CreateDie(p, i, dice.Dice[i], canHold));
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
