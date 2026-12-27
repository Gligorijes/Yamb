using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Yamb.Application.DTOs;
using Yamb.Domain.Enums;

namespace Yamb.Presentation.Wpf.Views;

public partial class GameView : UserControl
{
    private void OnMenuClick(object sender, RoutedEventArgs e)
    {
        ShowPopup(
            L("L.Game.PausedTitle"),
            L("L.Game.PausedText"),
            (L("L.Game.Yes"), () => { _botCts.Cancel(); HidePopup(); _onExitToMenu(); }
        ),
            (L("L.Game.No"), HidePopup));
    }

    private async Task HandleGameOverAsync(GameDto game)
    {
        if (_viewModel.GameOverHandled) return;
        _viewModel.GameOverHandled = true;
        _botCts.Cancel();

        bool lost = game.Players.Count == 2 && game.Mode == GameMode.VersusComputer &&
            game.Result is GameResult.PlayerTwoWins or GameResult.Draw;
        GameSounds.Play(lost ? GameSound.Lose : GameSound.Win);

        var message = new StringBuilder();
        foreach (var player in game.Players)
        {
            message.AppendLine(Localization.Format(
                "L.Game.PlayerResult",
                player.Name,
                player.Scoresheet.FinalScore ?? 0));
        }

        message.AppendLine();
        message.Append(game.Players.Count == 1
            ? L("L.Game.SheetComplete")
            : game.Result switch
            {
                GameResult.Draw => L("L.Game.Draw"),
                GameResult.PlayerOneWins => Localization.Format("L.Game.Winner", game.Players[0].Name),
                GameResult.PlayerTwoWins => Localization.Format("L.Game.Winner", game.Players[1].Name),
                GameResult.PlayerThreeWins => Localization.Format("L.Game.Winner", game.Players[2].Name),
                GameResult.PlayerFourWins => Localization.Format("L.Game.Winner", game.Players[3].Name),
                _ => L("L.Game.SheetComplete")
            });

        if (game.UnlockedAchievements.Count > 0)
        {
            message.AppendLine();
            message.AppendLine(L("L.Game.NewAchievements"));
            foreach (var achievement in game.UnlockedAchievements)
                message.AppendLine($"  {achievement.Glyph}  {Localization.Text(achievement.NameKey)}");
        }

        if (game.CompletionRecorded)
        {
            try { await _viewModel.DeleteGameAsync(); }
            catch (Exception ex) { AppLog.Write("Finished game cleanup", ex); }
        }

        if (game.Mode == GameMode.Lan)
        {
            ShowPopup(
                L("L.Game.GameOver"),
                message.ToString(),
                (L("L.Game.Rematch"), () =>
                {
                    HidePopup();
                    BeginLanRematch();
                }
            ),
                (L("L.Game.BackToLeaderboard"), () => OnGameOverConfirmed(game.Columns.Count)),
                (L("L.Game.BackToMenu"), OnGameOverToMenu));
            return;
        }

        ShowPopup(
            L("L.Game.GameOver"),
            message.ToString(),
            (L("L.Game.Rematch"), () =>
            {
                HidePopup();
                _onRematch(game);
            }
        ),
            (L("L.Game.BackToLeaderboard"), () => OnGameOverConfirmed(game.Columns.Count)),
            (L("L.Game.BackToMenu"), OnGameOverToMenu));
    }

    private void OnGameOverConfirmed(int columnCount)
    {
        HidePopup();
        _onGameOver(columnCount);
    }

    private void OnGameOverToMenu()
    {
        HidePopup();
        _botCts.Cancel();
        _onExitToMenu();
    }

    private void ShowPopup(string title, string message, params (string Label, Action Handler)[] buttons)
    {
        PopupTitle.Text = title;
        PopupText.Text = message;
        PopupButtons.Children.Clear();
        _popupEscapeAction = null;
        Button? firstButton = null;

        for (int i = 0; i < buttons.Length; i++)
        {
            var (label, handler) = buttons[i];
            var button = new Button
            {
                Content = label,
                Style = (Style)FindResource("SmallButtonStyle"),
                Height = 36,
                MinWidth = 92,
                Margin = new Thickness(6, 0, 6, 0)
            };
            AutomationProperties.SetAutomationId(button, $"PopupButton{i}");
            AutomationProperties.SetName(button, label);
            var action = handler;
            button.Click += (_, _) => action();
            PopupButtons.Children.Add(button);
            firstButton ??= button;
        }

        AutomationProperties.SetAutomationId(PopupTitle, "PopupTitle");
        AutomationProperties.SetLiveSetting(PopupText, AutomationLiveSetting.Assertive);
        PopupOverlay.Visibility = Visibility.Visible;
        UiAnimations.FadeIn(PopupOverlay, 0.16);
        UiAnimations.PopIn(PopupPanel);
        if (firstButton is not null)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (PopupOverlay.Visibility == Visibility.Visible && firstButton.IsVisible)
                    firstButton.Focus();
            }), DispatcherPriority.Input);
        }
    }

    private void HidePopup()
    {
        _popupEscapeAction = null;
        bool restoreFocus = PopupOverlay.IsKeyboardFocusWithin;
        PopupOverlay.Visibility = Visibility.Collapsed;
        if (restoreFocus)
            Keyboard.Focus(this);
    }

}
