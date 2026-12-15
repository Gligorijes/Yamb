using System.IO;
using FluentAssertions;
using Xunit;
using Yamb.Presentation.Wpf;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Tests;

public class MainWindowViewModelTests
{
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
        var oldVersion = WpfSettings.LatestAvailableVersion;
        var oldUrl = WpfSettings.LatestReleaseUrl;
        var oldCheck = WpfSettings.LastUpdateCheckUtc;
        try
        {
            WpfSettings.LatestAvailableVersion = null;
            WpfSettings.LatestReleaseUrl = null;
            WpfSettings.LastUpdateCheckUtc = null;
            var available = new UpdateCheckResult(
                UpdateCheckStatus.Available,
                "9.9.9",
                "https://github.com/Gligorijes/Yamb/releases/tag/v9.9.9",
                "https://github.com/Gligorijes/Yamb/releases/download/v9.9.9/YambSetup.exe",
                null);
            var vm = new MainWindowViewModel(() => Task.FromResult(available));

            await vm.CheckForUpdatesAsync();

            vm.UpdateButtonVisible.Should().BeTrue();
            vm.UpdateButtonText.Should().Contain("9.9.9");
            vm.PendingUpdate.Should().BeSameAs(available);

            WpfSettings.LastUpdateCheckUtc = null;
            var upToDateVm = new MainWindowViewModel(() => Task.FromResult(
                new UpdateCheckResult(UpdateCheckStatus.UpToDate, "1.2.5", null, null, null)));
            await upToDateVm.CheckForUpdatesAsync();

            upToDateVm.UpdateButtonVisible.Should().BeFalse();
            upToDateVm.PendingUpdate.Should().BeNull();
        }
        finally
        {
            WpfSettings.LatestAvailableVersion = oldVersion;
            WpfSettings.LatestReleaseUrl = oldUrl;
            WpfSettings.LastUpdateCheckUtc = oldCheck;
        }
    }

    [Fact]
    public async Task DownloadLatestUpdate_AutoInstallSuccessFailureAndFallback()
    {
        var oldVersion = WpfSettings.LatestAvailableVersion;
        var oldUrl = WpfSettings.LatestReleaseUrl;
        var oldCheck = WpfSettings.LastUpdateCheckUtc;
        try
        {
            WpfSettings.LatestAvailableVersion = null;
            WpfSettings.LatestReleaseUrl = null;
            WpfSettings.LastUpdateCheckUtc = null;
            var auto = new UpdateCheckResult(
                UpdateCheckStatus.Available,
                "9.9.9",
                "https://github.com/Gligorijes/Yamb/releases/tag/v9.9.9",
                "https://github.com/Gligorijes/Yamb/releases/download/v9.9.9/YambSetup.exe",
                null);
            var vm = new MainWindowViewModel(() => Task.FromResult(auto),
                (_, _) => Task.FromResult("C:\\temp\\YambSetup.exe"));
            await vm.CheckForUpdatesAsync();

            var ok = await vm.DownloadLatestUpdateAsync();
            ok.Success.Should().BeTrue();
            ok.InstallerPath.Should().Be("C:\\temp\\YambSetup.exe");

            var failing = new MainWindowViewModel(() => Task.FromResult(auto),
                (_, _) => Task.FromException<string>(new IOException("offline")));
            await failing.CheckForUpdatesAsync();
            var bad = await failing.DownloadLatestUpdateAsync();
            bad.Success.Should().BeFalse();
            bad.ErrorMessage.Should().Contain("offline");

            var fallback = new MainWindowViewModel(() => Task.FromResult(
                new UpdateCheckResult(UpdateCheckStatus.Available, "9.9.9", null,
                    "https://github.com/Gligorijes/Yamb/releases/tag/v9.9.9", null)));
            await fallback.CheckForUpdatesAsync();
            var page = await fallback.DownloadLatestUpdateAsync();
            page.Success.Should().BeFalse();
            page.ErrorMessage.Should().BeNull();
            fallback.FallbackUrl.Should().Contain("github.com");
        }
        finally
        {
            WpfSettings.LatestAvailableVersion = oldVersion;
            WpfSettings.LatestReleaseUrl = oldUrl;
            WpfSettings.LastUpdateCheckUtc = oldCheck;
        }
    }

    [Fact]
    public void GermanLanguage_LoadsTranslatedStrings()
    {
        var previous = Localization.Language;
        try
        {
            Localization.Apply(AppLanguage.German);
            Localization.Language.Should().Be(AppLanguage.German);
            Localization.Text("L.Settings.LanguageGerman").Should().Be("Deutsch");
            Localization.Text("L.Game.GameOver").Should().NotBeEmpty();
        }
        finally
        {
            Localization.Apply(previous);
        }
    }
}
