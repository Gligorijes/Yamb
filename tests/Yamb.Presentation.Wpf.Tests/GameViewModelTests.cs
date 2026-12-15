using FluentAssertions;
using Xunit;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Application.Services;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Tests;

public class GameViewModelTests
{
    private static GameDto CreateGame(GameMode mode = GameMode.VersusComputer, int currentPlayer = 0) => new(
        Guid.NewGuid(),
        mode,
        new[] { Column.Downward },
        new[]
        {
            new PlayerDto("Human", EmptySheet()),
            new PlayerDto("Bot", EmptySheet())
        },
        CurrentPlayerIndex: currentPlayer,
        new DiceSetDto(new[] { new DieDto(1, false), new DieDto(2, false) }),
        RollNumber: 1,
        AnnouncedRow: null,
        AllDiceThrownThisRoll: true,
        IsGameOver: false,
        GameResult.InProgress);

    private static ScoresheetDto EmptySheet() => new(
        new Dictionary<Column, IReadOnlyDictionary<Row, int?>>(),
        new Dictionary<Column, BonusesDto>(),
        new Dictionary<Row, int?>(),
        new BonusesDto(null, null, null),
        new Dictionary<Column, int>(),
        0, 0, 13, null);

    [Fact]
    public void TurnClassification_WorksForBotAndLanModes()
    {
        var service = new FakeGameService();
        var advisor = new BotAdvisor(GameRuleset.Default) { Difficulty = BotDifficulty.Hard };
        var botVm = new GameViewModel(service, advisor, GameRuleset.Default, Guid.NewGuid(), -1, null);

        var humanTurn = CreateGame(GameMode.VersusComputer, 0);
        var botTurn = CreateGame(GameMode.VersusComputer, 1);
        botVm.IsLocalTurn(humanTurn).Should().BeTrue();
        botVm.IsLocalTurn(botTurn).Should().BeFalse();
        botVm.IsWaitingForRemote(botTurn).Should().BeTrue();
        botVm.IsBotTurn(botTurn).Should().BeTrue();
        botVm.CanRoll(humanTurn).Should().BeTrue();
        botVm.CanRoll(botTurn).Should().BeFalse();

        var lanVm = new GameViewModel(service, advisor, GameRuleset.Default, Guid.NewGuid(), 1,
            new Yamb.Presentation.Wpf.Lan.LanSession(service, Guid.NewGuid(), 1, null, null));
        lanVm.IsLan.Should().BeTrue();
        lanVm.IsLocalTurn(CreateGame(GameMode.Lan, 1)).Should().BeTrue();
        lanVm.IsLocalTurn(CreateGame(GameMode.Lan, 0)).Should().BeFalse();
        lanVm.IsWaitingForRemote(CreateGame(GameMode.Lan, 0)).Should().BeTrue();
    }

    [Fact]
    public async Task RefreshGameAsync_LoadsAvailableMovesOnlyOnLocalTurn()
    {
        var service = new FakeGameService();
        var gameId = Guid.NewGuid();
        var game = CreateGame(GameMode.SinglePlayer, 0);
        var vm = new GameViewModel(service, new BotAdvisor(), GameRuleset.Default, gameId, -1, null);
        service.Game = game;
        service.Moves = new[] { new AvailableMoveDto(Column.Downward, Row.Ones, 2) };

        var refreshed = await vm.RefreshGameAsync();

        refreshed.Id.Should().Be(game.Id);
        vm.Game.Should().BeSameAs(game);
        vm.TryGetPreview(0, Column.Downward, Row.Ones, out int score).Should().BeTrue();
        score.Should().Be(2);
        vm.TryBeginBusy().Should().BeTrue();
        vm.TryBeginBusy().Should().BeFalse();
        vm.EndBusy();
        vm.TryBeginBusy().Should().BeTrue();
    }

    private sealed class FakeGameService : IGameService
    {
        public GameDto Game { get; set; } = CreateGame(GameMode.SinglePlayer, 0);
        public IReadOnlyList<AvailableMoveDto> Moves { get; set; } = Array.Empty<AvailableMoveDto>();
        public Task<GameDto> StartGameAsync(StartGameCommand command) => Task.FromResult(Game);
        public Task<GameDto> GetGameAsync(Guid gameId) => Task.FromResult(Game);
        public Task<IReadOnlyList<GameSummaryDto>> ListGamesAsync() =>
            Task.FromResult<IReadOnlyList<GameSummaryDto>>(Array.Empty<GameSummaryDto>());
        public Task DeleteGameAsync(Guid gameId) => Task.CompletedTask;
        public Task<GameDto> RollDiceAsync(Guid gameId, int playerIndex) => Task.FromResult(Game);
        public Task<GameDto> ToggleHoldAsync(Guid gameId, int playerIndex, int dieIndex) => Task.FromResult(Game);
        public Task<GameDto> AnnounceAsync(Guid gameId, int playerIndex, Row row) => Task.FromResult(Game);
        public Task<GameDto> WriteScoreAsync(Guid gameId, int playerIndex, Column column, Row row) => Task.FromResult(Game);
        public Task<IReadOnlyList<AvailableMoveDto>> GetAvailableMovesAsync(Guid gameId, int playerIndex) =>
            Task.FromResult(Moves);
        public Task<IReadOnlyList<AvailableMoveDto>> GetAnnouncementCandidatesAsync(Guid gameId, int playerIndex) =>
            Task.FromResult<IReadOnlyList<AvailableMoveDto>>(Array.Empty<AvailableMoveDto>());
        public Task<int> PreviewScoreAsync(Guid gameId, int playerIndex, Row row) => Task.FromResult(0);
        public Task<string> ExportSavedGamesAsync() => Task.FromResult("{}");
        public Task<int> ImportSavedGamesAsync(string json) => Task.FromResult(0);
    }
}
