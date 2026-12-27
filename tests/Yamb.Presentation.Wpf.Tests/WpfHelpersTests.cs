using System.Text;
using FluentAssertions;
using Xunit;
using Yamb.Presentation.Wpf;

namespace Yamb.Presentation.Wpf.Tests;

public class UpdateCheckerTests
{
    [Theory]
    [InlineData("1.0.1", "1.0.0", true)]
    [InlineData("v1.1.0", "1.0.0", true)]
    [InlineData("2.0.0", "1.9.9", true)]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("1.0.0", "1.0.1", false)]
    [InlineData("1.0.0-beta.1", "1.0.0", false)]
    [InlineData("not-a-version", "1.0.0", false)]
    public void IsNewer_ComparesReleaseVersions(string candidate, string current, bool expected)
    {
        UpdateChecker.IsNewer(candidate, current).Should().Be(expected);
    }
}

public class LanCertificateAuthTests
{
    [Fact]
    public void ComputeTag_IsDeterministicAndPinDependent()
    {
        byte[] cert = { 1, 2, 3, 4, 5 };
        string first = Yamb.Presentation.Wpf.Lan.LanCertificateAuth.ComputeTag(cert, "1234");
        string second = Yamb.Presentation.Wpf.Lan.LanCertificateAuth.ComputeTag(cert, "1234");
        string other = Yamb.Presentation.Wpf.Lan.LanCertificateAuth.ComputeTag(cert, "9999");

        first.Should().HaveLength(64);
        first.Should().Be(second);
        first.Should().NotBe(other);
    }

    [Fact]
    public void CertificateCode_IsShortStableFingerprint()
    {
        byte[] cert = { 1, 2, 3, 4, 5 };
        string code = Yamb.Presentation.Wpf.Lan.LanCertificateAuth.CertificateCode(cert);
        code.Should().MatchRegex("^[0-9A-F]{4}-[0-9A-F]{4}$");
        code.Should().Be(Yamb.Presentation.Wpf.Lan.LanCertificateAuth.CertificateCode(cert));
        Yamb.Presentation.Wpf.Lan.LanCertificateAuth.CertificateCode(Array.Empty<byte>()).Should().BeEmpty();
    }

    [Fact]
    public void Verify_ChecksCertificateAndPin()
    {
        byte[] cert = { 1, 2, 3, 4, 5 };
        byte[] otherCert = { 1, 2, 3, 4, 6 };
        string tag = Yamb.Presentation.Wpf.Lan.LanCertificateAuth.ComputeTag(cert, "1234");

        Yamb.Presentation.Wpf.Lan.LanCertificateAuth.Verify(cert, "1234", tag).Should().BeTrue();
        Yamb.Presentation.Wpf.Lan.LanCertificateAuth.Verify(otherCert, "1234", tag).Should().BeFalse();
        Yamb.Presentation.Wpf.Lan.LanCertificateAuth.Verify(cert, "9999", tag).Should().BeFalse();
        Yamb.Presentation.Wpf.Lan.LanCertificateAuth.Verify(cert, "1234", "tampered").Should().BeFalse();
        Yamb.Presentation.Wpf.Lan.LanCertificateAuth.Verify(cert, "", null).Should().BeTrue();
    }
}

public class UpdateInstallerTests
{
    [Theory]
    [InlineData("https://github.com/Gligorijes/Yamb/releases/download/v1.2.4/YambSetup.exe", true)]
    [InlineData("https://objects.githubusercontent.com/asset.exe", true)]
    [InlineData("https://release-assets.githubusercontent.com/asset.exe", true)]
    [InlineData("https://api.github.com/repos/Gligorijes/Yamb/releases/latest", false)]
    [InlineData("https://github.com.evil.example/YambSetup.exe", false)]
    [InlineData("https://github.com@evil.example/YambSetup.exe", false)]
    [InlineData("http://github.com/Gligorijes/Yamb/releases/download/v1.2.4/YambSetup.exe", false)]
    [InlineData("https://evil.example/YambSetup.exe", false)]
    [InlineData("https://evil.githubusercontent.com/asset.exe", false)]
    [InlineData("not a url", false)]
    public void IsTrustedDownloadUrl_OnlyAcceptsHttpsGitHubHosts(string url, bool expected)
    {
        UpdateInstaller.IsTrustedDownloadUrl(url).Should().Be(expected);
    }

    [Fact]
    public void ParseSha256Digest_AcceptsUppercaseHex()
    {
        string hash = new('A', 64);
        UpdateInstaller.ParseSha256Digest("SHA256:" + hash)
            .Should().Be(new string('a', 64));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("md5:abc")]
    [InlineData("sha256:1234")]
    [InlineData("sha256:zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void ParseSha256Digest_RejectsInvalidValues(string? digest)
    {
        UpdateInstaller.ParseSha256Digest(digest).Should().BeNull();
    }

    [Fact]
    public void CanAutoInstall_RequiresAvailableStatusExeFromGitHubAndDigest()
    {
        var available = new UpdateCheckResult(
            UpdateCheckStatus.Available,
            "1.2.6",
            "https://github.com/Gligorijes/Yamb/releases/tag/v1.2.4",
            "https://github.com/Gligorijes/Yamb/releases/download/v1.2.4/YambSetup.exe",
            null,
            "sha256:" + new string('a', 64));
        var pageOnly = available with
        {
            DownloadUrl = "https://github.com/Gligorijes/Yamb/releases/tag/v1.2.4"
        };
        var upToDate = available with { Status = UpdateCheckStatus.UpToDate };

        var missingDigest = available with { Digest = null };
        UpdateInstaller.CanAutoInstall(available).Should().BeTrue();
        UpdateInstaller.CanAutoInstall(pageOnly).Should().BeFalse();
        UpdateInstaller.CanAutoInstall(upToDate).Should().BeFalse();
        UpdateInstaller.CanAutoInstall(missingDigest).Should().BeFalse();
    }
}

public class BuildInfoTests
{
    [Fact]
    public void Version_ComesFromAssemblyMetadata()
    {
        BuildInfo.Version.Should().Be("1.3.1");
    }

    [Fact]
    public void Display_ShowsStageAndBuildNumber()
    {
        BuildInfo.Display.Should().StartWith("Release 1.3.1");
        BuildInfo.Display.Should().Contain("build");
        BuildInfo.BuildNumber.Should().BeGreaterThanOrEqualTo(0);
    }
}

public class HelpTextTests
{
    [Fact]
    public void TitlesAndPagesStayInSync()
    {
        HelpText.Titles.Should().HaveCount(5);
        HelpText.Pages.Should().HaveCount(HelpText.Titles.Count);
        HelpText.Pages.Should().OnlyContain(page => !string.IsNullOrWhiteSpace(page));
    }
}

public class SoundSynthTests
{
    [Theory]
    [InlineData(GameSound.Roll)]
    [InlineData(GameSound.Hold)]
    [InlineData(GameSound.Score)]
    [InlineData(GameSound.Yamb)]
    [InlineData(GameSound.Win)]
    [InlineData(GameSound.Lose)]
    public void CreatesValidPcmWave(GameSound sound)
    {
        byte[] wave = SoundSynth.CreateWave(sound);

        wave.Length.Should().BeGreaterThan(44);
        Encoding.ASCII.GetString(wave, 0, 4).Should().Be("RIFF");
        Encoding.ASCII.GetString(wave, 8, 4).Should().Be("WAVE");
        BitConverter.ToInt32(wave, 40).Should().Be(wave.Length - 44);
        wave.Skip(44).Should().Contain(sample => sample != 0);
    }
}

public class CustomThemePaletteTests
{
    [Fact]
    public void ContrastRatio_BlackAndWhite_IsMaximum()
    {
        CustomThemePalette.ContrastRatio("#000000", "#FFFFFF")
            .Should().BeApproximately(21.0, 0.01);
        CustomThemePalette.ContrastRatio("#FFFFFF", "#000000")
            .Should().BeApproximately(21.0, 0.01);
    }

    [Fact]
    public void ContrastRatio_SameColour_IsOne()
    {
        CustomThemePalette.ContrastRatio("#2B7CB9", "#2B7CB9")
            .Should().BeApproximately(1.0, 0.001);
    }

    [Fact]
    public void DefaultPalette_PassesContrastChecks()
    {
        var palette = CustomThemePalette.CreateDefault();

        palette.TextOnBackgroundContrast.Should().BeGreaterThanOrEqualTo(4.5);
        palette.TextOnSurfaceContrast.Should().BeGreaterThanOrEqualTo(4.5);
        palette.AccentOnBackgroundContrast.Should().BeGreaterThanOrEqualTo(3.0);
        palette.HasLowContrast.Should().BeFalse();
    }

    [Fact]
    public void LowContrastText_IsReported()
    {
        var palette = new CustomThemePalette
        {
            Background = "#FFFFFF",
            Surface = "#FFFFFF",
            Text = "#EEEEEE",
            Accent = "#2B7CB9"
        };

        palette.TextOnBackgroundContrast.Should().BeLessThan(4.5);
        palette.HasLowContrast.Should().BeTrue();
    }

    [Fact]
    public void LowContrastAccent_IsReported()
    {
        var palette = new CustomThemePalette
        {
            Background = "#FFFFFF",
            Surface = "#FFFFFF",
            Text = "#12263A",
            Accent = "#F0F0F0"
        };

        palette.TextOnBackgroundContrast.Should().BeGreaterThan(4.5);
        palette.AccentOnBackgroundContrast.Should().BeLessThan(3.0);
        palette.HasLowContrast.Should().BeTrue();
    }

    [Fact]
    public void InvalidHex_FallsBackToOne()
    {
        CustomThemePalette.ContrastRatio("not-a-colour", "#FFFFFF").Should().Be(1);
    }
}

public class UiAnimationsTests
{
    [Fact]
    public void ReducedMotionRemovesAnimationDelay()
    {
        bool previous = WpfSettings.ReduceMotion;
        try
        {
            WpfSettings.ReduceMotion = true;

            UiAnimations.RollScale.Should().Be(0);
            UiAnimations.RollTime(300).Should().Be(TimeSpan.FromMilliseconds(1));
            UiAnimations.RollDuration(6).Should().Be(TimeSpan.Zero);
        }
        finally
        {
            WpfSettings.ReduceMotion = previous;
        }
    }

    [Fact]
    public void DefaultAnimationsRunAtFullSpeed()
    {
        bool previousMotion = WpfSettings.ReduceMotion;
        try
        {
            WpfSettings.ReduceMotion = false;

            UiAnimations.RollScale.Should().Be(1);
            UiAnimations.RollDuration(6).Should().Be(UiAnimations.RollTime(
                UiAnimations.RollBaseMilliseconds + 5 * UiAnimations.RollStaggerMilliseconds));
        }
        finally
        {
            WpfSettings.ReduceMotion = previousMotion;
        }
    }
}
