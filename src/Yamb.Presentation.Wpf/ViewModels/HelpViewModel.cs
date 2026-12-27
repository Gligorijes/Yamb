using System.IO;
using System.Net.Http;
using Yamb.Presentation.Wpf;

namespace Yamb.Presentation.Wpf.ViewModels;

public enum UpdateStatusKind
{
    Muted,
    Accent,
    Danger
}

public sealed record UpdateDownloadOutcome(
    bool Success,
    string? InstallerPath,
    string? ErrorMessage);

public sealed class HelpViewModel : ObservableObject
{
    private readonly UpdateService _updateService;
    private readonly Func<UpdateCheckResult, IProgress<double>?, Task<string>> _downloadUpdate;
    private readonly bool[] _visiblePages;

    private int _currentPage;
    private string _searchQuery = string.Empty;
    private bool _noResults;
    private UpdateCheckResult? _updateResult;
    private string? _updateStatusText;
    private UpdateStatusKind _updateStatusKind = UpdateStatusKind.Muted;
    private bool _updateButtonVisible;
    private string _updateButtonContentKey = "L.Help.OpenUpdate";
    private bool _isCheckingUpdates;
    private bool _isDownloading;

    public HelpViewModel(
        int initialPage = 0,
        UpdateService? updateService = null,
        Func<UpdateCheckResult, IProgress<double>?, Task<string>>? downloadUpdate = null)
    {
        _updateService = updateService ?? UpdateService.Shared;
        _downloadUpdate = downloadUpdate ?? ((result, progress) =>
            UpdateInstaller.DownloadUpdateAsync(result, progress));
        _visiblePages = new bool[HelpText.Pages.Count];
        Array.Fill(_visiblePages, true);
        _currentPage = Math.Clamp(initialPage, 0, Math.Max(0, HelpText.Pages.Count - 1));
    }

    public IReadOnlyList<string> Titles => HelpText.Titles;
    public IReadOnlyList<string> Pages => HelpText.Pages;
    public int PageCount => HelpText.Pages.Count;
    public int CurrentPage => _currentPage;
    public string CurrentPageText => Pages.Count == 0 ? string.Empty : Pages[_currentPage];
    public string PageIndicatorText => $"{_currentPage + 1}/{PageCount}";
    public string SearchQuery => _searchQuery;
    public bool NoResults => _noResults;

    public UpdateCheckResult? UpdateResult => _updateResult;
    public string? UpdateStatusText => _updateStatusText;
    public UpdateStatusKind UpdateStatusKind => _updateStatusKind;
    public bool HasUpdateStatus => !string.IsNullOrWhiteSpace(_updateStatusText);
    public bool UpdateButtonVisible => _updateButtonVisible;
    public string UpdateButtonContentKey => _updateButtonContentKey;
    public bool CanAutoInstall => _updateResult is not null && UpdateInstaller.CanAutoInstall(_updateResult);
    public string? TargetUrl => _updateResult?.DownloadUrl ?? _updateResult?.ReleaseUrl;
    public bool IsCheckingUpdates => _isCheckingUpdates;
    public bool IsDownloading => _isDownloading;
    public bool CanCheckUpdates => !_isCheckingUpdates && !_isDownloading;
    public bool CanOpenUpdate => !_isCheckingUpdates && !_isDownloading;

    public bool IsTabVisible(int index) =>
        index >= 0 && index < _visiblePages.Length && _visiblePages[index];

    public bool IsTabActive(int index) => index == _currentPage;

    public void GoToPage(int page)
    {
        if (PageCount == 0) return;
        int clamped = Math.Clamp(page, 0, PageCount - 1);
        if (clamped == _currentPage) return;
        _currentPage = clamped;
        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(CurrentPageText));
        OnPropertyChanged(nameof(PageIndicatorText));
    }

    public void NextPage() => GoToPage((_currentPage + 1) % Math.Max(1, PageCount));

    public void PreviousPage() => GoToPage((_currentPage - 1 + PageCount) % Math.Max(1, PageCount));

    public void Search(string? query)
    {
        _searchQuery = (query ?? string.Empty).Trim();
        if (Titles.Count == 0) return;

        var matches = new List<int>();
        for (int i = 0; i < Titles.Count; i++)
        {
            bool match = _searchQuery.Length == 0 ||
                Titles[i].Contains(_searchQuery, StringComparison.CurrentCultureIgnoreCase) ||
                Pages[i].Contains(_searchQuery, StringComparison.CurrentCultureIgnoreCase);
            _visiblePages[i] = match;
            if (match) matches.Add(i);
        }

        _noResults = _searchQuery.Length > 0 && matches.Count == 0;
        OnPropertyChanged(nameof(SearchQuery));
        OnPropertyChanged(nameof(NoResults));

        if (_searchQuery.Length > 0 && matches.Count > 0 && !matches.Contains(_currentPage))
            GoToPage(matches[0]);
    }

    public async Task CheckUpdatesAsync()
    {
        if (!CanCheckUpdates) return;
        _isCheckingUpdates = true;
        _updateButtonVisible = false;
        _updateStatusKind = UpdateStatusKind.Muted;
        _updateStatusText = Localization.Text("L.Help.CheckingUpdates");
        NotifyUpdateState();

        UpdateCheckResult result;
        try
        {
            result = await _updateService.CheckNowAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            result = new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, null, ex.Message);
        }
        finally
        {
            _isCheckingUpdates = false;
        }

        _updateResult = result;
        switch (result.Status)
        {
            case UpdateCheckStatus.Available:
                _updateStatusKind = UpdateStatusKind.Accent;
                _updateStatusText = Localization.Format("L.Help.UpdateAvailable", result.LatestVersion ?? "");
                _updateButtonVisible = !string.IsNullOrWhiteSpace(result.DownloadUrl ?? result.ReleaseUrl);
                _updateButtonContentKey = UpdateInstaller.CanAutoInstall(result)
                    ? "L.Help.InstallUpdate"
                    : "L.Help.OpenUpdate";
                break;
            case UpdateCheckStatus.UpToDate:
                _updateStatusKind = UpdateStatusKind.Muted;
                _updateStatusText = Localization.Text("L.Help.UpdateUpToDate");
                _updateButtonVisible = false;
                break;
            default:
                _updateStatusKind = UpdateStatusKind.Danger;
                _updateStatusText = Localization.Text("L.Help.UpdateFailed");
                _updateButtonVisible = false;
                break;
        }

        NotifyUpdateState();
    }

    public async Task<UpdateDownloadOutcome> DownloadUpdateAsync()
    {
        if (_updateResult is not { } result || !UpdateInstaller.CanAutoInstall(result))
            return new UpdateDownloadOutcome(false, null, null);

        _isDownloading = true;
        _updateStatusKind = UpdateStatusKind.Muted;
        _updateStatusText = Localization.Format("L.Help.DownloadingUpdate", 0);
        NotifyUpdateState();

        var progress = new Progress<double>(value =>
        {
            _updateStatusText = Localization.Format(
                "L.Help.DownloadingUpdate",
                (int)Math.Round(Math.Clamp(value, 0, 1) * 100));
            OnPropertyChanged(nameof(UpdateStatusText));
        });

        try
        {
            string installer = await _downloadUpdate(result, progress);
            _updateStatusKind = UpdateStatusKind.Accent;
            _updateStatusText = Localization.Text("L.Help.UpdateDownloaded");
            return new UpdateDownloadOutcome(true, installer, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or InvalidDataException or InvalidOperationException or UnauthorizedAccessException
            or TaskCanceledException or System.ComponentModel.Win32Exception)
        {
            _updateStatusKind = UpdateStatusKind.Danger;
            _updateStatusText = Localization.Text("L.Help.UpdateFailed");
            return new UpdateDownloadOutcome(false, null, ex.Message);
        }
        finally
        {
            _isDownloading = false;
            NotifyUpdateState();
        }
    }

    private void NotifyUpdateState()
    {
        OnPropertyChanged(nameof(UpdateResult));
        OnPropertyChanged(nameof(UpdateStatusText));
        OnPropertyChanged(nameof(HasUpdateStatus));
        OnPropertyChanged(nameof(UpdateStatusKind));
        OnPropertyChanged(nameof(UpdateButtonVisible));
        OnPropertyChanged(nameof(UpdateButtonContentKey));
        OnPropertyChanged(nameof(CanAutoInstall));
        OnPropertyChanged(nameof(TargetUrl));
        OnPropertyChanged(nameof(IsCheckingUpdates));
        OnPropertyChanged(nameof(IsDownloading));
        OnPropertyChanged(nameof(CanCheckUpdates));
        OnPropertyChanged(nameof(CanOpenUpdate));
    }
}
