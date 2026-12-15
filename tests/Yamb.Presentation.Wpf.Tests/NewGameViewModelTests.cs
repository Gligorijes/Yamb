using FluentAssertions;
using Xunit;
using Yamb.Domain.Enums;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Tests;

public class NewGameViewModelTests
{
    [Fact]
    public void StepNavigation_StaysWithinBounds()
    {
        var vm = new NewGameViewModel();

        vm.Step.Should().Be(1);
        vm.IsFirstStep.Should().BeTrue();
        vm.TryGoBack().Should().BeFalse();
        vm.TryGoNext().Should().BeTrue();
        vm.TryGoNext().Should().BeTrue();
        vm.IsLastStep.Should().BeTrue();
        vm.TryGoNext().Should().BeFalse();
        vm.TryGoBack().Should().BeTrue();
        vm.Step.Should().Be(2);
    }

    [Fact]
    public void BuildStartCommand_CreatesCorrectModesAndNames()
    {
        var vm = new NewGameViewModel
        {
            Mode = NewGameMode.TwoPlayer,
            Player1Name = " Ana ",
            Player2Name = " Branko ",
            Variant = SheetVariant.Five
        };

        var two = vm.BuildStartCommand()!;
        two.Mode.Should().Be(GameMode.TwoPlayer);
        two.PlayerNames.Should().Equal("Ana", "Branko");
        two.Variant.Should().Be(SheetVariant.Five);
        two.DiceCount.Should().Be(WpfSettings.DiceCount);

        vm.Mode = NewGameMode.VersusComputer;
        vm.Player2Name = "  ";
        var bot = vm.BuildStartCommand()!;
        bot.Mode.Should().Be(GameMode.VersusComputer);
        bot.PlayerNames.Should().HaveCount(2);
        bot.PlayerNames[0].Should().Be("Ana");

        vm.Mode = NewGameMode.SinglePlayer;
        vm.Player1Name = "";
        var single = vm.BuildStartCommand()!;
        single.Mode.Should().Be(GameMode.SinglePlayer);
        single.PlayerNames.Should().ContainSingle();
    }

    [Fact]
    public void ApplyModeDefaults_SwapsBotAndHumanDefaultNames()
    {
        var vm = new NewGameViewModel();
        vm.InitializeDefaultNames();
        vm.Player2Name = Localization.Text("L.New.DefaultPlayer2");

        vm.Mode = NewGameMode.VersusComputer;
        vm.ApplyModeDefaults();
        vm.Player2Name.Should().Be(Localization.Text("L.New.DefaultBot"));

        vm.Mode = NewGameMode.TwoPlayer;
        vm.ApplyModeDefaults();
        vm.Player2Name.Should().Be(Localization.Text("L.New.DefaultPlayer2"));
    }

    [Fact]
    public void LanCommandsAndParsing_Work()
    {
        var vm = new NewGameViewModel
        {
            Mode = NewGameMode.Lan,
            Player1Name = "Host",
            Variant = SheetVariant.Six,
            LanPin = " 1234 "
        };

        vm.BuildStartCommand().Should().BeNull();
        vm.NormalizedPin.Should().Be("1234");

        var lan = vm.BuildLanStartCommand(" Guest ");
        lan.Mode.Should().Be(GameMode.Lan);
        lan.PlayerNames.Should().Equal("Host", "Guest");
        lan.Variant.Should().Be(SheetVariant.Six);

        vm.LanAddress = " 192.168.1.5:7777 ";
        vm.TryParseLanAddress(out string host, out int port).Should().BeTrue();
        host.Should().Be("192.168.1.5");
        port.Should().Be(7777);

        NewGameViewModel.TryParseHostPort("bad", out _, out _).Should().BeFalse();
        NewGameViewModel.TryParseHostPort("host:0", out _, out _).Should().BeFalse();
        NewGameViewModel.TryParseHostPort("host:70000", out _, out _).Should().BeFalse();
    }

    [Fact]
    public void LanHostAndCopyAddressState_TrackRoleAndAddress()
    {
        var vm = new NewGameViewModel();
        vm.Mode = NewGameMode.Lan;

        vm.LanHost.Should().BeTrue();
        vm.StartButtonResourceKey.Should().Be("L.New.LanHostStart");
        vm.ShowCopyAddress.Should().BeFalse();

        vm.SetLastLanAddress("192.168.1.5:7777");
        vm.ShowCopyAddress.Should().BeTrue();

        vm.LanHost = false;
        vm.IsLanJoin.Should().BeTrue();
        vm.LanAddressVisible.Should().BeTrue();
        vm.StartButtonResourceKey.Should().Be("L.New.LanJoinStart");
        vm.ShowCopyAddress.Should().BeFalse();
    }
}
