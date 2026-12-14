using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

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
    string? AssetDigest = null);

/// <summary>
/// Optional, read-only version check against the public GitHub release feed.
/// It runs only when the player asks for it and sends no game data.
/// </summary>
public static class UpdateChecker
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/Gligorijes/Yamb/releases/latest";

    private static readonly HttpClient Client = CreateClient();

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await Client.GetAsync(LatestReleaseUrl, cancellationToken);
            response.EnsureSuccessStatusCode();

            var release = await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellationToken);
            if (string.IsNullOrWhiteSpace(release?.TagName))
                return new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, null, "empty release");

            string latest = release.TagName.TrimStart('v', 'V').Trim();
            var installerAsset = release.Assets?
                .FirstOrDefault(a => string.Equals(a.Name, "YambSetup.exe", StringComparison.OrdinalIgnoreCase));
            string? downloadUrl = installerAsset?.BrowserDownloadUrl;
            string? digest = installerAsset?.Digest;
            downloadUrl ??= release.HtmlUrl;

            return IsNewer(latest, BuildInfo.Version)
                ? new UpdateCheckResult(UpdateCheckStatus.Available, latest, release.HtmlUrl, downloadUrl, null, digest)
                : new UpdateCheckResult(UpdateCheckStatus.UpToDate, latest, release.HtmlUrl, downloadUrl, null, digest);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException or InvalidOperationException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, null, ex.Message);
        }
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
