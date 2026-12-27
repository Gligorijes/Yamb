using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Domain.Exceptions;
using Yamb.Domain.Rules;
using Yamb.Presentation.Wpf.ViewModels;
using Yamb.Presentation.Wpf.Views;

namespace Yamb.Presentation.Wpf;

public partial class MainWindow : Window
{
    private const string KofiUrl = "https://ko-fi.com/gligorijes";

    private readonly IGameService _gameService;
    private readonly ILeaderboardService _leaderboardService;
    private readonly IStatsService _statsService;
    private readonly IAchievementsService _achievementsService;
    private readonly IBotAdvisor _botAdvisor;
    private readonly GameRuleset _rules;
    private readonly MainWindowViewModel _viewModel = new();
    private bool _started;
    private WindowState _previousState = WindowState.Normal;

    public MainWindow(
        IGameService gameService,
        ILeaderboardService leaderboardService,
        IStatsService statsService,
        IAchievementsService achievementsService,
        IBotAdvisor botAdvisor,
        GameRuleset rules)
    {
        InitializeComponent();
        if (SystemParameters.WorkArea.Width >= 1500 && SystemParameters.WorkArea.Height >= 860)
        {
            Width = 1320;
            Height = 800;
        }
        _gameService = gameService;
        _leaderboardService = leaderboardService;
        _statsService = statsService;
        _achievementsService = achievementsService;
        _botAdvisor = botAdvisor;
        _rules = rules;
        Localization.LanguageChanged += OnLanguageChanged;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Loaded += OnWindowLoaded;
        Closed += OnWindowClosed;
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        Localization.LanguageChanged -= OnLanguageChanged;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        Loaded -= OnWindowLoaded;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        _viewModel.RefreshLocalization();
        ApplyViewModelToUi();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e) => ApplyViewModelToUi();

    private void ApplyViewModelToUi()
    {
        if (BreadcrumbText is null) return;
        BreadcrumbText.Text = _viewModel.BreadcrumbText;
        FullscreenButton.Content = _viewModel.FullscreenGlyph;
        FullscreenButton.ToolTip = Localization.Text(_viewModel.FullscreenTooltipKey);
        UpdateButton.Visibility = _viewModel.UpdateButtonVisible ? Visibility.Visible : Visibility.Collapsed;
        UpdateButton.ToolTip = _viewModel.UpdateButtonTooltip;
        UpdateButtonText.Text = _viewModel.UpdateButtonText;
        SetActiveNav(_viewModel.BreadcrumbKey);
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        UiAnimations.FadeIn(this);
        if (_started) return;
        _started = true;
        await ShowMenuAsync();
        if (WpfSettings.LastLoadStatus != SettingsLoadStatus.Ok)
        {
            bool recovered = WpfSettings.LastLoadStatus == SettingsLoadStatus.RecoveredFromBackup;
            MessageBox.Show(
                this,
                Localization.Format(
                    recovered ? "L.Settings.BackupRecovered" : "L.Settings.LoadError",
                    WpfSettings.LastError ?? string.Empty),
                Localization.Text(recovered ? "L.Settings.BackupRecoveredTitle" : "L.Settings.LoadErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            WpfSettings.AcknowledgeLoadStatus();
        }
        if (WpfSettings.AutoCheckForUpdates)
            _ = _viewModel.CheckForUpdatesAsync();
    }

    private async Task ShowMenuAsync()
    {
        bool hasSaved;
        try
        {
            hasSaved = (await _gameService.ListGamesAsync()).Count > 0;
        }
        catch (Exception)
        {
            hasSaved = false;
        }

        var view = new MenuView(
            hasSaved,
            OnNewGameRequested,
            OnResumeRequested,
            OnSettingsRequested,
            OnLeaderboardRequested,
            OnHelpRequested,
            OnTutorialRequested,
            OnAchievementsRequested,
            Close);
        Navigate(view, "L.Nav.Menu");
    }

    private void Navigate(FrameworkElement view, string breadcrumbKey)
    {
        _viewModel.SetBreadcrumb(breadcrumbKey);
        BreadcrumbText.Text = _viewModel.BreadcrumbText;
        SetActiveNav(breadcrumbKey);
        PageHost.Content = view;
        UiAnimations.SlideIn(view);
    }

    private void SetActiveNav(string breadcrumbKey)
    {
        Button? active = breadcrumbKey switch
        {
            "L.Nav.Menu" => NavHome,
            "L.Nav.NewGame" => NavNewGame,
            "L.Nav.SavedGames" => NavSaved,
            "L.Nav.Leaderboard" => NavLeaderboard,
            "L.Nav.Achievements" => NavAchievements,
            "L.Nav.Settings" => NavSettings,
            "L.Nav.Help" => NavHelp,
            _ => null
        };

        foreach (var button in new[] { NavHome, NavNewGame, NavSaved, NavLeaderboard, NavAchievements, NavSettings, NavHelp })
            button.Tag = ReferenceEquals(button, active) ? "active" : null;
    }

    private void OnNavHomeClick(object sender, RoutedEventArgs e) => GoMenu();

    private void OnNavNewGameClick(object sender, RoutedEventArgs e) => OnNewGameRequested();

    private void OnNavSavedClick(object sender, RoutedEventArgs e) => OnResumeRequested();

    private void OnNavLeaderboardClick(object sender, RoutedEventArgs e) => OnLeaderboardRequested();

    private void OnNavAchievementsClick(object sender, RoutedEventArgs e) => OnAchievementsRequested();

    private void OnNavSettingsClick(object sender, RoutedEventArgs e) => OnSettingsRequested();

    private void OnNavHelpClick(object sender, RoutedEventArgs e) => OnHelpRequested();

    private void OnNavSupportClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(KofiUrl) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(
                this,
                Localization.Format("L.Settings.SupportOpenError", KofiUrl),
                Localization.Text("L.Settings.SupportOpenErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private async void OnUpdateButtonClick(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        try
        {
            var outcome = await _viewModel.DownloadLatestUpdateAsync();
            if (outcome.Success && outcome.InstallerPath is not null)
            {
                var confirm = MessageBox.Show(
                    this,
                    Localization.Format("L.Help.UpdateReadyConfirm", _viewModel.PendingUpdate?.LatestVersion ?? WpfSettings.LatestAvailableVersion ?? ""),
                    Localization.Text("L.Help.UpdateReadyTitle"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (confirm == MessageBoxResult.Yes)
                {
                    UpdateInstaller.StartInstallerAndShutdown(
                        outcome.InstallerPath,
                        () => System.Windows.Application.Current.Shutdown());
                }
                return;
            }

            if (!string.IsNullOrWhiteSpace(outcome.ErrorMessage))
            {
                MessageBox.Show(
                    this,
                    Localization.Format("L.Help.UpdateDownloadFailed", outcome.ErrorMessage),
                    Localization.Text("L.Help.UpdateDownloadFailedTitle"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            string url = _viewModel.FallbackUrl;
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(
                    this,
                    Localization.Format("L.Help.UpdateError", url),
                    Localization.Text("L.Help.UpdateErrorTitle"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
        finally
        {
            UpdateButton.IsEnabled = true;
            _viewModel.RefreshLocalization();
        }
    }

    private void OnNewGameRequested()
    {
        Navigate(new NewGameView(_gameService, OnGameStartRequested, OnLanGameReady, GoMenu), "L.Nav.NewGame");
    }

    private async void OnGameStartRequested(StartGameCommand command)
    {
        try
        {
            var game = await _gameService.StartGameAsync(command);
            ShowGame(_gameService, game.Id, localPlayerIndex: -1, lanSession: null);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ErrorText.From(ex), Localization.Text("L.App.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnLanGameReady(IGameService service, Guid gameId, int localPlayerIndex, Lan.LanSession session)
    {
        ShowGame(service, gameId, localPlayerIndex, session);
    }

    private async void OnResumeRequested()
    {
        try
        {
            var games = await _gameService.ListGamesAsync();
            if (games.Count == 0)
            {
                await ShowMenuAsync();
                return;
            }

            Navigate(
                new SavedGamesView(_gameService, ShowGame, GoMenu),
                "L.Nav.SavedGames");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ErrorText.From(ex), Localization.Text("L.App.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowGame(Guid gameId)
    {
        ShowGame(_gameService, gameId, localPlayerIndex: -1, lanSession: null);
    }

    private void ShowGame(IGameService service, Guid gameId, int localPlayerIndex, Lan.LanSession? lanSession)
    {
        Navigate(
            new GameView(
                service,
                _botAdvisor,
                _rules,
                gameId,
                localPlayerIndex,
                lanSession,
                GoMenu,
                OnGameCompleted,
                OnRematchRequested,
                OnLanGameChanged,
                () => ShowHelp(1)),
            "L.Nav.Game");
    }

    private void OnLanGameChanged(Guid gameId, Lan.LanSession session)
    {
        ShowGame(session.Service, gameId, session.LocalPlayerIndex, session);
    }

    private async void OnRematchRequested(GameDto game)
    {
        try
        {
            var variant = Enum.IsDefined(typeof(Yamb.Domain.Enums.SheetVariant), game.Columns.Count)
                ? (Yamb.Domain.Enums.SheetVariant)game.Columns.Count
                : Yamb.Domain.Enums.SheetVariant.Seven;
            var command = new StartGameCommand(
                game.Mode,
                game.Players.Select(player => player.Name).ToList(),
                variant,
                game.Dice.Dice.Count,
                BotDifficulty: game.BotDifficulty);
            var fresh = await _gameService.StartGameAsync(command);
            ShowGame(_gameService, fresh.Id, localPlayerIndex: -1, lanSession: null);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ErrorText.From(ex), Localization.Text("L.App.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnTutorialRequested()
    {
        Navigate(new TutorialView(GoMenu), "L.Nav.Tutorial");
    }

    private void OnAchievementsRequested()
    {
        Navigate(new AchievementsView(_achievementsService, _statsService, GoMenu), "L.Nav.Achievements");
    }

    private void OnGameCompleted(int columnCount)
    {
        Navigate(new LeaderboardView(_leaderboardService, _statsService, GoMenu, columnCount), "L.Nav.Leaderboard");
    }

    private void OnSettingsRequested()
    {
        Navigate(new SettingsView(GoMenu), "L.Nav.Settings");
    }

    private void OnLeaderboardRequested()
    {
        Navigate(new LeaderboardView(_leaderboardService, _statsService, GoMenu, 7), "L.Nav.Leaderboard");
    }

    private void OnHelpRequested()
    {
        ShowHelp(0);
    }

    private void ShowHelp(int page)
    {
        Navigate(new HelpView(GoMenu, page), "L.Nav.Help");
    }

    private void GoMenu()
    {
        _ = ShowMenuAsync();
    }

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (IsInteractive(e.OriginalSource as DependencyObject)) return;
        DragMove();
    }

    private static bool IsInteractive(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is ButtonBase or TextBoxBase or ScrollBar) return true;
            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void OnFullscreenClick(object sender, RoutedEventArgs e)
    {
        ToggleFullscreen();
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _viewModel.IsFullscreen)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
    }

    private void ToggleFullscreen()
    {
        if (!_viewModel.IsFullscreen)
        {
            _previousState = WindowState;
            WindowState = WindowState.Normal;
            Topmost = true;
            WindowState = WindowState.Maximized;
            _viewModel.SetFullscreen(true);
            return;
        }

        Topmost = false;
        WindowState = WindowState.Normal;
        WindowState = _previousState;
        _viewModel.SetFullscreen(false);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
