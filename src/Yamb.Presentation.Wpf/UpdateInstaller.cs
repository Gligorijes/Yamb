using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace Yamb.Presentation.Wpf;

/// <summary>
/// Downloads the release installer from the official GitHub release feed,
/// verifies the SHA-256 digest, and hands control to the installer which waits
/// for this process and restarts Yamb (--restart).
/// </summary>
public static class UpdateInstaller
{
    private const int MaxRedirects = 5;

    private static readonly HttpClient Client = CreateClient();

    public static string UpdateDirectory => Path.Combine(WpfSettings.DataDirectory, "updates");

    public static string InstallerPath => Path.Combine(UpdateDirectory, "YambSetup.exe");

    public static bool CanAutoInstall(UpdateCheckResult result) =>
        result.Status == UpdateCheckStatus.Available &&
        IsTrustedDownloadUrl(result.DownloadUrl) &&
        result.DownloadUrl!.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        ParseSha256Digest(result.Digest) is not null;

    public static bool IsTrustedDownloadUrl(string? url) => UpdateSecurity.IsAllowedDownloadUrl(url);

    public static string? ParseSha256Digest(string? digest) =>
        UpdateSecurity.TryNormalizeDigest(digest, out string normalized)
            ? normalized["sha256:".Length..]
            : null;

    public static Task<string> DownloadUpdateAsync(
        UpdateCheckResult result,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default) =>
        DownloadUpdateAsync(result, progress, cancellationToken, Client);

    internal static async Task<string> DownloadUpdateAsync(
        UpdateCheckResult result,
        IProgress<double>? progress,
        CancellationToken cancellationToken,
        HttpClient client)
    {
        if (!CanAutoInstall(result))
            throw new InvalidOperationException("No trusted installer download is available for this release.");

        string? expectedHash = ParseSha256Digest(result.Digest);
        if (expectedHash is null)
            throw new InvalidDataException("The release asset digest is missing or invalid.");

        Directory.CreateDirectory(UpdateDirectory);
        string temporary = InstallerPath + ".download";
        try
        {
            using var response = await SendValidatedAsync(client, result.DownloadUrl!, cancellationToken);
            response.EnsureSuccessStatusCode();
            if (!UpdateSecurity.IsAllowedDownloadUri(response.RequestMessage?.RequestUri))
                throw new InvalidOperationException("The download redirected to an untrusted host.");

            long? declared = response.Content.Headers.ContentLength;
            if (declared > UpdateSecurity.MaxDownloadBytes)
                throw new InvalidDataException("The installer download exceeds the allowed size limit.");

            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var output = new FileStream(
                temporary,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true))
            {
                byte[] buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    received += read;
                    if (received > UpdateSecurity.MaxDownloadBytes)
                        throw new InvalidDataException("The installer download exceeds the allowed size limit.");

                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    hash.AppendData(buffer, 0, read);
                    if (declared is > 0)
                        progress?.Report(Math.Clamp((double)received / declared.Value, 0, 1));
                }

                await output.FlushAsync(cancellationToken);
            }

            string actualHash = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (!string.Equals(actualHash, expectedHash, StringComparison.Ordinal))
                throw new InvalidDataException("The downloaded installer checksum does not match the release digest.");

            File.Move(temporary, InstallerPath, overwrite: true);
            progress?.Report(1);
            return InstallerPath;
        }
        catch
        {
            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch
            {
                // Best effort cleanup.
            }
            throw;
        }
    }

    /// <summary>
    /// Follows redirects manually so every hop is validated before any request
    /// is sent to it; automatic redirects would already contact a disallowed host.
    /// </summary>
    private static async Task<HttpResponseMessage> SendValidatedAsync(
        HttpClient client,
        string url,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? current) || !UpdateSecurity.IsAllowedDownloadUri(current))
            throw new InvalidOperationException("The download URL is not an HTTPS URL on a trusted GitHub host.");

        for (int hop = 0; hop <= MaxRedirects; hop++)
        {
            var response = await client.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            int code = (int)response.StatusCode;
            if (code is not (301 or 302 or 303 or 307 or 308))
                return response;

            Uri? location = response.Headers.Location;
            if (location is null)
                return response;

            Uri next = location.IsAbsoluteUri ? location : new Uri(current, location);
            if (!UpdateSecurity.IsAllowedDownloadUri(next))
            {
                response.Dispose();
                throw new InvalidOperationException("The download redirected to an untrusted host.");
            }

            response.Dispose();
            if (hop == MaxRedirects)
                throw new InvalidOperationException("Too many redirects while downloading the update.");
            current = next;
        }

        throw new InvalidOperationException("Too many redirects while downloading the update.");
    }

    public static void StartInstallerAndShutdown(string installerPath, Action shutdown)
    {
        if (!File.Exists(installerPath))
            throw new FileNotFoundException("The downloaded installer was not found.", installerPath);

        var startInfo = new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = $"--silent --wait-pid {Environment.ProcessId} --restart",
            UseShellExecute = true
        };
        Process.Start(startInfo);
        shutdown();
    }

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Yamb/{BuildInfo.Version}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/octet-stream");
        return client;
    }
}
