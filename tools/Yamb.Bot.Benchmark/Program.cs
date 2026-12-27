using System.Diagnostics;
using System.Globalization;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Application.Services;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;
using Yamb.Infrastructure.Persistence;

int games = 100;
SheetVariant variant = SheetVariant.Seven;
int diceCount = 6;
int? expertBudget = null;
int? masterBudget = null;
string? outputPath = null;
int? seed = null;
bool fixedRollouts = false;
int auditEvery = 0;
int auditBudgetMs = 100;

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
        case "--expert-budget" when int.TryParse(value, out int parsedExpertBudget):
            expertBudget = parsedExpertBudget;
            i++;
            break;
        case "--master-budget" when int.TryParse(value, out int parsedMasterBudget):
            masterBudget = parsedMasterBudget;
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
        case "--fixed-rollouts":
            fixedRollouts = true;
            break;
        case "--audit-every" when int.TryParse(value, out int parsedAuditEvery):
            auditEvery = Math.Max(0, parsedAuditEvery);
            i++;
            break;
        case "--audit-budget" when int.TryParse(value, out int parsedAuditBudget):
            auditBudgetMs = Math.Max(1, parsedAuditBudget);
            i++;
            break;
    }
}

if (fixedRollouts)
{
    // Negative budget disables the wall-clock cutoff, so each bot runs its
    // full deterministic rollout count. Useful for reproducible seed-based runs.
    expertBudget = -1;
    masterBudget = -1;
}

var expert = new BotAdvisor(GameRuleset.Default)
{
    Difficulty = BotDifficulty.Expert,
    TimeBudgetOverrideMs = expertBudget
};
var master = new BotAdvisor(GameRuleset.Default)
{
    Difficulty = BotDifficulty.Master,
    TimeBudgetOverrideMs = masterBudget
};

var service = new GameService(
    new InMemoryGameRepository(),
    new NullLeaderboardService(),
    new NoOpAnalyticsService(),
    GameRuleset.Default,
    random: seed.HasValue ? new Random(seed.Value) : null);

string header =
    $"Benchmark: {games} games, variant={variant}, dice={diceCount}, seed={(seed?.ToString(CultureInfo.InvariantCulture) ?? "random")}, " +
    $"fixedRollouts={(fixedRollouts ? "true" : "false")}, " +
    $"expertBudget={(expertBudget?.ToString(CultureInfo.InvariantCulture) ?? "default")}ms, " +
    $"masterBudget={(masterBudget?.ToString(CultureInfo.InvariantCulture) ?? "default")}ms, " +
    $"auditEvery={(auditEvery > 0 ? auditEvery.ToString(CultureInfo.InvariantCulture) : "off")}";

Console.WriteLine(header);

StreamWriter? writer = null;
if (outputPath is not null)
{
    string fullOutputPath = Path.GetFullPath(outputPath);
    string? outputDirectory = Path.GetDirectoryName(fullOutputPath);
    if (!string.IsNullOrEmpty(outputDirectory))
        Directory.CreateDirectory(outputDirectory);
    writer = new StreamWriter(fullOutputPath);
}

await using (writer)
{
    if (writer is not null)
        await writer.WriteLineAsync(header);

    int expertWins = 0;
    int masterWins = 0;
    int draws = 0;
    long expertTotal = 0;
    long masterTotal = 0;
    int completed = 0;
    int auditDecisionCounter = 0;
    int auditCount = 0;
    int auditExpertCount = 0;
    int auditMasterCount = 0;
    double auditExpertRegret = 0;
    double auditMasterRegret = 0;
    double auditRegretSum = 0;
    double auditRegretMax = 0;
    int auditLostWithRegret = 0;
    var auditRegrets = new List<double>();
    var stopwatch = Stopwatch.StartNew();
    var gameTimes = new List<long>(games);

    for (int gameIndex = 0; gameIndex < games; gameIndex++)
    {
        bool expertFirst = gameIndex % 2 == 0;
        BotAdvisor[] bots = expertFirst ? new[] { expert, master } : new[] { master, expert };
        string[] names = expertFirst ? new[] { "Expert", "Master" } : new[] { "Master", "Expert" };
        var gameAudits = new List<(int Player, double Regret)>();

        var game = await service.StartGameAsync(new StartGameCommand(
            GameMode.TwoPlayer,
            names,
            variant,
            diceCount));

        var gameWatch = Stopwatch.StartNew();
        int guard = 0;
        while (!game.IsGameOver && guard++ < 1000)
        {
            int player = game.CurrentPlayerIndex;
            var bot = bots[player];

            if (game.RollNumber == 0)
            {
                game = await service.RollDiceAsync(game.Id, player);
                continue;
            }

            if (game.Phase == RollPhase.AfterFirstRoll && game.AnnouncedRow is null)
            {
                var announcementMoves = await service.GetAvailableMovesAsync(game.Id, player);
                var candidates = await service.GetAnnouncementCandidatesAsync(game.Id, player);
                var row = bot.ChooseAnnouncement(game, announcementMoves, candidates);
                if (row.HasValue)
                {
                    game = await service.AnnounceAsync(game.Id, player, row.Value);
                    continue;
                }
            }

            var moves = await service.GetAvailableMovesAsync(game.Id, player);
            if (moves.Count == 0)
            {
                throw new InvalidOperationException(
                    $"No legal move for player {player} in game {gameIndex + 1} at roll {game.RollNumber}.");
            }

            if (game.RollNumber >= game.MaxRollsPerTurn || bot.ShouldFinishTurn(game, moves))
            {
                var move = bot.ChooseMove(game, moves)
                    ?? throw new InvalidOperationException($"Bot returned no move in game {gameIndex + 1}.");

                if (auditEvery > 0)
                {
                    auditDecisionCounter++;
                    if (auditDecisionCounter % auditEvery == 0)
                    {
                        var audit = bot.AuditMove(game, moves, move, auditBudgetMs, 6);
                        if (audit is not null)
                            gameAudits.Add((player, audit.Regret));
                    }
                }

                game = await service.WriteScoreAsync(game.Id, player, move.Column, move.Row);
                continue;
            }

            foreach (int dieIndex in bot.ChooseDiceToHold(game, moves))
                game = await service.ToggleHoldAsync(game.Id, player, dieIndex);

            game = await service.RollDiceAsync(game.Id, player);
        }

        if (!game.IsGameOver)
            throw new InvalidOperationException($"Game {gameIndex + 1} did not finish.");

        gameWatch.Stop();
        gameTimes.Add(gameWatch.ElapsedMilliseconds);

        int expertIndex = expertFirst ? 0 : 1;
        int masterIndex = expertFirst ? 1 : 0;
        int expertScore = game.Players[expertIndex].Scoresheet.FinalScore ?? 0;
        int masterScore = game.Players[masterIndex].Scoresheet.FinalScore ?? 0;

        completed++;
        expertTotal += expertScore;
        masterTotal += masterScore;
        if (expertScore > masterScore) expertWins++;
        else if (masterScore > expertScore) masterWins++;
        else draws++;

        foreach (var (auditPlayer, regret) in gameAudits)
        {
            string botName = names[auditPlayer];
            auditCount++;
            auditRegretSum += regret;
            auditRegretMax = Math.Max(auditRegretMax, regret);
            auditRegrets.Add(regret);

            if (botName == "Expert")
            {
                auditExpertCount++;
                auditExpertRegret += regret;
            }
            else
            {
                auditMasterCount++;
                auditMasterRegret += regret;
            }

            bool lost = botName == "Expert" ? masterScore > expertScore : expertScore > masterScore;
            if (lost && regret > 5)
                auditLostWithRegret++;
        }

        string line =
            $"Game {gameIndex + 1,3}/{games}: Expert {expertScore,4} - Master {masterScore,4} " +
            $"({(expertScore > masterScore ? "Expert" : masterScore > expertScore ? "Master" : "Draw")}), " +
            $"{gameWatch.ElapsedMilliseconds / 1000.0:F1}s";
        Console.WriteLine(line);
        if (writer is not null) await writer.WriteLineAsync(line);

        await service.DeleteGameAsync(game.Id);
    }

    stopwatch.Stop();
    gameTimes.Sort();
    string summary =
        $"Completed {completed} games in {stopwatch.Elapsed.TotalMinutes:F1} min; " +
        $"Expert wins {expertWins}, Master wins {masterWins}, draws {draws}; " +
        $"avg score Expert {(completed == 0 ? 0 : (double)expertTotal / completed):F1}, " +
        $"Master {(completed == 0 ? 0 : (double)masterTotal / completed):F1}, " +
        $"avg diff (Master-Expert) {(completed == 0 ? 0 : (double)(masterTotal - expertTotal) / completed):F1}; " +
        $"median game {gameTimes[gameTimes.Count / 2] / 1000.0:F1}s";

    if (auditEvery > 0)
    {
        auditRegrets.Sort();
        double p95 = auditRegrets.Count == 0
            ? 0
            : auditRegrets[Math.Min(auditRegrets.Count - 1, (int)Math.Floor(auditRegrets.Count * 0.95))];
        summary +=
            $" | Audit: {auditCount} decisions " +
            $"(Expert {auditExpertCount}, avg {(auditExpertCount == 0 ? 0 : auditExpertRegret / auditExpertCount):F2}; " +
            $"Master {auditMasterCount}, avg {(auditMasterCount == 0 ? 0 : auditMasterRegret / auditMasterCount):F2}), " +
            $"mean regret {(auditCount == 0 ? 0 : auditRegretSum / auditCount):F2}, p95 {p95:F2}, max {auditRegretMax:F2}, " +
            $"lost-game decisions with regret>5: {auditLostWithRegret}";
    }

    Console.WriteLine(summary);
    if (writer is not null)
    {
        await writer.WriteLineAsync(summary);
        await writer.FlushAsync();
    }
}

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
