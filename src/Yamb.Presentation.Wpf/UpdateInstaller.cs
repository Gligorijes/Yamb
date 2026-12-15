using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace Yamb.Presentation.Wpf;

/// <summary>
/// Downloads the release installer from the official GitHub release feed,
/// verifies the SHA-256 digest when GitHub publishes one, and hands control
/// to the installer which waits for this process and restarts Yamb.
/// </summary>
public static class UpdateInstaller
{
    private static readonly HttpClient Client = CreateClient();

    public static string UpdateDirectory => Path.Combine(WpfSettings.DataDirectory, "updates");

    public static string InstallerPath => Path.Combine(UpdateDirectory, "YambSetup.exe");

    public static bool CanAutoInstall(UpdateCheckResult result) =>
        result.Status == UpdateCheckStatus.Available &&
        IsTrustedDownloadUrl(result.DownloadUrl) &&
        result.DownloadUrl!.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    public static bool IsTrustedDownloadUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        return uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    public static string? ParseSha256Digest(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest)) return null;
        const string prefix = "sha256:";
        if (!digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        string hex = digest[prefix.Length..].Trim();
        if (hex.Length != 64 || !hex.All(Uri.IsHexDigit)) return null;
        return hex.ToLowerInvariant();
    }

    public static async Task<string> DownloadUpdateAsync(
        UpdateCheckResult result,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!CanAutoInstall(result))
            throw new InvalidOperationException("No trusted installer download is available for this release.");

        Directory.CreateDirectory(UpdateDirectory);
        string temporary = InstallerPath + ".download";
        try
        {
            using var response = await Client.GetAsync(
                result.DownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();

            long? total = response.Content.Headers.ContentLength;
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
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    hash.AppendData(buffer, 0, read);
                    received += read;
                    if (total is > 0)
                        progress?.Report(Math.Clamp((double)received / total.Value, 0, 1));
                }

                await output.FlushAsync(cancellationToken);
            }

            string actualHash = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(result.AssetDigest))
            {
                string? expected = ParseSha256Digest(result.AssetDigest);
                if (expected is null)
                    throw new InvalidDataException("The release asset digest has an unsupported format.");
                if (!string.Equals(actualHash, expected, StringComparison.Ordinal))
                    throw new InvalidDataException("The downloaded installer checksum does not match the release digest.");
            }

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
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Yamb/{BuildInfo.Version}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/octet-stream");
        return client;
    }
}
