using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Yamb.Presentation.Wpf;

public enum UpdateCheckStatus
{
    UpToDate,
    Available,
    Failed
}

public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    string? LatestVersion,
    string? ReleaseUrl,
    string? DownloadUrl,
    string? Error,
    string? Digest = null);

/// <summary>
/// URL, host and digest rules for the update trust model. The app only talks to
/// GitHub over HTTPS and only accepts a SHA-256 digest in canonical
/// "sha256:&lt;64 hex&gt;" form.
/// </summary>
public static partial class UpdateSecurity
{
    public const long MaxDownloadBytes = 256L * 1024 * 1024;

    private static readonly HashSet<string> DownloadHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com"
    };

    private static readonly HashSet<string> ReleaseHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "github.com"
    };

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Pattern();

    public static bool IsAllowedReleaseUrl(string? url) => IsAllowed(url, ReleaseHosts);

    public static bool IsAllowedDownloadUrl(string? url) => IsAllowed(url, DownloadHosts);

    public static bool IsAllowedDownloadUri(Uri? uri) => IsAllowed(uri, DownloadHosts);

    private static bool IsAllowed(string? value, HashSet<string> hosts)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && IsAllowed(uri, hosts);
    }

    private static bool IsAllowed(Uri? uri, HashSet<string> hosts)
    {
        return uri is not null
            && uri.IsAbsoluteUri
            && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrEmpty(uri.UserInfo)
            && hosts.Contains(uri.Host);
    }

    /// <summary>
    /// Accepts only GitHub's "sha256:&lt;64 hex&gt;" form (prefix is case-insensitive)
    /// and returns the canonical "sha256:" + lowercase hex digest.
    /// </summary>
    public static bool TryNormalizeDigest(string? digest, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(digest)) return false;

        string trimmed = digest.Trim();
        const string prefix = "sha256:";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;

        string hex = trimmed[prefix.Length..].Trim().ToLowerInvariant();
        if (!Sha256Pattern().IsMatch(hex)) return false;

        normalized = prefix + hex;
        return true;
    }
}

/// <summary>
/// Optional, read-only version check against the public GitHub release feed.
/// It sends no game data and only runs when the player asks for it or enables
/// the automatic update check in Settings.
/// </summary>
public static class UpdateChecker
{
    public const string LatestReleaseUrl = "https://api.github.com/repos/Gligorijes/Yamb/releases/latest";

    private static readonly HttpClient Client = CreateClient();

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await Client.GetAsync(LatestReleaseUrl, cancellationToken);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync(cancellationToken);
            return ParseReleaseJson(json, BuildInfo.Version);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException or InvalidOperationException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, null, ex.Message);
        }
    }

    /// <summary>
    /// Parses a GitHub "latest release" payload without performing any network I/O.
    /// Untrusted URLs and malformed digests are discarded so callers can fall back
    /// to opening the verified release page instead.
    /// </summary>
    public static UpdateCheckResult ParseReleaseJson(string json, string currentVersion)
    {
        GitHubRelease? release;
        try
        {
            release = JsonSerializer.Deserialize<GitHubRelease>(json);
        }
        catch (JsonException ex)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, null, ex.Message);
        }

        if (string.IsNullOrWhiteSpace(release?.TagName))
            return new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, null, "empty release");

        string latest = release.TagName.Trim().TrimStart('v', 'V').Trim();
        if (!Version.TryParse(Normalize(latest), out _))
            return new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, null, "invalid version tag");

        var asset = release.Assets?
            .FirstOrDefault(a => string.Equals(a.Name, "YambSetup.exe", StringComparison.OrdinalIgnoreCase));
        string? releaseUrl = UpdateSecurity.IsAllowedReleaseUrl(release.HtmlUrl)
            ? release.HtmlUrl!.Trim()
            : null;
        string? downloadUrl = UpdateSecurity.IsAllowedDownloadUrl(asset?.BrowserDownloadUrl)
            ? asset!.BrowserDownloadUrl!.Trim()
            : null;
        string? digest = UpdateSecurity.TryNormalizeDigest(asset?.Digest, out string normalizedDigest)
            ? normalizedDigest
            : null;

        return IsNewer(latest, currentVersion)
            ? new UpdateCheckResult(UpdateCheckStatus.Available, latest, releaseUrl, downloadUrl, null, digest)
            : new UpdateCheckResult(UpdateCheckStatus.UpToDate, latest, releaseUrl, downloadUrl, null, digest);
    }

    public static bool IsNewer(string candidate, string current)
    {
        if (!Version.TryParse(Normalize(candidate), out var next)) return false;
        if (!Version.TryParse(Normalize(current), out var now)) return false;
        return next > now;
    }

    private static string Normalize(string value)
    {
        string trimmed = value.Trim().TrimStart('v', 'V');
        int suffix = trimmed.IndexOfAny(['-', '+']);
        return suffix >= 0 ? trimmed[..suffix] : trimmed;
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Yamb/{BuildInfo.Version}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("assets")]
        public List<GitHubAsset>? Assets { get; set; }
    }

    private sealed class GitHubAsset
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? BrowserDownloadUrl { get; set; }

        [JsonPropertyName("digest")]
        public string? Digest { get; set; }
    }
}
