using FluentAssertions;
using Xunit;
using Yamb.Application.Models;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Tests;

public class SettingsViewModelTests
{
    [Fact]
    public void EnableSafeMode_DisablesMotionAndSound()
    {
        var vm = new SettingsViewModel();
        bool oldMotion = WpfSettings.ReduceMotion;
        bool oldSound = WpfSettings.SoundEnabled;
        try
        {
            vm.EnableSafeMode();

            vm.ReduceMotion.Should().BeTrue();
            vm.SoundEnabled.Should().BeFalse();
            WpfSettings.ReduceMotion.Should().BeTrue();
            WpfSettings.SoundEnabled.Should().BeFalse();
        }
        finally
        {
            WpfSettings.ReduceMotion = oldMotion;
            WpfSettings.SoundEnabled = oldSound;
            vm.Reload();
        }
    }

    [Fact]
    public void DiceCountAndDieSize_AreClamped()
    {
        var vm = new SettingsViewModel();
        int oldDice = WpfSettings.DiceCount;
        double oldSize = WpfSettings.DieSize;
        try
        {
            vm.SetDiceCount(99);
            vm.DiceCount.Should().Be(6);
            vm.SetDiceCount(1);
            vm.DiceCount.Should().Be(5);

            vm.SetDieSize(999);
            vm.DieSize.Should().Be(72);
            vm.SetDieSize(1);
            vm.DieSize.Should().Be(36);
        }
        finally
        {
            WpfSettings.DiceCount = oldDice;
            WpfSettings.DieSize = oldSize;
            vm.Reload();
        }
    }

    [Fact]
    public void CustomColour_NormalizesAndUpdatesContrastState()
    {
        var vm = new SettingsViewModel();
        var oldPalette = WpfSettings.CustomTheme.Clone();
        try
        {
            vm.SetCustomColor("Text", " #ffffff ");
            WpfSettings.CustomTheme.Text.Should().Be("#FFFFFF");
            vm.HasLowContrast.Should().BeTrue();

            vm.ResetCustomTheme();
            vm.HasLowContrast.Should().BeFalse();
            vm.SetCustomColor("Text", "not-a-colour").Should().BeNull();
        }
        finally
        {
            WpfSettings.CustomTheme = oldPalette;
            vm.Reload();
        }
    }

    [Fact]
    public void Setters_UpdateUnderlyingSettings()
    {
        var vm = new SettingsViewModel();
        var oldBot = WpfSettings.BotDifficulty;
        bool oldAuto = WpfSettings.AutoCalculate;
        try
        {
            vm.SetBotDifficulty(BotDifficulty.Master);
            vm.SetAutoCalculate(false);

            WpfSettings.BotDifficulty.Should().Be(BotDifficulty.Master);
            WpfSettings.AutoCalculate.Should().BeFalse();
        }
        finally
        {
            WpfSettings.BotDifficulty = oldBot;
            WpfSettings.AutoCalculate = oldAuto;
            vm.Reload();
        }
    }
}
