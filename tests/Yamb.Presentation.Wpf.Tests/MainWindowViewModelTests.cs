using System.IO;
using FluentAssertions;
using Xunit;
using Yamb.Presentation.Wpf;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Tests;

public class MainWindowViewModelTests
{
    private const string Digest = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public void NavigationAndFullscreen_UpdateDerivedState()
    {
        var vm = new MainWindowViewModel();

        vm.SetBreadcrumb("L.Nav.Settings");
        vm.BreadcrumbKey.Should().Be("L.Nav.Settings");
        vm.BreadcrumbText.Should().Be(Localization.Text("L.Nav.Settings"));
        vm.IsFullscreen.Should().BeFalse();
        vm.FullscreenGlyph.Should().Be("\uE740");

        vm.SetFullscreen(true);
        vm.IsFullscreen.Should().BeTrue();
        vm.FullscreenGlyph.Should().Be("\uE73F");
        vm.FullscreenTooltipKey.Should().Be("L.Main.ExitFullscreen");
    }

    [Fact]
    public async Task CheckForUpdates_AvailableShowsButtonAndUpToDateHidesIt()
    {
        using var sandbox = new SettingsSandbox();
        WpfSettings.AutoCheckForUpdates = true;
        var available = new UpdateCheckResult(
            UpdateCheckStatus.Available,
            "9.9.9",
            "https://github.com/Gligorijes/Yamb/releases/tag/v9.9.9",
            "https://github.com/Gligorijes/Yamb/releases/download/v9.9.9/YambSetup.exe",
            null,
            Digest);
        var vm = new MainWindowViewModel(new UpdateService(_ => Task.FromResult(available)));

        await vm.CheckForUpdatesAsync();

        vm.UpdateButtonVisible.Should().BeTrue();
        vm.UpdateButtonText.Should().Contain("9.9.9");
        vm.PendingUpdate.Should().NotBeNull();
        vm.PendingUpdate!.Digest.Should().Be(Digest);

        WpfSettings.LastUpdateCheckUtc = null;
        WpfSettings.LatestAvailableVersion = null;
        WpfSettings.LatestReleaseUrl = null;
        WpfSettings.LatestDownloadUrl = null;
        WpfSettings.LatestDigest = null;
        var upToDateVm = new MainWindowViewModel(new UpdateService(_ => Task.FromResult(
            new UpdateCheckResult(UpdateCheckStatus.UpToDate, "1.2.5", null, null, null))));
        await upToDateVm.CheckForUpdatesAsync();

        upToDateVm.UpdateButtonVisible.Should().BeFalse();
        upToDateVm.PendingUpdate.Should().BeNull();
    }

    [Fact]
    public async Task CheckForUpdates_DoesNothingWhenAutoCheckIsDisabled()
    {
        using var sandbox = new SettingsSandbox();
        WpfSettings.AutoCheckForUpdates = false;
        int calls = 0;
        var vm = new MainWindowViewModel(new UpdateService(_ =>
        {
            calls++;
            return Task.FromResult(new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, null, "offline"));
        }));

        await vm.CheckForUpdatesAsync();

        calls.Should().Be(0);
        vm.UpdateButtonVisible.Should().BeFalse();
    }

    [Fact]
    public async Task DownloadLatestUpdate_AutoInstallSuccessFailureAndFallback()
    {
        using var sandbox = new SettingsSandbox();
        WpfSettings.AutoCheckForUpdates = true;
        var auto = new UpdateCheckResult(
            UpdateCheckStatus.Available,
            "9.9.9",
            "https://github.com/Gligorijes/Yamb/releases/tag/v9.9.9",
            "https://github.com/Gligorijes/Yamb/releases/download/v9.9.9/YambSetup.exe",
            null,
            Digest);
        var vm = new MainWindowViewModel(
            new UpdateService(_ => Task.FromResult(auto)),
            (_, _) => Task.FromResult("C:\\temp\\YambSetup.exe"));
        await vm.CheckForUpdatesAsync();

        var ok = await vm.DownloadLatestUpdateAsync();
        ok.Success.Should().BeTrue();
        ok.InstallerPath.Should().Be("C:\\temp\\YambSetup.exe");

        ResetUpdateCache();
        var failing = new MainWindowViewModel(
            new UpdateService(_ => Task.FromResult(auto)),
            (_, _) => Task.FromException<string>(new IOException("offline")));
        await failing.CheckForUpdatesAsync();
        var bad = await failing.DownloadLatestUpdateAsync();
        bad.Success.Should().BeFalse();
        bad.ErrorMessage.Should().Contain("offline");

        ResetUpdateCache();
        var fallback = new MainWindowViewModel(new UpdateService(_ => Task.FromResult(
            new UpdateCheckResult(UpdateCheckStatus.Available, "9.9.9", null,
                "https://github.com/Gligorijes/Yamb/releases/tag/v9.9.9", null))));
        await fallback.CheckForUpdatesAsync();
        var page = await fallback.DownloadLatestUpdateAsync();
        page.Success.Should().BeFalse();
        page.ErrorMessage.Should().BeNull();
        fallback.FallbackUrl.Should().Contain("github.com");
    }

    private static void ResetUpdateCache()
    {
        WpfSettings.LastUpdateCheckUtc = null;
        WpfSettings.LatestAvailableVersion = null;
        WpfSettings.LatestReleaseUrl = null;
        WpfSettings.LatestDownloadUrl = null;
        WpfSettings.LatestDigest = null;
    }

    [Fact]
    public void GermanLanguage_LoadsTranslatedStrings()
    {
        var resources = new System.Resources.ResourceManager(
            "Yamb.Presentation.Wpf.Strings", typeof(Localization).Assembly);
        var german = System.Globalization.CultureInfo.GetCultureInfo("de");

        resources.GetString("L.Settings.LanguageGerman", german).Should().Be("Deutsch");
        resources.GetString("L.Game.SinglePlayer", german).Should().Be("Einzelspieler-Spiel");
    }
}
