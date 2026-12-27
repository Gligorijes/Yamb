using System.Diagnostics;
using Yamb.Application.DTOs;
using Yamb.Application.Models;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;
using Yamb.Domain.Exceptions;
using Yamb.Domain.Rules;
using Yamb.Domain.Services;
using Yamb.Domain.Snapshots;
using Yamb.Domain.ValueObjects;

namespace Yamb.Application.Services;

public sealed partial class BotAdvisor
{
    private int RolloutBudgetMs => TimeBudgetOverrideMs
        ?? (Difficulty == BotDifficulty.Master ? 1500 : 500);
    private int MoveCandidates => Difficulty == BotDifficulty.Master ? 16 : 10;
    private int MoveRollouts => Difficulty == BotDifficulty.Master ? 80 : 40;
    private int AnnouncementRollouts => Difficulty == BotDifficulty.Master ? 32 : 16;

    private bool BudgetReached(Stopwatch deadline) =>
        RolloutBudgetMs >= 0 && deadline.ElapsedMilliseconds >= RolloutBudgetMs;

    private AvailableMoveDto? ChooseMoveWithRollouts(
        GameDto game,
        IReadOnlyList<AvailableMoveDto> moves,
        GameRuleset rules)
    {
        if (moves.Count == 0) return null;

        var engine = new ScoringEngine(rules);
        var candidates = moves
            .OrderByDescending(move => MoveValue(
                game,
                engine,
                rules,
                move,
                move.PreviewScore,
                BonusDelta(game, engine, move, move.PreviewScore)))
            .Take(MoveCandidates)
            .ToList();

        var totals = new double[candidates.Count];
        var counts = new int[candidates.Count];
        var deadline = Stopwatch.StartNew();
        int seed = StableSeed(game);

        Parallel.For(0, candidates.Count, i =>
        {
            var move = candidates[i];
            for (int round = 0; round < MoveRollouts; round++)
            {
                if (BudgetReached(deadline)) break;

                try
                {
                    // Common random numbers: every candidate sees the same dice
                    // stream in a given round, which sharply reduces comparison noise.
                    var clone = CloneGame(game, rules, seed + round * 7919);
                    clone.WriteScore(move.Column, move.Row);
                    totals[i] += SimulateScore(
                        clone,
                        rules,
                        game.CurrentPlayerIndex);
                    counts[i]++;
                }
                catch (Exception ex) when (ex is DomainException or ArgumentException or InvalidOperationException)
                {
                    // A candidate that cannot be applied is not a candidate.
                }
            }
        });

        AvailableMoveDto? best = null;
        double bestValue = double.NegativeInfinity;
        for (int i = 0; i < candidates.Count; i++)
        {
            if (counts[i] == 0) continue;
            double average = totals[i] / counts[i];
            if (average > bestValue)
            {
                bestValue = average;
                best = candidates[i];
            }
        }

        return best ?? candidates[0];
    }

    /// <summary>
    /// Independent rollout estimate of the regret of a chosen move against all
    /// legal moves. Used by the benchmark/audit tool; it does not mutate the game
    /// and does not record bot experience.
    /// </summary>
    public BotMoveAudit? AuditMove(
        GameDto game,
        IReadOnlyList<AvailableMoveDto> moves,
        AvailableMoveDto chosen,
        int budgetMs = 100,
        int rollouts = 8)
    {
        if (moves.Count == 0 || budgetMs <= 0 || rollouts <= 0) return null;

        int chosenIndex = -1;
        for (int i = 0; i < moves.Count; i++)
        {
            if (moves[i].Equals(chosen))
            {
                chosenIndex = i;
                break;
            }
        }

        if (chosenIndex < 0) return null;

        var rules = RulesFor(game);
        var totals = new double[moves.Count];
        var counts = new int[moves.Count];
        var deadline = Stopwatch.StartNew();
        int seed = StableSeed(game);

        Parallel.For(0, moves.Count, i =>
        {
            var move = moves[i];
            for (int round = 0; round < rollouts; round++)
            {
                if (deadline.ElapsedMilliseconds >= budgetMs) break;
                try
                {
                    var clone = CloneGame(game, rules, seed + round * 7919);
                    clone.WriteScore(move.Column, move.Row);
                    totals[i] += SimulateScore(clone, rules, game.CurrentPlayerIndex);
                    counts[i]++;
                }
                catch (Exception ex) when (ex is DomainException or ArgumentException or InvalidOperationException)
                {
                    // Ignore candidates that cannot be simulated.
                }
            }
        });

        if (counts[chosenIndex] == 0) return null;

        double chosenValue = totals[chosenIndex] / counts[chosenIndex];
        double bestValue = chosenValue;
        int bestIndex = chosenIndex;
        for (int i = 0; i < moves.Count; i++)
        {
            if (counts[i] == 0) continue;
            double average = totals[i] / counts[i];
            if (average > bestValue)
            {
                bestValue = average;
                bestIndex = i;
            }
        }

        return new BotMoveAudit(
            chosen,
            moves[bestIndex],
            chosenValue,
            bestValue,
            Math.Max(0, bestValue - chosenValue),
            counts[chosenIndex],
            counts[bestIndex]);
    }

    private Row? ChooseAnnouncementWithRollouts(
        GameDto game,
        IReadOnlyList<AvailableMoveDto> candidates,
        GameRuleset rules)
    {
        if (candidates.Count == 0) return null;

        var available = candidates
            .Where(candidate => !IsFilled(game, candidate.Column, candidate.Row))
            .ToList();
        if (available.Count == 0) return null;

        var totals = new double[available.Count + 1];
        var counts = new int[available.Count + 1];
        var deadline = Stopwatch.StartNew();
        int seed = StableSeed(game);

        // Index 0 is the "do not announce" baseline.
        Parallel.For(0, available.Count + 1, i =>
        {
            for (int round = 0; round < AnnouncementRollouts; round++)
            {
                if (BudgetReached(deadline)) break;

                try
                {
                    var clone = CloneGame(game, rules, seed + round * 7919);
                    if (i > 0)
                    {
                        clone.Announce(available[i - 1].Row);
                    }

                    totals[i] += SimulateScore(
                        clone,
                        rules,
                        game.CurrentPlayerIndex,
                        skipAnnouncementOnCurrentTurn: i == 0);
                    counts[i]++;
                }
                catch (Exception ex) when (ex is DomainException or ArgumentException or InvalidOperationException)
                {
                    // Ignore impossible announcement candidates.
                }
            }
        });

        double baseline = counts[0] == 0 ? double.NegativeInfinity : totals[0] / counts[0];
        Row? best = null;
        double bestValue = baseline;
        for (int i = 1; i <= available.Count; i++)
        {
            if (counts[i] == 0) continue;
            double average = totals[i] / counts[i];
            if (average > bestValue + 0.0001)
            {
                bestValue = average;
                best = available[i - 1].Row;
            }
        }

        return best;
    }

    private static YambGame CloneGame(GameDto game, GameRuleset rules, int seed)
    {
        var players = game.Players
            .Select(player => new PlayerSnapshot(
                player.Name,
                player.Scoresheet.Cells
                    .SelectMany(column => column.Value.Select(cell =>
                        new CellSnapshot(column.Key, cell.Key, cell.Value)))
                    .ToList()))
            .ToList();

        var dice = game.Dice.Dice
            .Select(die => new Die(die.Value, die.IsHeld))
            .ToList();

        var snapshot = new GameSnapshot(
            game.Id,
            game.Mode,
            game.CurrentPlayerIndex,
            players,
            dice,
            game.RollNumber,
            game.AnnouncedRow,
            game.AllDiceThrownThisRoll,
            game.Columns,
            game.LastAnnouncementRow,
            game.LastAnnouncementPlayerIndex,
            game.Dice.Dice.Count);

        return YambGame.FromSnapshot(snapshot, rules, new Random(seed));
    }

    private static double SimulateScore(
        YambGame game,
        GameRuleset rules,
        int botIndex,
        bool skipAnnouncementOnCurrentTurn = false)
    {
        int guard = 0;
        bool skipAnnouncement = skipAnnouncementOnCurrentTurn;
        while (!game.IsGameOver && guard++ < 500)
        {
            try
            {
                PlayTurn(game, rules, skipAnnouncement);
            }
            catch (DomainException)
            {
                // A simulated policy can hit an illegal edge case in an exotic
                // sheet; score the position reached so far instead of aborting.
                break;
            }
            finally
            {
                skipAnnouncement = false;
            }
        }

        int own = game.Players[botIndex].Scoresheet.FinalScore
            ?? game.Players[botIndex].Scoresheet.CurrentScore;

        if (game.Mode == GameMode.SinglePlayer || game.Players.Count < 2)
            return own;

        int opponent = game.Players
            .Where((_, index) => index != botIndex)
            .Select(player => player.Scoresheet.FinalScore ?? player.Scoresheet.CurrentScore)
            .DefaultIfEmpty(0)
            .Max();

        return own - opponent;
    }

    private static void PlayTurn(
        YambGame game,
        GameRuleset rules,
        bool skipAnnouncement = false)
    {
        if (game.RollNumber == 0)
            game.Roll();

        if (!skipAnnouncement &&
            game.Phase == RollPhase.AfterFirstRoll &&
            game.AnnouncedRow is null &&
            game.Columns.Contains(Column.Announcement))
        {
            var announcement = ChooseAnnouncementForRollout(game, rules);
            if (announcement.HasValue)
                game.Announce(announcement.Value);
        }

        for (int step = 0; step < 4; step++)
        {
            var moves = GetMoves(game);
            if (moves.Count == 0)
            {
                if (game.RollNumber < rules.MaxRollsPerTurn)
                {
                    game.Roll();
                    continue;
                }

                return;
            }

            if (game.AnnouncedRow.HasValue)
            {
                var announced = moves.FirstOrDefault(move =>
                    move.Column == Column.Announcement &&
                    move.Row == game.AnnouncedRow.Value);
                if (announced is not null)
                {
                    game.WriteScore(announced.Column, announced.Row);
                    return;
                }
            }

            var best = moves
                .OrderByDescending(move => FastMoveValue(game, move, rules))
                .First();

            if (game.RollNumber >= rules.MaxRollsPerTurn ||
                ShouldStopRollout(game, best, rules))
            {
                game.WriteScore(best.Column, best.Row);
                return;
            }

            var holds = ChooseHolds(game, best.Row, rules);
            foreach (int index in holds)
                game.ToggleHold(index);

            game.Roll();
        }

        var fallback = GetMoves(game);
        if (fallback.Count > 0)
        {
            var move = fallback[0];
            game.WriteScore(move.Column, move.Row);
        }
    }

    private static IReadOnlyList<AvailableMoveDto> GetMoves(YambGame game)
    {
        var moves = new List<AvailableMoveDto>();
        var context = new TurnContext(
            game.Phase,
            game.AnnouncedRow,
            game.AllDiceThrownThisRoll,
            game.DirectedRow,
            game.ObligatoryUnlocked);

        foreach (var column in game.Columns)
        {
            var cells = game.CurrentPlayer.Scoresheet.GetColumnCells(column);
            foreach (var row in ColumnValidator.GetAvailableRows(column, cells, context))
            {
                int score = game.PreviewScore(row);
                if (column == Column.Maximum && score != game.GetMaximumScore(row))
                    continue;

                moves.Add(new AvailableMoveDto(column, row, score));
            }
        }

        return moves;
    }

    private static Row? ChooseAnnouncementForRollout(YambGame game, GameRuleset rules)
    {
        var cells = game.CurrentPlayer.Scoresheet.GetColumnCells(Column.Announcement);
        Row? bestRow = null;
        double bestValue = double.NegativeInfinity;

        foreach (var row in Enum.GetValues<Row>())
        {
            if (cells.TryGetValue(row, out var value) && value.HasValue) continue;

            double valueScore = game.PreviewScore(row) + game.GetMaximumScore(row) * 0.25;
            if (valueScore > bestValue)
            {
                bestValue = valueScore;
                bestRow = row;
            }
        }

        return bestRow;
    }

    private static bool ShouldStopRollout(
        YambGame game,
        AvailableMoveDto best,
        GameRuleset rules)
    {
        if (game.RollNumber >= rules.MaxRollsPerTurn) return true;
        if (game.AnnouncedRow.HasValue) return true;

        int maximum = game.GetMaximumScore(best.Row);
        if (best.PreviewScore >= maximum * 0.75) return true;
        if (best.PreviewScore >= 30) return true;
        if (game.RollNumber >= 2 && best.PreviewScore >= 18) return true;

        return false;
    }

    private static double FastMoveValue(
        YambGame game,
        AvailableMoveDto move,
        GameRuleset rules)
    {
        var sheet = game.CurrentPlayer.Scoresheet;
        var cells = sheet.GetColumnCells(move.Column);
        int score = move.PreviewScore;
        double value = score;

        int filledInColumn = 0;
        int numberSum = 0;
        int numbersRemaining = 0;
        foreach (var row in Enum.GetValues<Row>())
        {
            bool isFilled = cells.TryGetValue(row, out int? cellValue) && cellValue.HasValue;
            if (isFilled) filledInColumn++;
            if (row is >= Row.Ones and <= Row.Sixes)
            {
                if (isFilled) numberSum += cellValue ?? 0;
                else numbersRemaining++;
            }
        }

        if (move.Row is >= Row.Ones and <= Row.Sixes)
        {
            bool alreadyFilled = cells.TryGetValue(move.Row, out int? existing) && existing.HasValue;
            if (!alreadyFilled)
            {
                numberSum += score;
                numbersRemaining = Math.Max(0, numbersRemaining - 1);
            }

            if (numbersRemaining == 0)
            {
                value += numberSum >= rules.NumbersBonusThreshold ? 1.5 : -1.5;
            }
            else
            {
                double needed = Math.Max(0, rules.NumbersBonusThreshold - numberSum) / numbersRemaining;
                double alignment = (score - needed) / Math.Max(1.0, rules.ScoringDiceCount);
                value += Math.Clamp(alignment, -3, 5) * (numbersRemaining <= 2 ? 1.3 : 0.8);
            }
        }

        if (move.Row is Row.Max or Row.Min or Row.Ones)
        {
            double ones = move.Row == Row.Ones
                ? score
                : cells.TryGetValue(Row.Ones, out int? onesValue) && onesValue.HasValue ? onesValue.Value : 0;
            int max = move.Row == Row.Max
                ? score
                : cells.TryGetValue(Row.Max, out int? maxValue) && maxValue.HasValue
                    ? maxValue.Value
                    : rules.ScoringDiceCount * 6 - 4;
            int min = move.Row == Row.Min
                ? score
                : cells.TryGetValue(Row.Min, out int? minValue) && minValue.HasValue
                    ? minValue.Value
                    : rules.ScoringDiceCount + 4;
            double weight = move.Row switch
            {
                Row.Max => 0.22,
                Row.Min => 0.24,
                Row.Ones => 0.08,
                _ => 0
            };
            value += Math.Max(0, max - min) * Math.Max(0, ones) * weight * 0.6;
        }

        int remainingTurns = Math.Max(1, sheet.TotalCellCount - sheet.FilledCellCount);
        int columnEmpty = Math.Max(0, Enum.GetValues<Row>().Length - filledInColumn);
        double urgency = Math.Clamp((double)columnEmpty / remainingTurns, 0, 2.5);

        value += move.Column switch
        {
            Column.Free => -6,
            Column.Maximum => 5 + urgency,
            Column.Announcement => 6 + urgency,
            Column.Hand => 3 + urgency,
            Column.Directed => 2,
            Column.Obligatory => 2,
            _ => 1 + urgency
        };

        if (score == 0)
            value -= move.Row == Row.Yamb ? 20 : 12;

        if (move.Row is Row.Yamb or Row.FourOfAKind or Row.FullHouse or Row.Straight)
            value += score * 0.15;

        return value;
    }

    private static IReadOnlyList<int> ChooseHolds(
        YambGame game,
        Row target,
        GameRuleset rules)
    {
        var dice = game.CurrentDice.Dice;
        var desired = new bool[dice.Count];

        switch (target)
        {
            case >= Row.Ones and <= Row.Sixes:
                {
                    int face = (int)target;
                    for (int i = 0; i < dice.Count; i++)
                        if (dice[i].Value == face)
                            desired[i] = true;
                    break;
                }
            case Row.Max:
                {
                    foreach (int index in dice
                        .Select((die, index) => (die, index))
                        .OrderByDescending(pair => pair.die.Value)
                        .Take(rules.ScoringDiceCount)
                        .Select(pair => pair.index))
                    {
                        desired[index] = true;
                    }
                    break;
                }
            case Row.Min:
                {
                    foreach (int index in dice
                        .Select((die, index) => (die, index))
                        .OrderBy(pair => pair.die.Value)
                        .Take(rules.ScoringDiceCount)
                        .Select(pair => pair.index))
                    {
                        desired[index] = true;
                    }
                    break;
                }
            case Row.Straight:
                {
                    var distinct = dice
                        .Select((die, index) => (die.Value, index))
                        .GroupBy(pair => pair.Value)
                        .OrderBy(group => group.Key)
                        .ToList();

                    if (distinct.Count >= 4)
                    {
                        foreach (var group in distinct)
                            desired[group.First().index] = true;
                    }
                    else
                    {
                        var mostCommon = dice
                            .GroupBy(die => die.Value)
                            .OrderByDescending(group => group.Count())
                            .ThenByDescending(group => group.Key)
                            .First();
                        for (int i = 0; i < dice.Count; i++)
                            if (dice[i].Value == mostCommon.Key)
                                desired[i] = true;
                    }
                    break;
                }
            default:
                {
                    var mostCommon = dice
                        .GroupBy(die => die.Value)
                        .OrderByDescending(group => group.Count())
                        .ThenByDescending(group => group.Key)
                        .First();
                    for (int i = 0; i < dice.Count; i++)
                        if (dice[i].Value == mostCommon.Key)
                            desired[i] = true;
                    break;
                }
        }

        // Rolling with every die held is a no-op; always leave one die free.
        if (desired.All(held => held) && desired.Length > 0)
            desired[0] = false;

        return Enumerable.Range(0, dice.Count)
            .Where(index => desired[index] != dice[index].IsHeld)
            .OrderBy(index => dice[index].IsHeld ? 0 : 1)
            .ToList();
    }

    private static int StableSeed(GameDto game)
    {
        unchecked
        {
            // Seed from the game state, not the random game id, so benchmarks
            // and tests with a seeded dice stream are reproducible.
            int hash = 17;
            hash = hash * 31 + game.CurrentPlayerIndex;
            hash = hash * 31 + game.RollNumber;
            hash = hash * 31 + (game.AnnouncedRow.HasValue ? (int)game.AnnouncedRow.Value : 0);
            hash = hash * 31 + game.Players[game.CurrentPlayerIndex].Scoresheet.FilledCells;
            foreach (var die in game.Dice.Dice)
                hash = hash * 31 + die.Value * 7 + (die.IsHeld ? 1 : 0);
            return hash;
        }
    }
}

public sealed record BotMoveAudit(
    AvailableMoveDto Chosen,
    AvailableMoveDto Best,
    double ChosenValue,
    double BestValue,
    double Regret,
    int ChosenSamples,
    int BestSamples);
