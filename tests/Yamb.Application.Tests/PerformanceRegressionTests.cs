using System.Diagnostics;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Yamb.Application.DTOs;
using Yamb.Application.Models;
using Yamb.Application.Options;
using Yamb.Application.Services;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;

namespace Yamb.Application.Tests;

public class PerformanceRegressionTests
{
    private static GameService CreateService(FakeGameRepository repository, Random? random = null)
    {
        var leaderboard = new LeaderboardService(
            new FakeLeaderboardRepository(),
            Microsoft.Extensions.Options.Options.Create(new LeaderboardOptions { MaxEntries = 10 }));
        return new GameService(
            repository,
            leaderboard,
            new NoOpAnalyticsService(),
            GameRuleset.Default,
            random: random);
    }

    [Fact]
    public async Task ColdStart_And_FirstTurnSearch_StayWithinRegressionBudget()
    {
        var repository = new FakeGameRepository();
        var service = CreateService(repository, new Random(12345));
        var stopwatch = Stopwatch.StartNew();

        var game = await service.StartGameAsync(
            new StartGameCommand(GameMode.VersusComputer, new[] { "Human", "Bot" }));
        var rolled = await service.RollDiceAsync(game.Id, 0);
        var moves = await service.GetAvailableMovesAsync(game.Id, 0);

        stopwatch.Stop();
        rolled.RollNumber.Should().Be(1);
        moves.Should().NotBeEmpty();
        stopwatch.ElapsedMilliseconds.Should().BeLessThan(3000,
            "cold start plus first move should stay well under the regression budget");
    }

    [Fact]
    public async Task NormalBotDecision_StaysWithinRegressionBudget()
    {
        var repository = new FakeGameRepository();
        var service = CreateService(repository, new Random(12345));
        var game = await service.StartGameAsync(
            new StartGameCommand(GameMode.VersusComputer, new[] { "Human", "Bot" }));
        var rolled = await service.RollDiceAsync(game.Id, 0);
        var moves = await service.GetAvailableMovesAsync(game.Id, 0);
        var advisor = new BotAdvisor(GameRuleset.Default) { Difficulty = BotDifficulty.Normal };

        var stopwatch = Stopwatch.StartNew();
        var holds = advisor.ChooseDiceToHold(rolled, moves);
        stopwatch.Stop();

        holds.Should().NotBeNull();
        stopwatch.ElapsedMilliseconds.Should().BeLessThan(3000,
            "Normal difficulty decision should stay well under the regression budget");
    }
}
