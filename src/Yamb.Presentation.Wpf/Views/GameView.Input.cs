using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Yamb.Application.DTOs;
using Yamb.Domain.Enums;

namespace Yamb.Presentation.Wpf.Views;

public partial class GameView : UserControl
{
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (PopupOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape && _popupEscapeAction is { } escape)
            {
                escape();
                e.Handled = true;
            }
            return;
        }

        if (e.Key is Key.R or Key.Space)
        {
            if (_rollButton?.IsEnabled == true)
            {
                OnRollClick(this, new RoutedEventArgs());
                e.Handled = true;
            }

            return;
        }

        int? dieIndex = e.Key switch
        {
            Key.D1 or Key.NumPad1 => 0,
            Key.D2 or Key.NumPad2 => 1,
            Key.D3 or Key.NumPad3 => 2,
            Key.D4 or Key.NumPad4 => 3,
            Key.D5 or Key.NumPad5 => 4,
            Key.D6 or Key.NumPad6 => 5,
            _ => null
        };

        if (dieIndex is int index)
        {
            var game = _lastGame;
            if (game is not null &&
                game.RollNumber >= 1 &&
                game.RollNumber < _rules.MaxRollsPerTurn &&
                index < game.Dice.Dice.Count)
            {
                _ = OnDieClick(game.CurrentPlayerIndex, index);
            }

            e.Handled = true;
            return;
        }

        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            if (MoveCellSelection(e.Key))
                e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            var game = _lastGame;
            if (game is not null && IsLocalTurn(game) && !game.IsGameOver)
            {
                if (_selectedCell is { } selected &&
                    selected.PlayerIndex == game.CurrentPlayerIndex &&
                    _viewModel.ContainsMove(selected.PlayerIndex, selected.Column, selected.Row))
                {
                    _ = OnCellClick(game.CurrentPlayerIndex, selected.Column, selected.Row);
                    e.Handled = true;
                    return;
                }

                if (game.AnnouncedRow is { } row && game.RollNumber >= _rules.MaxRollsPerTurn)
                {
                    _ = OnCellClick(game.CurrentPlayerIndex, Column.Announcement, row);
                    e.Handled = true;
                }
            }

            return;
        }

        if (e.Key == Key.F1)
        {
            _onHelp();
            e.Handled = true;
        }
    }

    private bool MoveCellSelection(Key key)
    {
        var game = _lastGame;
        if (game is null || game.IsGameOver || !IsLocalTurn(game)) return false;
        if (_viewModel.AvailableMoveCount == 0) return false;

        int playerIndex = game.CurrentPlayerIndex;
        int columnCount = _columns.Count;
        const int rowCount = 13;
        int total = columnCount * rowCount;
        if (total <= 0) return false;

        int currentColumn = -1;
        int currentRow = -1;
        if (_selectedCell is { } selected && selected.PlayerIndex == playerIndex)
        {
            currentColumn = IndexOfColumn(selected.Column);
            currentRow = Array.IndexOf(Rows, selected.Row);
        }

        int index = currentColumn >= 0 && currentRow >= 0
            ? currentRow * columnCount + currentColumn
            : (key is Key.Left or Key.Up ? total : -1);

        int step = key switch
        {
            Key.Right => 1,
            Key.Left => -1,
            Key.Down => columnCount,
            _ => -columnCount
        };

        for (int attempt = 0; attempt < total; attempt++)
        {
            index = ((index + step) % total + total) % total;
            int col = index % columnCount;
            int row = index / columnCount;
            var column = _columns[col];
            var rowValue = Rows[row];
            if (!_viewModel.ContainsMove(playerIndex, column, rowValue)) continue;
            if (!_sheets[playerIndex].Cells.TryGetValue((column, rowValue), out var button) || !button.IsEnabled) continue;

            _selectedCell = (playerIndex, column, rowValue);
            button.Focus();
            ShowPreview(playerIndex, column, rowValue, button);
            return true;
        }

        return false;
    }

    private int IndexOfColumn(Column column)
    {
        for (int i = 0; i < _columns.Count; i++)
        {
            if (_columns[i] == column) return i;
        }
        return -1;
    }
}
