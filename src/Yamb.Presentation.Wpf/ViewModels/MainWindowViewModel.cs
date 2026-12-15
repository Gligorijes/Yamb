using System.IO;
using System.Net.Http;

namespace Yamb.Presentation.Wpf.ViewModels;

public sealed class MainWindowViewModel : ObservableObject
{
    private readonly Func<Task<UpdateCheckResult>> _checkUpdates;
    private readonly Func<UpdateCheckResult, IProgress<double>?, Task<string>> _downloadUpdate;
    private string _breadcrumbKey = "L.Nav.Menu";
    private bool _isFullscreen;
    private bool _updateButtonVisible;
    private string _updateButtonText = Localization.Text("L.Update.Button");
    private string? _updateButtonTooltip;
    private string? _releaseUrl;
    private UpdateCheckResult? _pendingUpdate;
    private bool _isUpdateBusy;

    public MainWindowViewModel(
        Func<Task<UpdateCheckResult>>? checkUpdates = null,
        Func<UpdateCheckResult, IProgress<double>?, Task<string>>? downloadUpdate = null)
    {
        _checkUpdates = checkUpdates ?? (() => UpdateChecker.CheckAsync());
        _downloadUpdate = downloadUpdate ?? ((result, progress) =>
            UpdateInstaller.DownloadUpdateAsync(result, progress));
    }

    public string BreadcrumbKey => _breadcrumbKey;
    public string BreadcrumbText => Localization.Text(_breadcrumbKey);
    public bool IsFullscreen => _isFullscreen;
    public string FullscreenTooltipKey => _isFullscreen ? "L.Main.ExitFullscreen" : "L.Main.Fullscreen";
    public string FullscreenGlyph => _isFullscreen ? "\uE73F" : "\uE740";

    public bool UpdateButtonVisible => _updateButtonVisible;
    public string UpdateButtonText => _updateButtonText;
    public string? UpdateButtonTooltip => _updateButtonTooltip;
    public UpdateCheckResult? PendingUpdate => _pendingUpdate;
    public bool IsUpdateBusy => _isUpdateBusy;
    public string? ReleaseUrl => _releaseUrl;

    public string FallbackUrl =>
        _releaseUrl ?? _pendingUpdate?.DownloadUrl ?? _pendingUpdate?.ReleaseUrl ??
        WpfSettings.LatestReleaseUrl ?? "https://github.com/Gligorijes/Yamb/releases/latest";

    public void SetBreadcrumb(string breadcrumbKey)
    {
        if (string.Equals(_breadcrumbKey, breadcrumbKey, StringComparison.Ordinal)) return;
        _breadcrumbKey = breadcrumbKey;
        OnPropertyChanged(nameof(BreadcrumbKey));
        OnPropertyChanged(nameof(BreadcrumbText));
    }

    public void SetFullscreen(bool value)
    {
        if (_isFullscreen == value) return;
        _isFullscreen = value;
        OnPropertyChanged(nameof(IsFullscreen));
        OnPropertyChanged(nameof(FullscreenTooltipKey));
        OnPropertyChanged(nameof(FullscreenGlyph));
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(BreadcrumbText));
        OnPropertyChanged(nameof(FullscreenTooltipKey));
        OnPropertyChanged(nameof(UpdateButtonText));
        OnPropertyChanged(nameof(UpdateButtonTooltip));
    }

    public void ApplyCachedUpdate()
    {
        if (!string.IsNullOrWhiteSpace(WpfSettings.LatestAvailableVersion) &&
            UpdateChecker.IsNewer(WpfSettings.LatestAvailableVersion, BuildInfo.Version))
        {
            ShowUpdateAvailable(WpfSettings.LatestAvailableVersion, WpfSettings.LatestReleaseUrl, null);
        }
    }

    public void ShowUpdateAvailable(string latestVersion, string? releaseUrl = null, UpdateCheckResult? pending = null)
    {
        _releaseUrl = releaseUrl ?? pending?.ReleaseUrl ?? pending?.DownloadUrl;
        _pendingUpdate = pending;
        _updateButtonVisible = true;
        _updateButtonTooltip = Localization.Format("L.Update.AvailableTooltip", latestVersion);
        _updateButtonText = Localization.Format("L.Update.ButtonWithVersion", latestVersion);
        NotifyUpdateState();
    }

    public void HideUpdateButton()
    {
        _updateButtonVisible = false;
        _updateButtonTooltip = null;
        _updateButtonText = Localization.Text("L.Update.Button");
        _pendingUpdate = null;
        NotifyUpdateState();
    }

    public async Task CheckForUpdatesAsync()
    {
        try
        {
            // Show a cached result immediately so the button appears even offline.
            ApplyCachedUpdate();

            var lastCheck = WpfSettings.LastUpdateCheckUtc;
            if (lastCheck.HasValue && DateTime.UtcNow - lastCheck.Value < TimeSpan.FromHours(6))
                return;

            var result = await _checkUpdates();
            WpfSettings.LastUpdateCheckUtc = DateTime.UtcNow;

            if (result.Status == UpdateCheckStatus.Available && !string.IsNullOrWhiteSpace(result.LatestVersion))
            {
                string? bestUrl = result.ReleaseUrl ?? result.DownloadUrl;
                WpfSettings.LatestAvailableVersion = result.LatestVersion;
                WpfSettings.LatestReleaseUrl = bestUrl;
                WpfSettings.Save();
                ShowUpdateAvailable(result.LatestVersion, bestUrl, result);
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

    public async Task<UpdateDownloadOutcome> DownloadLatestUpdateAsync()
    {
        if (_isUpdateBusy) return new UpdateDownloadOutcome(false, null, null);
        _isUpdateBusy = true;
        OnPropertyChanged(nameof(IsUpdateBusy));
        try
        {
            var result = _pendingUpdate;
            if (result is null ||
                !string.Equals(result.LatestVersion, WpfSettings.LatestAvailableVersion, StringComparison.Ordinal))
            {
                _updateButtonText = Localization.Text("L.Help.CheckingUpdates");
                OnPropertyChanged(nameof(UpdateButtonText));
                result = await _checkUpdates();
            }

            if (!UpdateInstaller.CanAutoInstall(result))
            {
                _releaseUrl = result.DownloadUrl ?? result.ReleaseUrl ?? _releaseUrl;
                return new UpdateDownloadOutcome(false, null, null);
            }

            _pendingUpdate = result;
            _releaseUrl = result.ReleaseUrl ?? result.DownloadUrl;
            _updateButtonText = Localization.Format("L.Help.DownloadingUpdate", 0);
            OnPropertyChanged(nameof(UpdateButtonText));

            var progress = new Progress<double>(value =>
            {
                _updateButtonText = Localization.Format(
                    "L.Help.DownloadingUpdate",
                    (int)Math.Round(Math.Clamp(value, 0, 1) * 100));
                OnPropertyChanged(nameof(UpdateButtonText));
            });

            try
            {
                string installer = await _downloadUpdate(result, progress);
                _updateButtonText = Localization.Text("L.Help.UpdateDownloaded");
                OnPropertyChanged(nameof(UpdateButtonText));
                return new UpdateDownloadOutcome(true, installer, null);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException
                or InvalidDataException or InvalidOperationException or UnauthorizedAccessException
                or TaskCanceledException or System.ComponentModel.Win32Exception)
            {
                _updateButtonText = Localization.Format("L.Update.ButtonWithVersion", result.LatestVersion ?? "");
                _updateButtonTooltip = Localization.Format("L.Update.AvailableTooltip", result.LatestVersion ?? "");
                NotifyUpdateState();
                return new UpdateDownloadOutcome(false, null, ex.Message);
            }
        }
        finally
        {
            _isUpdateBusy = false;
            OnPropertyChanged(nameof(IsUpdateBusy));
        }
    }

    private void NotifyUpdateState()
    {
        OnPropertyChanged(nameof(UpdateButtonVisible));
        OnPropertyChanged(nameof(UpdateButtonText));
        OnPropertyChanged(nameof(UpdateButtonTooltip));
        OnPropertyChanged(nameof(PendingUpdate));
        OnPropertyChanged(nameof(ReleaseUrl));
        OnPropertyChanged(nameof(FallbackUrl));
    }
}
