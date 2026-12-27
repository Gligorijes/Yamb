namespace Yamb.Presentation.Wpf;

/// <summary>
/// Single place that runs update checks, caches the result in settings and
/// decides which cached release data is still trustworthy. Both the title-bar
/// updater and the Help page use this service.
/// </summary>
public sealed class UpdateService
{
    public static readonly TimeSpan DefaultCacheDuration = TimeSpan.FromHours(6);

    public static UpdateService Shared { get; } = new();

    private readonly Func<CancellationToken, Task<UpdateCheckResult>> _check;
    private readonly TimeSpan _cacheDuration;

    public UpdateService(
        Func<CancellationToken, Task<UpdateCheckResult>>? check = null,
        TimeSpan? cacheDuration = null)
    {
        _check = check ?? UpdateChecker.CheckAsync;
        _cacheDuration = cacheDuration ?? DefaultCacheDuration;
    }

    /// <summary>
    /// Returns the cached update if it is still newer than the running build and
    /// its URLs/digest survive validation. Invalid cached values are ignored.
    /// </summary>
    public UpdateCheckResult? GetCachedUpdate()
    {
        string? version = WpfSettings.LatestAvailableVersion;
        if (string.IsNullOrWhiteSpace(version) || !UpdateChecker.IsNewer(version, BuildInfo.Version))
            return null;

        string? releaseUrl = UpdateSecurity.IsAllowedReleaseUrl(WpfSettings.LatestReleaseUrl)
            ? WpfSettings.LatestReleaseUrl!.Trim()
            : null;
        string? downloadUrl = UpdateSecurity.IsAllowedDownloadUrl(WpfSettings.LatestDownloadUrl)
            ? WpfSettings.LatestDownloadUrl!.Trim()
            : null;
        if (releaseUrl is null && downloadUrl is null)
            return null;

        string? digest = UpdateSecurity.TryNormalizeDigest(WpfSettings.LatestDigest, out string normalized)
            ? normalized
            : null;

        return new UpdateCheckResult(
            UpdateCheckStatus.Available,
            version.Trim(),
            releaseUrl ?? downloadUrl,
            downloadUrl,
            null,
            digest);
    }

    /// <summary>
    /// Used on startup when automatic checks are enabled. Cached results stay
    /// visible immediately; the network is contacted only when the cache is
    /// stale. A failed check keeps the previous cache for the next launch.
    /// </summary>
    public async Task<UpdateCheckResult?> RunBackgroundCheckAsync(CancellationToken cancellationToken = default)
    {
        var cached = GetCachedUpdate();
        if (IsCacheFresh() && cached is not null)
            return cached;
        if (IsCacheFresh())
            return null;

        var result = await _check(cancellationToken);
        Apply(result);
        return result.Status == UpdateCheckStatus.Failed && cached is not null ? cached : result;
    }

    /// <summary>
    /// Explicit "check now" from Help. Always contacts the server and updates
    /// the cached result, clearing it when the app is already up to date.
    /// </summary>
    public async Task<UpdateCheckResult> CheckNowAsync(CancellationToken cancellationToken = default)
    {
        var result = await _check(cancellationToken);
        Apply(result);
        return result;
    }

    private bool IsCacheFresh()
    {
        var last = WpfSettings.LastUpdateCheckUtc;
        return last.HasValue && DateTime.UtcNow - last.Value < _cacheDuration;
    }

    private static void Apply(UpdateCheckResult result)
    {
        switch (result.Status)
        {
            case UpdateCheckStatus.Available when !string.IsNullOrWhiteSpace(result.LatestVersion):
                {
                    string version = result.LatestVersion.Trim();
                    string? releaseUrl = UpdateSecurity.IsAllowedReleaseUrl(result.ReleaseUrl)
                        ? result.ReleaseUrl!.Trim()
                        : null;
                    string? downloadUrl = UpdateSecurity.IsAllowedDownloadUrl(result.DownloadUrl)
                        ? result.DownloadUrl!.Trim()
                        : null;
                    string? digest = UpdateSecurity.TryNormalizeDigest(result.Digest, out string normalized)
                        ? normalized
                        : null;

                    WpfSettings.LastUpdateCheckUtc = DateTime.UtcNow;
                    if (UpdateChecker.IsNewer(version, BuildInfo.Version) && (releaseUrl is not null || downloadUrl is not null))
                    {
                        WpfSettings.LatestAvailableVersion = version;
                        WpfSettings.LatestReleaseUrl = releaseUrl ?? downloadUrl;
                        WpfSettings.LatestDownloadUrl = downloadUrl;
                        WpfSettings.LatestDigest = digest;
                    }
                    else
                    {
                        ClearCachedRelease();
                    }

                    WpfSettings.Save();
                    break;
                }

            case UpdateCheckStatus.UpToDate:
                WpfSettings.LastUpdateCheckUtc = DateTime.UtcNow;
                ClearCachedRelease();
                WpfSettings.Save();
                break;

                // Failed checks keep the previous cache and let the next launch retry.
        }
    }

    private static void ClearCachedRelease()
    {
        WpfSettings.LatestAvailableVersion = null;
        WpfSettings.LatestReleaseUrl = null;
        WpfSettings.LatestDownloadUrl = null;
        WpfSettings.LatestDigest = null;
    }
}
