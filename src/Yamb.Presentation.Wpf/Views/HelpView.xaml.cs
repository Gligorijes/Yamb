using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Views;

public partial class HelpView : UserControl
{
    private readonly Action _onBack;
    private readonly List<Button> _tabs = new();
    private readonly HelpViewModel _viewModel;
    private int _renderedPage = -1;

    public HelpView(Action onBack, int initialPage = 0)
    {
        InitializeComponent();
        _onBack = onBack;
        _viewModel = new HelpViewModel(initialPage);
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        VersionText.Text = BuildInfo.Display;

        for (int i = 0; i < _viewModel.Titles.Count; i++)
        {
            int index = i;
            var button = new Button
            {
                Content = $"{i + 1}. {_viewModel.Titles[i]}",
                Style = (Style)FindResource("HelpTabStyle"),
                Margin = new Thickness(0, 0, 0, 6)
            };
            AutomationProperties.SetAutomationId(button, $"HelpTab{i}");
            button.Click += (_, _) => _viewModel.GoToPage(index);
            _tabs.Add(button);
            TabPanel.Children.Add(button);
        }

        Unloaded += OnUnloaded;
        RefreshAll();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        Unloaded -= OnUnloaded;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e) => RefreshAll();

    private void RefreshAll()
    {
        bool pageChanged = _renderedPage != _viewModel.CurrentPage;
        _renderedPage = _viewModel.CurrentPage;

        PageText.Text = _viewModel.CurrentPageText;
        PageIndicator.Text = _viewModel.PageIndicatorText;

        for (int i = 0; i < _tabs.Count; i++)
        {
            _tabs[i].Visibility = _viewModel.IsTabVisible(i) ? Visibility.Visible : Visibility.Collapsed;
            _tabs[i].Tag = _viewModel.IsTabActive(i) ? "active" : null;
        }

        NoResultsText.Visibility = _viewModel.NoResults ? Visibility.Visible : Visibility.Collapsed;

        if (pageChanged)
        {
            PageScroll.ScrollToTop();
            UiAnimations.SlideIn(PageText);
        }

        CheckUpdatesButton.IsEnabled = _viewModel.CanCheckUpdates;
        OpenUpdateButton.IsEnabled = _viewModel.CanOpenUpdate;
        OpenUpdateButton.Visibility = _viewModel.UpdateButtonVisible ? Visibility.Visible : Visibility.Collapsed;
        OpenUpdateButton.SetResourceReference(ContentControl.ContentProperty, _viewModel.UpdateButtonContentKey);

        UpdateStatusText.Visibility = _viewModel.HasUpdateStatus ? Visibility.Visible : Visibility.Collapsed;
        UpdateStatusText.Text = _viewModel.UpdateStatusText ?? string.Empty;
        UpdateStatusText.Foreground = (Brush)FindResource(_viewModel.UpdateStatusKind switch
        {
            UpdateStatusKind.Accent => "AccentBrush",
            UpdateStatusKind.Danger => "DangerBrush",
            _ => "MutedTextBrush"
        });
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        _viewModel.Search(SearchBox.Text);
    }

    private void OnPrevClick(object sender, RoutedEventArgs e) => _viewModel.PreviousPage();

    private void OnNextClick(object sender, RoutedEventArgs e) => _viewModel.NextPage();

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        await _viewModel.CheckUpdatesAsync();
    }

    private async void OnOpenUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.CanAutoInstall)
        {
            var outcome = await _viewModel.DownloadUpdateAsync();
            if (!outcome.Success)
            {
                if (!string.IsNullOrWhiteSpace(outcome.ErrorMessage))
                {
                    MessageBox.Show(
                        Window.GetWindow(this),
                        Localization.Format("L.Help.UpdateDownloadFailed", outcome.ErrorMessage),
                        Localization.Text("L.Help.UpdateDownloadFailedTitle"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
                return;
            }

            var confirm = MessageBox.Show(
                Window.GetWindow(this),
                Localization.Format("L.Help.UpdateReadyConfirm", _viewModel.UpdateResult?.LatestVersion ?? ""),
                Localization.Text("L.Help.UpdateReadyTitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm == MessageBoxResult.Yes && outcome.InstallerPath is not null)
            {
                UpdateInstaller.StartInstallerAndShutdown(
                    outcome.InstallerPath,
                    () => System.Windows.Application.Current.Shutdown());
            }
            return;
        }

        OpenInBrowser(_viewModel.TargetUrl);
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
