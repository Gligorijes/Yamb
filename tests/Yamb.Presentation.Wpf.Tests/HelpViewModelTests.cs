using System.IO;
using FluentAssertions;
using Xunit;
using Yamb.Presentation.Wpf;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Tests;

public class HelpViewModelTests
{
    private const string Digest = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public void PageNavigation_WrapsAndClamps()
    {
        var vm = new HelpViewModel();
        vm.PageCount.Should().BeGreaterThan(1);

        vm.NextPage();
        vm.CurrentPage.Should().Be(1);
        vm.PreviousPage();
        vm.CurrentPage.Should().Be(0);
        vm.PreviousPage();
        vm.CurrentPage.Should().Be(vm.PageCount - 1);
        vm.GoToPage(99);
        vm.CurrentPage.Should().Be(vm.PageCount - 1);
        vm.PageIndicatorText.Should().Be($"{vm.PageCount}/{vm.PageCount}");
        vm.IsTabActive(vm.PageCount - 1).Should().BeTrue();
    }

    [Fact]
    public void Search_FiltersTabsAndShowsNoResults()
    {
        var vm = new HelpViewModel();
        vm.Search("__definitely_not_present_xyz__");

        vm.NoResults.Should().BeTrue();
        vm.IsTabVisible(0).Should().BeFalse();

        vm.Search("");
        vm.NoResults.Should().BeFalse();
        for (int i = 0; i < vm.PageCount; i++)
            vm.IsTabVisible(i).Should().BeTrue();
    }

    [Fact]
    public async Task CheckUpdates_AvailableAutoInstall_ShowsInstallButton()
    {
        using var sandbox = new SettingsSandbox();
        var result = new UpdateCheckResult(
            UpdateCheckStatus.Available,
            "9.9.9",
            "https://github.com/Gligorijes/Yamb/releases/tag/v9.9.9",
            "https://github.com/Gligorijes/Yamb/releases/download/v9.9.9/YambSetup.exe",
            null,
            Digest);
        var vm = new HelpViewModel(0, new UpdateService(_ => Task.FromResult(result)));

        await vm.CheckUpdatesAsync();

        vm.UpdateStatusKind.Should().Be(UpdateStatusKind.Accent);
        vm.UpdateButtonVisible.Should().BeTrue();
        vm.UpdateButtonContentKey.Should().Be("L.Help.InstallUpdate");
        vm.CanAutoInstall.Should().BeTrue();
        vm.CheckUpdatesButtonEnabledForTest().Should().BeTrue();
        WpfSettings.LatestDigest.Should().Be(Digest);
    }

    [Fact]
    public async Task CheckUpdates_Failure_ShowsDangerStatus()
    {
        using var sandbox = new SettingsSandbox();
        var vm = new HelpViewModel(0, new UpdateService(_ => Task.FromResult(
            new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, null, "offline"))));

        await vm.CheckUpdatesAsync();

        vm.UpdateStatusKind.Should().Be(UpdateStatusKind.Danger);
        vm.UpdateButtonVisible.Should().BeFalse();
        vm.HasUpdateStatus.Should().BeTrue();
    }

    [Fact]
    public async Task CheckUpdates_PageOnlyAvailable_OffersOpenReleasePage()
    {
        using var sandbox = new SettingsSandbox();
        var result = new UpdateCheckResult(
            UpdateCheckStatus.Available,
            "9.9.9",
            "https://github.com/Gligorijes/Yamb/releases/tag/v9.9.9",
            null,
            null);
        var vm = new HelpViewModel(0, new UpdateService(_ => Task.FromResult(result)));

        await vm.CheckUpdatesAsync();

        vm.UpdateButtonVisible.Should().BeTrue();
        vm.UpdateButtonContentKey.Should().Be("L.Help.OpenUpdate");
        vm.CanAutoInstall.Should().BeFalse();
    }

    [Fact]
    public async Task DownloadUpdate_ReturnsInstallerOnSuccessAndErrorOnFailure()
    {
        using var sandbox = new SettingsSandbox();
        var result = new UpdateCheckResult(
            UpdateCheckStatus.Available,
            "9.9.9",
            "https://github.com/Gligorijes/Yamb/releases/tag/v9.9.9",
            "https://github.com/Gligorijes/Yamb/releases/download/v9.9.9/YambSetup.exe",
            null,
            Digest);
        var success = new HelpViewModel(
            0,
            new UpdateService(_ => Task.FromResult(result)),
            (_, _) => Task.FromResult("C:\\temp\\YambSetup.exe"));
        await success.CheckUpdatesAsync();

        var ok = await success.DownloadUpdateAsync();
        ok.Success.Should().BeTrue();
        ok.InstallerPath.Should().Be("C:\\temp\\YambSetup.exe");
        ok.ErrorMessage.Should().BeNull();
        success.UpdateStatusKind.Should().Be(UpdateStatusKind.Accent);

        var failure = new HelpViewModel(
            0,
            new UpdateService(_ => Task.FromResult(result)),
            (_, _) => Task.FromException<string>(new IOException("network down")));
        await failure.CheckUpdatesAsync();

        var bad = await failure.DownloadUpdateAsync();
        bad.Success.Should().BeFalse();
        bad.ErrorMessage.Should().Contain("network down");
        failure.UpdateStatusKind.Should().Be(UpdateStatusKind.Danger);
    }
}

internal static class HelpViewModelTestExtensions
{
    public static bool CheckUpdatesButtonEnabledForTest(this HelpViewModel vm) => vm.CanCheckUpdates;
}
