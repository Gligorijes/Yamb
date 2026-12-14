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
using Yamb.Presentation.Wpf.Views;

namespace Yamb.Presentation.Wpf;

public partial class MainWindow : Window
{
    private const string KofiUrl = "https://ko-fi.com/gligorijes";

    private readonly IGameService _gameService;
    private readonly ILeaderboardService _leaderboardService;
    private readonly IBotAdvisor _botAdvisor;
    private readonly GameRuleset _rules;
    private bool _started;
    private bool _isFullscreen;
    private string _breadcrumbKey = "L.Nav.Menu";
    private WindowState _previousState = WindowState.Normal;
    private string? _updateReleaseUrl;
    private UpdateCheckResult? _pendingUpdateResult;

    public MainWindow(
        IGameService gameService,
        ILeaderboardService leaderboardService,
        IBotAdvisor botAdvisor,
        GameRuleset rules)
    {
        InitializeComponent();
        _gameService = gameService;
        _leaderboardService = leaderboardService;
        _botAdvisor = botAdvisor;
        _rules = rules;
        Localization.LanguageChanged += OnLanguageChanged;
        Loaded += OnWindowLoaded;
        Closed += OnWindowClosed;
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        Localization.LanguageChanged -= OnLanguageChanged;
        Loaded -= OnWindowLoaded;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        BreadcrumbText.Text = Localization.Text(_breadcrumbKey);
        FullscreenButton.ToolTip = Localization.Text(
            _isFullscreen ? "L.Main.ExitFullscreen" : "L.Main.Fullscreen");
        RefreshUpdateButtonText();
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        UiAnimations.FadeIn(this);
        if (_started) return;
        _started = true;
        await ShowMenuAsync();
        _ = CheckForUpdatesInBackgroundAsync();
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
            Close);
        Navigate(view, "L.Nav.Menu");
    }

    private void Navigate(FrameworkElement view, string breadcrumbKey)
    {
        _breadcrumbKey = breadcrumbKey;
        BreadcrumbText.Text = Localization.Text(breadcrumbKey);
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
            "L.Nav.Settings" => NavSettings,
            "L.Nav.Help" => NavHelp,
            _ => null
        };

        foreach (var button in new[] { NavHome, NavNewGame, NavSaved, NavLeaderboard, NavSettings, NavHelp })
            button.Tag = ReferenceEquals(button, active) ? "active" : null;
    }

    private void OnNavHomeClick(object sender, RoutedEventArgs e) => GoMenu();

    private void OnNavNewGameClick(object sender, RoutedEventArgs e) => OnNewGameRequested();

    private void OnNavSavedClick(object sender, RoutedEventArgs e) => OnResumeRequested();

    private void OnNavLeaderboardClick(object sender, RoutedEventArgs e) => OnLeaderboardRequested();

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

    private async Task CheckForUpdatesInBackgroundAsync()
    {
        try
        {
            // Show a cached result immediately so the button appears even offline.
            if (!string.IsNullOrWhiteSpace(WpfSettings.LatestAvailableVersion)
                && UpdateChecker.IsNewer(WpfSettings.LatestAvailableVersion, BuildInfo.Version))
            {
                _updateReleaseUrl = WpfSettings.LatestReleaseUrl;
                ShowUpdateAvailable(WpfSettings.LatestAvailableVersion);
            }

            var lastCheck = WpfSettings.LastUpdateCheckUtc;
            if (lastCheck.HasValue && DateTime.UtcNow - lastCheck.Value < TimeSpan.FromHours(6))
                return;

            var result = await UpdateChecker.CheckAsync();
            WpfSettings.LastUpdateCheckUtc = DateTime.UtcNow;

            if (result.Status == UpdateCheckStatus.Available && !string.IsNullOrWhiteSpace(result.LatestVersion))
            {
                string? bestUrl = result.ReleaseUrl ?? result.DownloadUrl;
                WpfSettings.LatestAvailableVersion = result.LatestVersion;
                WpfSettings.LatestReleaseUrl = bestUrl;
                WpfSettings.Save();
                _updateReleaseUrl = bestUrl;
                _pendingUpdateResult = result;
                ShowUpdateAvailable(result.LatestVersion);
                return;
            }

            if (result.Status == UpdateCheckStatus.UpToDate)
            {
                WpfSettings.LatestAvailableVersion = null;
                WpfSettings.LatestReleaseUrl = null;
                WpfSettings.Save();
                HideUpdateButton();
            }
            // On failure keep cached state (might just be offline).
        }
        catch
        {
            // Update check is optional and must never affect app startup.
        }
    }

    private void HideUpdateButton()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(HideUpdateButton);
            return;
        }

        UpdateButton.Visibility = Visibility.Collapsed;
        UpdateButton.ToolTip = null;
        UpdateButtonText.Text = Localization.Text("L.Update.Button");
    }

    private void ShowUpdateAvailable(string latestVersion)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => ShowUpdateAvailable(latestVersion));
            return;
        }

        UpdateButton.Visibility = Visibility.Visible;
        UpdateButton.ToolTip = Localization.Format("L.Update.AvailableTooltip", latestVersion);
        UpdateButtonText.Text = Localization.Format("L.Update.ButtonWithVersion", latestVersion);
    }

    private void RefreshUpdateButtonText()
    {
        if (UpdateButton.Visibility != Visibility.Visible) return;
        string version = WpfSettings.LatestAvailableVersion ?? string.Empty;
        if (string.IsNullOrWhiteSpace(version))
        {
            UpdateButtonText.Text = Localization.Text("L.Update.Button");
            UpdateButton.ToolTip = Localization.Text("L.Update.Button");
            return;
        }

        UpdateButton.ToolTip = Localization.Format("L.Update.AvailableTooltip", version);
        UpdateButtonText.Text = Localization.Format("L.Update.ButtonWithVersion", version);
    }

    private async void OnUpdateButtonClick(object sender, RoutedEventArgs e)
    {
        string fallbackUrl = _updateReleaseUrl
            ?? WpfSettings.LatestReleaseUrl
            ?? "https://github.com/Gligorijes/Yamb/releases/latest";

        UpdateButton.IsEnabled = false;
        try
        {
            var result = _pendingUpdateResult;
            if (result is null || !string.Equals(result.LatestVersion, WpfSettings.LatestAvailableVersion, StringComparison.Ordinal))
            {
                UpdateButtonText.Text = Localization.Text("L.Help.CheckingUpdates");
                result = await UpdateChecker.CheckAsync();
            }

            if (UpdateInstaller.CanAutoInstall(result))
            {
                _pendingUpdateResult = result;
                UpdateButtonText.Text = Localization.Format("L.Help.DownloadingUpdate", 0);
                var progress = new Progress<double>(value =>
                {
                    UpdateButtonText.Text = Localization.Format(
                        "L.Help.DownloadingUpdate",
                        (int)Math.Round(Math.Clamp(value, 0, 1) * 100));
                });
                string installer = await UpdateInstaller.DownloadUpdateAsync(result, progress);
                UpdateButtonText.Text = Localization.Text("L.Help.UpdateDownloaded");
                var confirm = MessageBox.Show(
                    this,
                    Localization.Format("L.Help.UpdateReadyConfirm", result.LatestVersion ?? ""),
                    Localization.Text("L.Help.UpdateReadyTitle"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (confirm == MessageBoxResult.Yes)
                {
                    UpdateInstaller.StartInstallerAndShutdown(
                        installer,
                        () => System.Windows.Application.Current.Shutdown());
                    return;
                }

                return;
            }

            string url = result.DownloadUrl ?? result.ReleaseUrl ?? fallbackUrl;
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or System.IO.IOException
            or System.IO.InvalidDataException or InvalidOperationException or UnauthorizedAccessException
            or TaskCanceledException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(
                this,
                Localization.Format("L.Help.UpdateDownloadFailed", ex.Message),
                Localization.Text("L.Help.UpdateDownloadFailedTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            UpdateButton.IsEnabled = true;
            RefreshUpdateButtonText();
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
            new GameView(service, _botAdvisor, _rules, gameId, localPlayerIndex, lanSession, GoMenu, OnGameCompleted, () => ShowHelp(1)),
            "L.Nav.Game");
    }

    private void OnGameCompleted(int columnCount)
    {
        Navigate(new LeaderboardView(_leaderboardService, GoMenu, columnCount), "L.Nav.Leaderboard");
    }

    private void OnSettingsRequested()
    {
        Navigate(new SettingsView(GoMenu), "L.Nav.Settings");
    }

    private void OnLeaderboardRequested()
    {
        Navigate(new LeaderboardView(_leaderboardService, GoMenu, 7), "L.Nav.Leaderboard");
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
        else if (e.Key == Key.Escape && _isFullscreen)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
    }

    private void ToggleFullscreen()
    {
        if (!_isFullscreen)
        {
            _previousState = WindowState;
            WindowState = WindowState.Normal;
            Topmost = true;
            WindowState = WindowState.Maximized;
            _isFullscreen = true;
            FullscreenButton.Content = "\uE73F";
            FullscreenButton.ToolTip = Localization.Text("L.Main.ExitFullscreen");
            return;
        }

        Topmost = false;
        WindowState = WindowState.Normal;
        WindowState = _previousState;
        _isFullscreen = false;
        FullscreenButton.Content = "\uE740";
        FullscreenButton.ToolTip = Localization.Text("L.Main.Fullscreen");
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
