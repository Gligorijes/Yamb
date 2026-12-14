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

public class BuildInfoTests
{
    [Fact]
    public void Version_ComesFromAssemblyMetadata()
    {
        BuildInfo.Version.Should().Be("1.2.3");
    }

    [Fact]
    public void Display_ShowsStageAndBuildNumber()
    {
        BuildInfo.Display.Should().StartWith("Release 1.2.3");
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
