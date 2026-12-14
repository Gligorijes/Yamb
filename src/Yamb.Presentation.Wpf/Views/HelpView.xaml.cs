using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Yamb.Presentation.Wpf.Views;

public partial class HelpView : UserControl
{
    private readonly Action _onBack;
    private readonly List<Button> _tabs = new();
    private int _page;
    private string _query = "";
    private UpdateCheckResult? _updateResult;
    private string? _releaseUrl;

    public HelpView(Action onBack, int initialPage = 0)
    {
        InitializeComponent();
        _onBack = onBack;
        VersionText.Text = BuildInfo.Display;

        for (int i = 0; i < HelpText.Titles.Count; i++)
        {
            int index = i;
            var button = new Button
            {
                Content = $"{i + 1}. {HelpText.Titles[i]}",
                Style = (Style)FindResource("HelpTabStyle"),
                Margin = new Thickness(0, 0, 0, 6)
            };
            AutomationProperties.SetAutomationId(button, $"HelpTab{i}");
            button.Click += (_, _) => ShowPage(index);
            _tabs.Add(button);
            TabPanel.Children.Add(button);
        }

        ShowPage(Math.Clamp(initialPage, 0, HelpText.Pages.Count - 1));
    }

    private void ShowPage(int page)
    {
        _page = page;
        PageText.Text = HelpText.Pages[page];
        PageIndicator.Text = $"{page + 1}/{HelpText.Pages.Count}";

        for (int i = 0; i < _tabs.Count; i++)
        {
            _tabs[i].Tag = i == page ? "active" : null;
        }

        PageScroll.ScrollToTop();
        UiAnimations.SlideIn(PageText);
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (_tabs.Count == 0) return;

        _query = SearchBox.Text.Trim();
        var matches = new List<int>();

        for (int i = 0; i < _tabs.Count; i++)
        {
            bool match = _query.Length == 0 ||
                HelpText.Titles[i].Contains(_query, StringComparison.CurrentCultureIgnoreCase) ||
                HelpText.Pages[i].Contains(_query, StringComparison.CurrentCultureIgnoreCase);
            _tabs[i].Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            if (match) matches.Add(i);
        }

        NoResultsText.Visibility = _query.Length > 0 && matches.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (_query.Length > 0 && matches.Count > 0 && !matches.Contains(_page))
        {
            ShowPage(matches[0]);
        }
    }

    private void OnPrevClick(object sender, RoutedEventArgs e)
    {
        int page = _page - 1;
        if (page < 0) page = HelpText.Pages.Count - 1;
        ShowPage(page);
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        int page = _page + 1;
        if (page >= HelpText.Pages.Count) page = 0;
        ShowPage(page);
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        OpenUpdateButton.Visibility = Visibility.Collapsed;
        UpdateStatusText.Visibility = Visibility.Visible;
        UpdateStatusText.Foreground = (Brush)FindResource("MutedTextBrush");
        UpdateStatusText.Text = Localization.Text("L.Help.CheckingUpdates");

        var result = new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, null, null);
        try
        {
            result = await UpdateChecker.CheckAsync();
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }

        switch (result.Status)
        {
            case UpdateCheckStatus.Available:
                UpdateStatusText.Foreground = (Brush)FindResource("AccentBrush");
                UpdateStatusText.Text = Localization.Format("L.Help.UpdateAvailable", result.LatestVersion ?? "");
                _updateResult = result;
                _releaseUrl = result.DownloadUrl ?? result.ReleaseUrl;
                bool autoInstall = UpdateInstaller.CanAutoInstall(result);
                OpenUpdateButton.SetResourceReference(
                    ContentControl.ContentProperty,
                    autoInstall ? "L.Help.InstallUpdate" : "L.Help.OpenUpdate");
                OpenUpdateButton.Visibility = string.IsNullOrWhiteSpace(_releaseUrl)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
                break;
            case UpdateCheckStatus.UpToDate:
                UpdateStatusText.Text = Localization.Text("L.Help.UpdateUpToDate");
                break;
            default:
                UpdateStatusText.Foreground = (Brush)FindResource("DangerBrush");
                UpdateStatusText.Text = Localization.Text("L.Help.UpdateFailed");
                break;
        }
    }

    private async void OnOpenUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_updateResult is { } result && UpdateInstaller.CanAutoInstall(result))
        {
            await DownloadAndInstallAsync(result);
            return;
        }

        OpenInBrowser(_releaseUrl);
    }

    private async Task DownloadAndInstallAsync(UpdateCheckResult result)
    {
        CheckUpdatesButton.IsEnabled = false;
        OpenUpdateButton.IsEnabled = false;
        UpdateStatusText.Visibility = Visibility.Visible;
        UpdateStatusText.Foreground = (Brush)FindResource("MutedTextBrush");
        UpdateStatusText.Text = Localization.Format("L.Help.DownloadingUpdate", 0);
        var progress = new Progress<double>(value =>
        {
            UpdateStatusText.Text = Localization.Format(
                "L.Help.DownloadingUpdate",
                (int)Math.Round(Math.Clamp(value, 0, 1) * 100));
        });

        try
        {
            string installer = await UpdateInstaller.DownloadUpdateAsync(result, progress);
            UpdateStatusText.Foreground = (Brush)FindResource("AccentBrush");
            UpdateStatusText.Text = Localization.Text("L.Help.UpdateDownloaded");

            var confirm = MessageBox.Show(
                Window.GetWindow(this),
                Localization.Format("L.Help.UpdateReadyConfirm", result.LatestVersion ?? ""),
                Localization.Text("L.Help.UpdateReadyTitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm == MessageBoxResult.Yes)
            {
                UpdateInstaller.StartInstallerAndShutdown(
                    installer,
                    () => System.Windows.Application.Current.Shutdown());
            }
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or System.IO.IOException
            or System.IO.InvalidDataException or InvalidOperationException or UnauthorizedAccessException
            or TaskCanceledException or System.ComponentModel.Win32Exception)
        {
            UpdateStatusText.Foreground = (Brush)FindResource("DangerBrush");
            UpdateStatusText.Text = Localization.Text("L.Help.UpdateFailed");
            MessageBox.Show(
                Window.GetWindow(this),
                Localization.Format("L.Help.UpdateDownloadFailed", ex.Message),
                Localization.Text("L.Help.UpdateDownloadFailedTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
            OpenUpdateButton.IsEnabled = true;
        }
    }

    private void OpenInBrowser(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(
                Window.GetWindow(this),
                Localization.Format("L.Help.UpdateError", url),
                Localization.Text("L.Help.UpdateErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        _onBack();
    }
}
