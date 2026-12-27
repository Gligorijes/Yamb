using System.Diagnostics;
using System.Globalization;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Application.Services;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;
using Yamb.Infrastructure.Learning;
using Yamb.Infrastructure.Persistence;

int games = 100;
SheetVariant variant = SheetVariant.Seven;
int diceCount = 6;
BotDifficulty difficulty = BotDifficulty.Normal;
int? seed = null;
string? outputPath = null;

for (int i = 0; i < args.Length; i++)
{
    string arg = args[i];
    string? value = i + 1 < args.Length ? args[i + 1] : null;
    switch (arg)
    {
        case "--games" when int.TryParse(value, out int parsedGames):
            games = parsedGames;
            i++;
            break;
        case "--variant" when Enum.TryParse<SheetVariant>(value, true, out var parsedVariant):
            variant = parsedVariant;
            i++;
            break;
        case "--dice" when int.TryParse(value, out int parsedDice):
            diceCount = parsedDice;
            i++;
            break;
        case "--difficulty" when Enum.TryParse<BotDifficulty>(value, true, out var parsedDifficulty):
            difficulty = parsedDifficulty;
            i++;
            break;
        case "--seed" when int.TryParse(value, out int parsedSeed):
            seed = parsedSeed;
            i++;
            break;
        case "--out" when value is not null:
            outputPath = value;
            i++;
            break;
    }
}

// Self-play uses the same experience model that the in-game bot persists.
// Normal/Hard use it directly in MoveValue; Expert/Master still use rollouts.
string experiencePath = outputPath ?? Path.Combine(
    Environment.CurrentDirectory, "bot-experience.json");
string fullExperiencePath = Path.GetFullPath(experiencePath);
string? experienceDir = Path.GetDirectoryName(fullExperiencePath);
if (!string.IsNullOrEmpty(experienceDir)) Directory.CreateDirectory(experienceDir);

var store = new JsonBotExperienceStore(fullExperiencePath);
var advisor = new BotAdvisor(GameRuleset.Default, store)
{
    Difficulty = difficulty
};

var service = new GameService(
    new InMemoryGameRepository(),
    new NullLeaderboardService(),
    new NoOpAnalyticsService(),
    GameRuleset.Default,
    experience: store,
    random: seed.HasValue ? new Random(seed.Value) : null);

Console.WriteLine(
    $"Self-play training: {games} games, variant={variant}, dice={diceCount}, " +
    $"difficulty={difficulty}, seed={(seed?.ToString(CultureInfo.InvariantCulture) ?? "random")}, " +
    $"out={fullExperiencePath}");

var watch = Stopwatch.StartNew();
int completed = 0;
long trainerTotal = 0;
long botTotal = 0;
int trainerWins = 0;
int botWins = 0;
int draws = 0;

for (int gameIndex = 0; gameIndex < games; gameIndex++)
{
    var game = await service.StartGameAsync(new StartGameCommand(
        GameMode.VersusComputer,
        new[] { "Trainer", "SelfPlay" },
        variant,
        diceCount));

    int guard = 0;
    while (!game.IsGameOver && guard++ < 1000)
    {
        int player = game.CurrentPlayerIndex;
        if (game.RollNumber == 0)
        {
            game = await service.RollDiceAsync(game.Id, player);
            continue;
        }

        if (game.Phase == RollPhase.AfterFirstRoll && game.AnnouncedRow is null)
        {
            var announcementMoves = await service.GetAvailableMovesAsync(game.Id, player);
            var candidates = await service.GetAnnouncementCandidatesAsync(game.Id, player);
            var row = advisor.ChooseAnnouncement(game, announcementMoves, candidates);
            if (row.HasValue)
            {
                game = await service.AnnounceAsync(game.Id, player, row.Value);
                continue;
            }
        }

        var moves = await service.GetAvailableMovesAsync(game.Id, player);
        if (moves.Count == 0)
            throw new InvalidOperationException($"No legal move in self-play game {gameIndex + 1}.");

        if (game.RollNumber >= game.MaxRollsPerTurn || advisor.ShouldFinishTurn(game, moves))
        {
            var move = advisor.ChooseMove(game, moves)
                ?? throw new InvalidOperationException($"Bot returned no move in self-play game {gameIndex + 1}.");
            game = await service.WriteScoreAsync(game.Id, player, move.Column, move.Row);
            continue;
        }

        foreach (int dieIndex in advisor.ChooseDiceToHold(game, moves))
            game = await service.ToggleHoldAsync(game.Id, player, dieIndex);

        game = await service.RollDiceAsync(game.Id, player);
    }

    if (!game.IsGameOver)
        throw new InvalidOperationException($"Self-play game {gameIndex + 1} did not finish.");

    completed++;
    int trainerScore = game.Players[0].Scoresheet.FinalScore ?? 0;
    int botScore = game.Players[1].Scoresheet.FinalScore ?? 0;
    trainerTotal += trainerScore;
    botTotal += botScore;
    if (trainerScore > botScore) trainerWins++;
    else if (botScore > trainerScore) botWins++;
    else draws++;

    await service.DeleteGameAsync(game.Id);
}

watch.Stop();
Console.WriteLine(
    $"Completed {completed} self-play games in {watch.Elapsed.TotalMinutes:F1} min; " +
    $"Trainer wins {trainerWins}, SelfPlay wins {botWins}, draws {draws}; " +
    $"avg Trainer {(completed == 0 ? 0 : (double)trainerTotal / completed):F1}, " +
    $"SelfPlay {(completed == 0 ? 0 : (double)botTotal / completed):F1}; " +
    $"experience entries ready for next training run.");
Console.WriteLine($"Experience file: {fullExperiencePath}");

internal sealed class NullLeaderboardService : ILeaderboardService
{
    public Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(int columnCount, int? count = null) =>
        Task.FromResult<IReadOnlyList<LeaderboardEntryDto>>(Array.Empty<LeaderboardEntryDto>());

    public Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(LeaderboardFilter filter, int? count = null) =>
        Task.FromResult<IReadOnlyList<LeaderboardEntryDto>>(Array.Empty<LeaderboardEntryDto>());

    public Task<bool> IsHighScoreAsync(int columnCount, int score) => Task.FromResult(false);

    public Task<bool> SubmitScoreAsync(int columnCount, string participants, int score) => Task.FromResult(true);

    public Task<bool> SubmitScoreAsync(int columnCount, Guid gameId, string participants, int score) => Task.FromResult(true);

    public Task<bool> SubmitScoreAsync(Guid gameId, string participants, int score, int columnCount, int diceCount, GameMode mode) => Task.FromResult(true);

    public Task ClearScoresAsync(int columnCount) => Task.CompletedTask;
}
