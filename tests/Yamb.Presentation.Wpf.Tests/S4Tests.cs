using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Xunit;
using Yamb.Application.Models;
using Yamb.Presentation.Wpf;
using Yamb.Presentation.Wpf.ViewModels;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Yamb.Presentation.Wpf.Tests;

internal sealed class SettingsSandbox : IDisposable
{
    private readonly string? _previousOverride = WpfSettings.DataDirectoryOverride;
    private readonly string _directory;

    public SettingsSandbox()
    {
        _directory = Path.Combine(Path.GetTempPath(), "yamb-settings-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        WpfSettings.DataDirectoryOverride = _directory;
        WpfSettings.Reset();
    }

    public string SettingsPath => Path.Combine(_directory, "settings.json");

    public void Dispose()
    {
        WpfSettings.Reset();
        WpfSettings.DataDirectoryOverride = _previousOverride;
        try { Directory.Delete(_directory, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

public class UpdateCheckerParsingTests
{
    private const string Digest = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public void ParseReleaseJson_ValidRelease_ReturnsAvailableWithNormalizedDigest()
    {
        string newer = NextVersion();
        string json = ReleaseJson(
            $"v{newer}",
            "https://github.com/Gligorijes/Yamb/releases/tag/v" + newer,
            "https://github.com/Gligorijes/Yamb/releases/download/v" + newer + "/YambSetup.exe",
            "SHA256:" + Digest["sha256:".Length..].ToUpperInvariant());

        var result = UpdateChecker.ParseReleaseJson(json, BuildInfo.Version);

        result.Status.Should().Be(UpdateCheckStatus.Available);
        result.LatestVersion.Should().Be(newer);
        result.ReleaseUrl.Should().Be("https://github.com/Gligorijes/Yamb/releases/tag/v" + newer);
        result.DownloadUrl.Should().StartWith("https://github.com/");
        result.Digest.Should().Be(Digest);
        result.Error.Should().BeNull();
    }

    [Fact]
    public void ParseReleaseJson_SameOrOlderRelease_ReturnsUpToDate()
    {
        string json = ReleaseJson($"v{BuildInfo.Version}", "https://github.com/Gligorijes/Yamb/releases/latest", null, null);

        var result = UpdateChecker.ParseReleaseJson(json, BuildInfo.Version);

        result.Status.Should().Be(UpdateCheckStatus.UpToDate);
    }

    [Fact]
    public void ParseReleaseJson_DiscardsUntrustedUrlsAndBadDigest()
    {
        string newer = NextVersion();
        string json = ReleaseJson(
            $"v{newer}",
            "https://evil.example/releases",
            "http://github.com/Gligorijes/Yamb/releases/download/x/YambSetup.exe",
            "sha256:abc123");

        var result = UpdateChecker.ParseReleaseJson(json, BuildInfo.Version);

        result.Status.Should().Be(UpdateCheckStatus.Available);
        result.ReleaseUrl.Should().BeNull();
        result.DownloadUrl.Should().BeNull();
        result.Digest.Should().BeNull();
    }

    [Fact]
    public void ParseReleaseJson_DiscardsDigestWithoutRequiredPrefix()
    {
        string newer = NextVersion();
        string json = ReleaseJson(
            $"v{newer}",
            "https://github.com/Gligorijes/Yamb/releases/tag/x",
            "https://github.com/Gligorijes/Yamb/releases/download/x/YambSetup.exe",
            Digest["sha256:".Length..]);

        var result = UpdateChecker.ParseReleaseJson(json, BuildInfo.Version);

        result.DownloadUrl.Should().NotBeNull();
        result.Digest.Should().BeNull();
    }

    [Fact]
    public void ParseReleaseJson_NonHttpDownloadUrl_IsDiscarded()
    {
        string newer = NextVersion();
        string json = ReleaseJson(
            $"v{newer}",
            "https://github.com/Gligorijes/Yamb/releases/tag/x",
            "file:///C:/Windows/System32/cmd.exe",
            "sha256:" + Digest);

        var result = UpdateChecker.ParseReleaseJson(json, BuildInfo.Version);

        result.DownloadUrl.Should().BeNull();
        result.ReleaseUrl.Should().Be("https://github.com/Gligorijes/Yamb/releases/tag/x");
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"tag_name\":\"not-a-version\"}")]
    public void ParseReleaseJson_MissingOrInvalidTag_ReturnsFailed(string json)
    {
        var result = UpdateChecker.ParseReleaseJson(json, BuildInfo.Version);

        result.Status.Should().Be(UpdateCheckStatus.Failed);
    }

    [Fact]
    public void ParseReleaseJson_MalformedJson_ReturnsFailed()
    {
        var result = UpdateChecker.ParseReleaseJson("{ not json", BuildInfo.Version);

        result.Status.Should().Be(UpdateCheckStatus.Failed);
    }

    [Fact]
    public void IsNewer_PrereleaseOfHigherCoreVersion_IsNewer()
    {
        UpdateChecker.IsNewer("1.3.0-beta.1", "1.2.3").Should().BeTrue();
    }

    internal static string NextVersion()
    {
        var current = Version.Parse(BuildInfo.Version);
        return $"{current.Major}.{current.Minor}.{current.Build + 1}";
    }

    internal static string ReleaseJson(string tag, string? htmlUrl, string? downloadUrl, string? digest)
    {
        string asset = downloadUrl is null && digest is null
            ? ""
            : $$"""
              ,"assets":[{"name":"YambSetup.exe","browser_download_url":{{JsonSerializer.Serialize(downloadUrl)}},"digest":{{JsonSerializer.Serialize(digest)}}}]
              """;
        string html = htmlUrl is null ? "null" : JsonSerializer.Serialize(htmlUrl);
        return $$"""
            {"tag_name":{{JsonSerializer.Serialize(tag)}},"html_url":{{html}}{{asset}}}
            """;
    }
}

public class UpdateServiceTests
{
    private static readonly string Digest = "sha256:" + new string('a', 64);

    [Fact]
    public async Task CheckNow_CachesAvailableRelease_AndUpToDateClearsIt()
    {
        using var sandbox = new SettingsSandbox();
        string newer = UpdateCheckerParsingTests.NextVersion();
        var available = new UpdateCheckResult(
            UpdateCheckStatus.Available,
            newer,
            $"https://github.com/Gligorijes/Yamb/releases/tag/v{newer}",
            $"https://github.com/Gligorijes/Yamb/releases/download/v{newer}/YambSetup.exe",
            null,
            Digest);
        UpdateCheckResult result = available;
        var service = new UpdateService(_ => Task.FromResult(result));

        var first = await service.CheckNowAsync();
        first.Status.Should().Be(UpdateCheckStatus.Available);
        var cached = service.GetCachedUpdate();
        cached.Should().NotBeNull();
        cached!.LatestVersion.Should().Be(newer);
        cached.Digest.Should().Be(Digest);

        result = new UpdateCheckResult(UpdateCheckStatus.UpToDate, BuildInfo.Version, null, null, null);
        var second = await service.CheckNowAsync();
        second.Status.Should().Be(UpdateCheckStatus.UpToDate);
        service.GetCachedUpdate().Should().BeNull();
        WpfSettings.LatestAvailableVersion.Should().BeNull();
        WpfSettings.LatestDownloadUrl.Should().BeNull();
        WpfSettings.LatestDigest.Should().BeNull();
    }

    [Fact]
    public async Task CheckNow_FailureKeepsPreviousCacheAndCheckTimestamp()
    {
        using var sandbox = new SettingsSandbox();
        string newer = UpdateCheckerParsingTests.NextVersion();
        var available = new UpdateCheckResult(
            UpdateCheckStatus.Available,
            newer,
            $"https://github.com/Gligorijes/Yamb/releases/tag/v{newer}",
            $"https://github.com/Gligorijes/Yamb/releases/download/v{newer}/YambSetup.exe",
            null,
            "sha256:" + new string('b', 64));
        var queue = new Queue<UpdateCheckResult>(new[]
        {
            available,
            new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, null, "offline"),
            new UpdateCheckResult(UpdateCheckStatus.UpToDate, BuildInfo.Version, null, null, null)
        });
        var service = new UpdateService(_ => Task.FromResult(queue.Dequeue()));

        (await service.CheckNowAsync()).Status.Should().Be(UpdateCheckStatus.Available);
        DateTime stamp = DateTime.UtcNow.AddHours(-2);
        WpfSettings.LastUpdateCheckUtc = stamp;

        (await service.CheckNowAsync()).Status.Should().Be(UpdateCheckStatus.Failed);
        service.GetCachedUpdate().Should().NotBeNull();
        WpfSettings.LastUpdateCheckUtc.Should().Be(stamp);

        (await service.CheckNowAsync()).Status.Should().Be(UpdateCheckStatus.UpToDate);
        service.GetCachedUpdate().Should().BeNull();
        WpfSettings.LastUpdateCheckUtc.Should().BeAfter(stamp);
    }

    [Fact]
    public async Task CheckNow_RejectsUntrustedUrlsAndInvalidDigestFromFeed()
    {
        using var sandbox = new SettingsSandbox();
        string newer = UpdateCheckerParsingTests.NextVersion();
        var service = new UpdateService(_ => Task.FromResult(new UpdateCheckResult(
            UpdateCheckStatus.Available,
            newer,
            "http://evil.example/page",
            "https://evil.example/YambSetup.exe",
            null,
            "sha256:short")));

        await service.CheckNowAsync();

        service.GetCachedUpdate().Should().BeNull();
        WpfSettings.LatestAvailableVersion.Should().BeNull();
    }

    [Fact]
    public void GetCachedUpdate_RevalidatesPersistedSettings()
    {
        using var sandbox = new SettingsSandbox();
        string newer = UpdateCheckerParsingTests.NextVersion();
        var service = new UpdateService();

        WpfSettings.LatestAvailableVersion = newer;
        WpfSettings.LatestReleaseUrl = "http://github.com/Gligorijes/Yamb/releases/latest";
        WpfSettings.LatestDownloadUrl = "https://evil.example/YambSetup.exe";
        service.GetCachedUpdate().Should().BeNull();

        WpfSettings.LatestReleaseUrl = $"https://github.com/Gligorijes/Yamb/releases/tag/v{newer}";
        WpfSettings.LatestDownloadUrl = $"https://github.com/Gligorijes/Yamb/releases/download/v{newer}/YambSetup.exe";
        WpfSettings.LatestDigest = "not-a-digest";
        var cached = service.GetCachedUpdate();
        cached.Should().NotBeNull();
        cached!.Digest.Should().BeNull();
    }

    [Fact]
    public async Task RunBackgroundCheck_UsesFreshCacheAndRefreshesWhenStale()
    {
        using var sandbox = new SettingsSandbox();
        string newer = UpdateCheckerParsingTests.NextVersion();
        var available = new UpdateCheckResult(
            UpdateCheckStatus.Available,
            newer,
            $"https://github.com/Gligorijes/Yamb/releases/tag/v{newer}",
            $"https://github.com/Gligorijes/Yamb/releases/download/v{newer}/YambSetup.exe",
            null,
            "sha256:" + new string('c', 64));
        int calls = 0;
        var service = new UpdateService(_ =>
        {
            calls++;
            return Task.FromResult(available);
        }, TimeSpan.FromHours(6));

        WpfSettings.LastUpdateCheckUtc = DateTime.UtcNow;
        WpfSettings.LatestAvailableVersion = newer;
        WpfSettings.LatestReleaseUrl = available.ReleaseUrl;
        WpfSettings.LatestDownloadUrl = available.DownloadUrl;
        WpfSettings.LatestDigest = available.Digest;

        var cached = await service.RunBackgroundCheckAsync();
        cached.Should().NotBeNull();
        calls.Should().Be(0);

        WpfSettings.LastUpdateCheckUtc = DateTime.UtcNow.AddDays(-1);
        await service.RunBackgroundCheckAsync();
        calls.Should().Be(1);
    }
}

public class WpfSettingsTests
{
    [Fact]
    public void SaveAndLoad_RoundTripsExistingAndNewSettings()
    {
        using var sandbox = new SettingsSandbox();
        WpfSettings.AutoCheckForUpdates = true;
        WpfSettings.DieSize = 60;
        WpfSettings.DiceCount = 5;
        WpfSettings.Language = AppLanguage.German;
        WpfSettings.BotDifficulty = BotDifficulty.Master;
        WpfSettings.LatestDigest = "sha256:" + new string('d', 64);
        WpfSettings.Save().Should().BeTrue();

        WpfSettings.Reset();
        WpfSettings.AutoCheckForUpdates.Should().BeFalse();
        WpfSettings.BotDifficulty.Should().Be(BotDifficulty.Hard);
        WpfSettings.Load();

        WpfSettings.LastLoadStatus.Should().Be(SettingsLoadStatus.Ok);
        WpfSettings.LastError.Should().BeNull();
        WpfSettings.AutoCheckForUpdates.Should().BeTrue();
        WpfSettings.DieSize.Should().Be(60);
        WpfSettings.DiceCount.Should().Be(5);
        WpfSettings.Language.Should().Be(AppLanguage.German);
        WpfSettings.BotDifficulty.Should().Be(BotDifficulty.Master);
        WpfSettings.LatestDigest.Should().Be("sha256:" + new string('d', 64));

        using var document = JsonDocument.Parse(File.ReadAllText(sandbox.SettingsPath));
        document.RootElement.GetProperty("SchemaVersion").GetInt32().Should().Be(WpfSettings.CurrentSchemaVersion);
        document.RootElement.TryGetProperty("AnimationFps", out _).Should().BeFalse();
    }

    [Fact]
    public void Load_CorruptPrimaryWithBackup_RecoversBackupSettings()
    {
        using var sandbox = new SettingsSandbox();
        WpfSettings.DieSize = 48;
        WpfSettings.Save().Should().BeTrue();
        WpfSettings.DieSize = 66;
        WpfSettings.Save().Should().BeTrue();
        File.WriteAllText(sandbox.SettingsPath, "{ corrupt");

        WpfSettings.Reset();
        WpfSettings.Load();

        WpfSettings.LastLoadStatus.Should().Be(SettingsLoadStatus.RecoveredFromBackup);
        WpfSettings.LastError.Should().NotBeNullOrWhiteSpace();
        WpfSettings.DieSize.Should().Be(48);
        WpfSettings.AcknowledgeLoadStatus();
        WpfSettings.LastLoadStatus.Should().Be(SettingsLoadStatus.Ok);
        WpfSettings.LastError.Should().BeNull();
    }

    [Fact]
    public void Load_CorruptPrimaryWithoutBackup_ResetsToDefaults()
    {
        using var sandbox = new SettingsSandbox();
        WpfSettings.DieSize = 70;
        WpfSettings.AutoCheckForUpdates = true;
        File.WriteAllText(sandbox.SettingsPath, "not json");

        WpfSettings.Load();

        WpfSettings.LastLoadStatus.Should().Be(SettingsLoadStatus.ResetToDefaults);
        WpfSettings.LastError.Should().NotBeNullOrWhiteSpace();
        WpfSettings.DieSize.Should().Be(54);
        WpfSettings.AutoCheckForUpdates.Should().BeFalse();
    }

    [Fact]
    public void Load_LegacySettingsWithoutNewFields_UsesSafeDefaults()
    {
        using var sandbox = new SettingsSandbox();
        File.WriteAllText(sandbox.SettingsPath, """{"FaceStyle":"Roman","DieSize":999,"AnimationFps":120}""");

        WpfSettings.Load();

        WpfSettings.LastLoadStatus.Should().Be(SettingsLoadStatus.Ok);
        WpfSettings.FaceStyle.Should().Be(DiceFaceStyle.Roman);
        WpfSettings.DieSize.Should().Be(72);
        WpfSettings.AutoCheckForUpdates.Should().BeFalse();
        WpfSettings.BotDifficulty.Should().Be(BotDifficulty.Hard);
    }

    [Fact]
    public void SettingsViewModel_UpdatesAutoCheckSetting()
    {
        using var sandbox = new SettingsSandbox();
        var vm = new SettingsViewModel();
        vm.AutoCheckForUpdates.Should().BeFalse();

        vm.SetAutoCheckForUpdates(true);
        WpfSettings.AutoCheckForUpdates.Should().BeTrue();
        vm.Save().Should().BeTrue();

        WpfSettings.Reset();
        WpfSettings.Load();
        new SettingsViewModel().AutoCheckForUpdates.Should().BeTrue();
    }
}

public class UpdateInstallerDownloadTests
{
    private const string AllowedUrl = "https://github.com/Gligorijes/Yamb/releases/download/v1.2.4/YambSetup.exe";
    private static readonly string Hash = new('a', 64);

    private static UpdateCheckResult Result(string? url = AllowedUrl, string? digest = null) =>
        new(
            UpdateCheckStatus.Available,
            "9.9.9",
            "https://github.com/Gligorijes/Yamb/releases/tag/v9.9.9",
            url,
            null,
            digest ?? "sha256:" + Hash);

    [Fact]
    public async Task Download_VerifiesDigestAndWritesInstaller()
    {
        using var sandbox = new SettingsSandbox();
        byte[] payload = Encoding.UTF8.GetBytes("yamb-installer-payload");
        string digest = "sha256:" + Convert.ToHexString(SHA256.HashData(payload));
        using var client = CreateClient(new FakeHandler(_ => Ok(payload, AllowedUrl)));

        string path = await UpdateInstaller.DownloadUpdateAsync(Result(digest: digest), null, CancellationToken.None, client);

        path.Should().Be(UpdateInstaller.InstallerPath);
        File.Exists(path).Should().BeTrue();
        (await File.ReadAllBytesAsync(path)).Should().Equal(payload);
    }

    [Fact]
    public async Task Download_WrongDigest_ThrowsAndDeletesPartialFile()
    {
        using var sandbox = new SettingsSandbox();
        byte[] payload = Encoding.UTF8.GetBytes("tampered");
        using var client = CreateClient(new FakeHandler(_ => Ok(payload, AllowedUrl)));

        var act = () => UpdateInstaller.DownloadUpdateAsync(Result(), null, CancellationToken.None, client);

        await act.Should().ThrowAsync<InvalidDataException>();
        File.Exists(UpdateInstaller.InstallerPath).Should().BeFalse();
        File.Exists(UpdateInstaller.InstallerPath + ".download").Should().BeFalse();
    }

    [Fact]
    public async Task Download_MissingOrMalformedDigest_IsRejectedBeforeDownloading()
    {
        using var sandbox = new SettingsSandbox();
        bool called = false;
        using var client = CreateClient(new FakeHandler(_ => { called = true; return Ok([], AllowedUrl); }));

        await FluentActions.Awaiting(() => UpdateInstaller.DownloadUpdateAsync(Result(digest: ""), null, CancellationToken.None, client))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => UpdateInstaller.DownloadUpdateAsync(Result(digest: "sha256:1234"), null, CancellationToken.None, client))
            .Should().ThrowAsync<InvalidOperationException>();
        called.Should().BeFalse();
    }

    [Theory]
    [InlineData("http://github.com/Gligorijes/Yamb/releases/download/v1.2.4/YambSetup.exe")]
    [InlineData("https://evil.example/YambSetup.exe")]
    [InlineData("https://github.com.evil.example/YambSetup.exe")]
    [InlineData("https://github.com@evil.example/YambSetup.exe")]
    [InlineData("file:///C:/Windows/System32/cmd.exe")]
    public async Task Download_UntrustedUrl_IsRejected(string url)
    {
        using var sandbox = new SettingsSandbox();
        bool called = false;
        using var client = CreateClient(new FakeHandler(_ => { called = true; return Ok([], AllowedUrl); }));

        var act = () => UpdateInstaller.DownloadUpdateAsync(Result(url), null, CancellationToken.None, client);

        await act.Should().ThrowAsync<InvalidOperationException>();
        called.Should().BeFalse();
    }

    [Fact]
    public async Task Download_RedirectToUntrustedHost_IsRejectedWithoutContactingIt()
    {
        using var sandbox = new SettingsSandbox();
        byte[] payload = Encoding.UTF8.GetBytes("redirected");
        string digest = "sha256:" + Convert.ToHexString(SHA256.HashData(payload));
        const string evil = "https://evil.example/YambSetup.exe";
        var requested = new List<Uri>();
        using var client = CreateClient(new FakeHandler(request =>
        {
            requested.Add(request.RequestUri!);
            return Redirect(AllowedUrl, evil);
        }));

        var act = () => UpdateInstaller.DownloadUpdateAsync(Result(digest: digest), null, CancellationToken.None, client);

        await act.Should().ThrowAsync<InvalidOperationException>();
        requested.Should().ContainSingle().Which.Should().Be(new Uri(AllowedUrl));
        requested.Should().NotContain(uri => uri.Host == "evil.example");
    }

    [Fact]
    public async Task Download_FollowsAllowedRedirectAndVerifiesDigest()
    {
        using var sandbox = new SettingsSandbox();
        byte[] payload = Encoding.UTF8.GetBytes("github-redirected-installer");
        string digest = "sha256:" + Convert.ToHexString(SHA256.HashData(payload));
        const string redirectUrl = "https://objects.githubusercontent.com/github-production-release-asset/YambSetup.exe";
        var requested = new List<Uri>();
        using var client = CreateClient(new FakeHandler(request =>
        {
            requested.Add(request.RequestUri!);
            return request.RequestUri!.AbsoluteUri == AllowedUrl
                ? Redirect(AllowedUrl, redirectUrl)
                : Ok(payload, redirectUrl);
        }));

        string path = await UpdateInstaller.DownloadUpdateAsync(Result(digest: digest), null, CancellationToken.None, client);

        requested.Should().Equal(new Uri(AllowedUrl), new Uri(redirectUrl));
        (await File.ReadAllBytesAsync(path)).Should().Equal(payload);
    }

    [Fact]
    public async Task Download_DeclaredOversizedPayload_IsRejected()
    {
        using var sandbox = new SettingsSandbox();
        using var client = CreateClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new DeclaredContent(UpdateSecurity.MaxDownloadBytes + 1),
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, AllowedUrl)
        }));

        var act = () => UpdateInstaller.DownloadUpdateAsync(Result(), null, CancellationToken.None, client);

        await act.Should().ThrowAsync<InvalidDataException>();
    }

    private static HttpClient CreateClient(HttpMessageHandler handler) =>
        new(handler) { Timeout = TimeSpan.FromSeconds(10) };

    private static HttpResponseMessage Ok(byte[] payload, string finalUri)
    {
        var content = new ByteArrayContent(payload);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = content,
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, finalUri)
        };
    }

    private static HttpResponseMessage Redirect(string from, string location) =>
        new(HttpStatusCode.Found)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, from),
            Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) }
        };

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class DeclaredContent(long length) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.CompletedTask;

        protected override bool TryComputeLength(out long computedLength)
        {
            computedLength = length;
            return true;
        }
    }
}
