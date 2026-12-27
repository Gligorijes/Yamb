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
    private void BuildLayout(GameDto game)
    {
        HeaderText.Text = game.Mode switch
        {
            GameMode.VersusComputer => L("L.Game.Bot"),
            GameMode.TwoPlayer when game.Players.Count > 2 => Localization.Format(
                "L.Game.LocalPlayersN", game.Players.Count),
            GameMode.TwoPlayer => L("L.Game.TwoPlayer"),
            GameMode.Lan => L("L.Game.Lan"),
            _ => L("L.Game.SinglePlayer")
        };
        DifficultyText.Text = game.Mode == GameMode.VersusComputer
            ? Localization.Format("L.Game.Difficulty", L(DifficultyKey(game.BotDifficulty)))
            : string.Empty;
        _columns = game.Columns;
        ContentGrid.Children.Clear();
        _sheets.Clear();
        _diceRows.Clear();
        _diceViewSignatures.Clear();

        var content = game.Players.Count > 2
            ? BuildMultiPlayerLayout(game)
            : game.Players.Count == 2
                ? BuildTwoPlayerLayout(game)
                : BuildSingleLayout(game);
        ContentGrid.Children.Add(content);
        UiAnimations.FadeIn((FrameworkElement)content, 0.22);

        for (int i = 0; i < game.Players.Count; i++)
        {
            _diceCache[i] = game.Dice;
        }
    }

    private static string DifficultyKey(BotDifficulty difficulty) => difficulty switch
    {
        BotDifficulty.Normal => "L.Settings.BotNormal",
        BotDifficulty.Expert => "L.Settings.BotExpert",
        BotDifficulty.Master => "L.Settings.BotMaster",
        _ => "L.Settings.BotHard"
    };

    private UIElement BuildSingleLayout(GameDto game)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });

        var sheet = BuildSheetCard(0);
        var sheetHost = BuildSheetHost(sheet, SingleSheetWidth, SheetNaturalHeight);
        sheetHost.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(sheetHost, 0);
        grid.Children.Add(sheetHost);

        var rail = BuildControlRail();
        Grid.SetColumn(rail, 2);
        grid.Children.Add(rail);
        return grid;
    }

    private UIElement BuildTwoPlayerLayout(GameDto game)
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var sheets = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top
        };
        sheets.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sheets.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        sheets.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        for (int i = 0; i < 2; i++)
        {
            var card = BuildSheetCard(i);
            Grid.SetColumn(card, i * 2);
            sheets.Children.Add(card);
        }

        Grid.SetRow(sheets, 0);
        var sheetHost = BuildSheetHost(sheets, TwoSheetWidth, SheetNaturalHeight);
        root.Children.Add(sheetHost);

        var command = BuildCommandBar();
        Grid.SetRow(command, 1);
        command.Margin = new Thickness(0, 16, 0, 0);
        root.Children.Add(command);
        return root;
    }

    private const double SheetMaxScale = 1.3;
    private const double SheetNaturalHeight = 600;

    private double SingleSheetWidth => 212 + 52 * _columns.Count;

    private double TwoSheetWidth => 2 * SingleSheetWidth + 22;

    private static Viewbox BuildSheetHost(UIElement child, double naturalWidth, double naturalHeight) => new()
    {
        Child = child,
        Stretch = Stretch.Uniform,
        StretchDirection = StretchDirection.Both,
        MaxWidth = naturalWidth * SheetMaxScale,
        MaxHeight = naturalHeight * SheetMaxScale,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };

    private UIElement BuildMultiPlayerLayout(GameDto game)
    {
        for (int i = 0; i < game.Players.Count; i++)
        {
            BuildSheetCard(i);
        }

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });

        _multiSheetHost = BuildSheetHost(_sheets[0].Card, SingleSheetWidth, SheetNaturalHeight);
        _multiSheetHost.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(_multiSheetHost, 0);
        grid.Children.Add(_multiSheetHost);

        var rail = BuildControlRail(showStandings: true);
        Grid.SetColumn(rail, 2);
        grid.Children.Add(rail);
        return grid;
    }

    private Border BuildControlRail(bool showStandings = false)
    {
        var tray = BuildDiceTray();
        tray.Margin = new Thickness(0, 12, 0, 0);

        _statusProgress = MakeStatusText("ProgressText", _accentBrush, 18);
        _statusRolls = MakeStatusText("RollsText", _mutedBrush, 12.5);
        _statusHint = MakeStatusText("HintText", _mutedBrush, 11.5);
        _statusHint.TextWrapping = TextWrapping.Wrap;
        _statusHint.TextAlignment = TextAlignment.Center;
        _statusHint.Margin = new Thickness(0, 4, 0, 0);
        AutomationProperties.SetLiveSetting(_statusHint, AutomationLiveSetting.Polite);
        _rollButton = MakeRollButton();

        var stack = new StackPanel();
        stack.Children.Add(MakeSectionLabel(L("L.Game.Status")));
        stack.Children.Add(_statusProgress);
        stack.Children.Add(_statusRolls);
        stack.Children.Add(_statusHint);
        stack.Children.Add(_rollButton);
        stack.Children.Add(MakeSeparator(new Thickness(0, 18, 0, 18)));
        stack.Children.Add(MakeSectionLabel(L("L.Game.Dice")));
        stack.Children.Add(tray);
        stack.Children.Add(new TextBlock
        {
            Text = L("L.Game.DiceHint"),
            FontSize = 11.5,
            Foreground = _mutedBrush,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 14, 0, 0)
        });
        stack.Children.Add(new TextBlock
        {
            Text = L("L.Game.KeyboardHint"),
            FontSize = 10.5,
            Foreground = _mutedBrush,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0)
        });

        if (showStandings)
        {
            stack.Children.Add(MakeSeparator(new Thickness(0, 16, 0, 14)));
            stack.Children.Add(MakeSectionLabel(L("L.Game.Standings")));
            _standingsPanel = new StackPanel();
            stack.Children.Add(_standingsPanel);
        }

        return MakeCard(stack, new Thickness(22, 20, 22, 20));
    }

    private Border BuildCommandBar()
    {
        var leftTray = BuildDiceTray();
        var rightTray = BuildDiceTray();

        _statusProgress = MakeStatusText("ProgressText", _accentBrush, 18);
        _statusRolls = MakeStatusText("RollsText", _mutedBrush, 12.5);
        _rollButton = MakeRollButton();

        var center = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 18, 0)
        };
        center.Children.Add(_statusProgress);
        center.Children.Add(_statusRolls);
        center.Children.Add(_rollButton);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Grid.SetColumn(leftTray, 0);
        Grid.SetColumn(center, 1);
        Grid.SetColumn(rightTray, 2);
        grid.Children.Add(leftTray);
        grid.Children.Add(center);
        grid.Children.Add(rightTray);

        return MakeCard(grid, new Thickness(20, 14, 20, 14));
    }

    private Viewbox BuildDiceTray()
    {
        var tray = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _diceRows.Add(tray);

        return new Viewbox
        {
            Child = tray,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private Border BuildSheetCard(int playerIndex)
    {
        var view = new SheetView { PlayerIndex = playerIndex };
        _sheets.Add(view);

        var avatarText = new TextBlock
        {
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            Foreground = _accentBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAutomationId(avatarText, $"PlayerAvatar{playerIndex}");
        view.AvatarText = avatarText;

        var avatar = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(13),
            Background = _accentSoftBrush,
            BorderBrush = _accentBrush,
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = avatarText
        };

        var nameText = new TextBlock
        {
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = _textBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(10, 0, 11, 0)
        };
        AutomationProperties.SetAutomationId(nameText, $"PlayerBarName{playerIndex}");
        view.NameText = nameText;

        var badgeContent = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        badgeContent.Children.Add(new Ellipse
        {
            Width = 7,
            Height = 7,
            Fill = _accentBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 5, 0)
        });
        badgeContent.Children.Add(new TextBlock
        {
            Text = L("L.Game.Active"),
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Foreground = _accentBrush,
            VerticalAlignment = VerticalAlignment.Center
        });
        var badge = new Border
        {
            Background = _accentSoftBrush,
            BorderBrush = _accentBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(9, 4, 10, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            Child = badgeContent
        };
        view.ActiveBadge = badge;

        var header = new Grid { Margin = new Thickness(0, 0, 0, 9) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(avatar, 0);
        Grid.SetColumn(nameText, 1);
        Grid.SetColumn(badge, 2);
        header.Children.Add(avatar);
        header.Children.Add(nameText);
        header.Children.Add(badge);

        var sheetGrid = BuildSheetGrid(view);

        var frame = new Border
        {
            Background = _sheetFrameBrush,
            BorderBrush = _borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(3),
            SnapsToDevicePixels = true,
            Child = sheetGrid
        };

        var totalText = new TextBlock
        {
            FontSize = 30,
            FontWeight = FontWeights.Bold,
            Foreground = _greenBrush,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAutomationId(totalText, $"PlayerTotal_{playerIndex}");
        view.TotalText = totalText;

        var footer = new Grid();
        footer.Children.Add(new TextBlock
        {
            Text = L("L.Game.Result"),
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = _mutedBrush,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left
        });
        footer.Children.Add(totalText);

        var resultStrip = new Border
        {
            Background = _accentSoftBrush,
            BorderBrush = _accentBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(15),
            Padding = new Thickness(15, 7, 15, 7),
            Margin = new Thickness(0, 10, 0, 0),
            Child = footer
        };

        var stack = new StackPanel();
        stack.Children.Add(header);
        stack.Children.Add(frame);
        stack.Children.Add(resultStrip);

        var card = MakeCard(stack, new Thickness(17, 15, 17, 13));
        card.HorizontalAlignment = HorizontalAlignment.Center;
        view.Card = card;
        return card;
    }

    private Grid BuildSheetGrid(SheetView view)
    {
        var grid = new Grid();

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(99) });
        for (int c = 0; c < _columns.Count; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        }
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });

        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(31) });
        for (int r = 0; r < 6; r++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
        for (int r = 0; r < 2; r++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
        for (int r = 0; r < 5; r++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });

        int totalColumn = _columns.Count + 1;

        var headerBand = new Border
        {
            Background = _headerBandBrush,
            BorderBrush = _borderStrongBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 0, 0, 2),
            IsHitTestVisible = false
        };
        Grid.SetRow(headerBand, 0);
        Grid.SetColumnSpan(headerBand, _columns.Count + 2);
        grid.Children.Add(headerBand);

        var totalRail = new Border
        {
            Background = _accentSoftBrush,
            BorderBrush = _borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Margin = new Thickness(2.5, 1, 2.5, 1),
            IsHitTestVisible = false
        };
        Grid.SetRow(totalRail, 1);
        Grid.SetRowSpan(totalRail, grid.RowDefinitions.Count - 1);
        Grid.SetColumn(totalRail, totalColumn);
        grid.Children.Add(totalRail);

        AddHeaderText(grid, 0, 0, "");
        for (int c = 0; c < _columns.Count; c++)
        {
            var column = _columns[c];
            AddColumnHeaderPill(
                grid,
                0,
                c + 1,
                ColumnHeader(column),
                $"{ColumnName(column)} \u2013 {ColumnTooltip(column)}");
        }
        AddHeaderText(grid, 0, totalColumn, "YAMB", null, true, 12.5);

        int row = 1;
        for (int r = 0; r < 6; r++)
        {
            AddRowLabel(grid, row, RowLabel(Rows[r]), RowTooltip(Rows[r]));
            AddValueRow(grid, view, row, Rows[r]);
            row++;
        }

        AddSumaRow(grid, view, row, L("L.Game.Sum"), BonusType.NumbersBonus);
        row++;

        AddRowLabel(grid, row, RowLabel(Row.Max), RowTooltip(Row.Max));
        AddValueRow(grid, view, row, Row.Max);
        row++;

        AddRowLabel(grid, row, RowLabel(Row.Min), RowTooltip(Row.Min));
        AddValueRow(grid, view, row, Row.Min);
        row++;

        AddSumaRow(grid, view, row, L("L.Game.Sum"), BonusType.MaxMinBonus);
        row++;

        for (int r = 8; r < 13; r++)
        {
            AddRowLabel(grid, row, RowLabel(Rows[r]), RowTooltip(Rows[r]));
            AddValueRow(grid, view, row, Rows[r]);
            row++;
        }

        AddSumaRow(grid, view, row, L("L.Game.Sum"), BonusType.CombinationsBonus);

        return grid;
    }

    private void AddColumnHeaderPill(Grid grid, int row, int column, string text, string? toolTip)
    {
        var label = new TextBlock
        {
            Text = text,
            Foreground = _accentBrush,
            FontSize = text.Contains('\n') ? 9.5 : 11.5,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (text.Contains('\n'))
        {
            label.LineHeight = 10.5;
            label.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        }
        if (text.Any(character => character > 127))
            label.FontFamily = new FontFamily("Segoe UI Symbol");

        var pill = new Border
        {
            Background = _accentSoftBrush,
            BorderBrush = _borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(2.5, 3, 2.5, 2),
            ToolTip = toolTip,
            Child = label
        };
        Grid.SetRow(pill, row);
        Grid.SetColumn(pill, column);
        grid.Children.Add(pill);
    }

    private void AddValueRow(Grid grid, SheetView view, int row, Row rowValue)
    {
        for (int c = 0; c < _columns.Count; c++)
        {
            var column = _columns[c];
            var button = new Button
            {
                Style = (Style)FindResource("SheetCellStyle"),
                Tag = "empty",
                Margin = new Thickness(1.75),
                Focusable = true
            };
            AutomationProperties.SetAutomationId(button, $"Cell_{view.PlayerIndex}_{column}_{rowValue}");
            AutomationProperties.SetHelpText(button, $"{ColumnName(column)} {RowLabel(rowValue)}");
            int playerIndex = view.PlayerIndex;
            button.Click += async (_, _) => await OnCellClick(playerIndex, column, rowValue);
            button.MouseEnter += (_, _) => ShowPreview(playerIndex, column, rowValue, button);
            button.MouseLeave += (_, _) => HidePreview(button);
            button.GotFocus += (_, _) =>
            {
                var current = _lastGame;
                if (current is not null && _sheets.Count > 0)
                    _selectedCell = (playerIndex, column, rowValue);
                ShowPreview(playerIndex, column, rowValue, button);
            };
            button.LostFocus += (_, _) => HidePreview(button);
            Grid.SetRow(button, row);
            Grid.SetColumn(button, c + 1);
            grid.Children.Add(button);
            view.Cells[(column, rowValue)] = button;
        }

        var rowTotal = new TextBlock
        {
            Foreground = _greenBrush,
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(rowTotal, row);
        Grid.SetColumn(rowTotal, _columns.Count + 1);
        grid.Children.Add(rowTotal);
        view.RowTotals[rowValue] = rowTotal;
    }

    private void AddSumaRow(Grid grid, SheetView view, int row, string label, BonusType bonusType)
    {
        var band = new Border
        {
            Background = _sumBandBrush,
            BorderBrush = _borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Margin = new Thickness(2, 2, 2, 2),
            SnapsToDevicePixels = true
        };
        Grid.SetRow(band, row);
        Grid.SetColumn(band, 0);
        Grid.SetColumnSpan(band, _columns.Count + 2);
        grid.Children.Add(band);

        AddSumaText(grid, row, 0, label, _textBrush, HorizontalAlignment.Left, new Thickness(10, 0, 0, 0));

        var cells = new Dictionary<Column, TextBlock>();
        for (int c = 0; c < _columns.Count; c++)
        {
            var column = _columns[c];
            var text = AddSumaText(grid, row, c + 1, "", _blueBrush, HorizontalAlignment.Center, new Thickness(0));
            AutomationProperties.SetAutomationId(text, $"SectionTotal_{view.PlayerIndex}_{column}_{SectionKey(bonusType)}");
            cells[column] = text;
        }

        var total = AddSumaText(
            grid,
            row,
            _columns.Count + 1,
            "",
            _greenBrush,
            HorizontalAlignment.Center,
            new Thickness(0));
        AutomationProperties.SetAutomationId(total, $"SectionGrandTotal_{view.PlayerIndex}_{SectionKey(bonusType)}");

        view.SectionTotals[bonusType] = cells;
        view.SectionGrandTotals[bonusType] = total;
    }

    private static string SectionKey(BonusType type) => type switch
    {
        BonusType.NumbersBonus => "Numbers",
        BonusType.MaxMinBonus => "MaxMin",
        BonusType.CombinationsBonus => "Combinations",
        _ => type.ToString()
    };

    private static TextBlock AddSumaText(Grid grid, int row, int column, string text, Brush foreground, HorizontalAlignment alignment, Thickness margin)
    {
        var block = new TextBlock
        {
            Text = text,
            Foreground = foreground,
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = margin
        };
        Grid.SetRow(block, row);
        Grid.SetColumn(block, column);
        grid.Children.Add(block);
        return block;
    }

    private void AddRowLabel(Grid grid, int row, string text, string? toolTip = null)
    {
        var band = new Border
        {
            Background = _labelBrush,
            BorderBrush = _borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(1.75),
            SnapsToDevicePixels = true
        };
        Grid.SetRow(band, row);
        Grid.SetColumn(band, 0);
        grid.Children.Add(band);

        var block = new TextBlock
        {
            Text = text,
            Foreground = _textBrush,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(10, 0, 4, 0),
            ToolTip = toolTip
        };
        Grid.SetRow(block, row);
        Grid.SetColumn(block, 0);
        grid.Children.Add(block);
    }

    private void AddHeaderText(
        Grid grid,
        int row,
        int column,
        string text,
        string? toolTip = null,
        bool accent = false,
        double fontSize = 12)
    {
        var block = new TextBlock
        {
            Text = text,
            Foreground = accent ? _accentBrush : _mutedBrush,
            FontSize = fontSize,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = toolTip
        };
        Grid.SetRow(block, row);
        Grid.SetColumn(block, column);
        grid.Children.Add(block);
    }

    private TextBlock MakeSectionLabel(string text) => new()
    {
        Text = text,
        FontSize = 11,
        FontWeight = FontWeights.Bold,
        Foreground = _mutedBrush,
        Margin = new Thickness(0, 2, 0, 8)
    };

    private static Border MakeSeparator(Thickness margin) => new()
    {
        Height = 1,
        Background = (Brush)System.Windows.Application.Current.FindResource("BorderBrush"),
        Margin = margin
    };

    private Border MakeCard(UIElement content, Thickness padding) => new()
    {
        Background = _panelGradientBrush,
        BorderBrush = _borderBrush,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(22),
        Padding = padding,
        Effect = _cardShadow,
        Child = content,
        VerticalAlignment = VerticalAlignment.Top
    };

    private static TextBlock MakeStatusText(string automationId, Brush foreground, double fontSize)
    {
        var text = new TextBlock
        {
            Foreground = foreground,
            FontSize = fontSize,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 2)
        };
        AutomationProperties.SetAutomationId(text, automationId);
        return text;
    }

    private Button MakeRollButton()
    {
        var button = new Button
        {
            Content = L("L.Game.Roll"),
            Style = (Style)FindResource("RollButtonStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 12, 0, 0)
        };
        AutomationProperties.SetAutomationId(button, "RollButton");
        button.Click += OnRollClick;
        return button;
    }
}
