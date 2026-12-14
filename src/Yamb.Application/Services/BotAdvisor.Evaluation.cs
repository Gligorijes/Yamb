using System.Collections.Concurrent;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;
using Yamb.Domain.Services;

namespace Yamb.Application.Services;

public sealed partial class BotAdvisor : IBotAdvisor
{
    private static IReadOnlyList<AvailableMoveDto> BuildCandidates(
        GameDto game,
        IReadOnlyList<AvailableMoveDto> moves,
        Row? announcedRow)
    {
        var candidates = moves.ToList();
        if (announcedRow.HasValue || !game.Columns.Contains(Column.Maximum))
            return candidates;
        if (!game.Players[game.CurrentPlayerIndex].Scoresheet.Cells.TryGetValue(
                Column.Maximum,
                out var cells))
            return candidates;

        foreach (var row in Enum.GetValues<Row>())
        {
            if (cells.TryGetValue(row, out var filled) && filled.HasValue) continue;
            if (candidates.Any(move => move.Column == Column.Maximum && move.Row == row)) continue;
            candidates.Add(new AvailableMoveDto(Column.Maximum, row, 0));
        }

        return candidates;
    }

    private static IReadOnlyList<int> DiceToToggle(GameDto game, int[] keptCounts)
    {
        var dice = game.Dice.Dice;
        var remaining = (int[])keptCounts.Clone();
        var desired = new bool[dice.Count];

        for (int i = 0; i < dice.Count; i++)
        {
            int face = Math.Clamp(dice[i].Value, 1, 6);
            if (remaining[face - 1] <= 0) continue;
            remaining[face - 1]--;
            desired[i] = true;
        }

        // Apply releases before new holds. This avoids a transient state where
        // the domain guard rejects a hold before a later release opens a move.
        return Enumerable.Range(0, dice.Count)
            .Where(index => desired[index] != dice[index].IsHeld)
            .OrderBy(index => dice[index].IsHeld ? 0 : 1)
            .ToList();
    }

    private static bool IsFilled(GameDto game, Column column, Row row) =>
        game.Players[game.CurrentPlayerIndex].Scoresheet.Cells.TryGetValue(column, out var cells) &&
        cells.TryGetValue(row, out var value) && value.HasValue;

    private double MoveValue(
        GameDto game,
        ScoringEngine engine,
        GameRuleset rules,
        AvailableMoveDto move,
        int score,
        int bonusDelta)
    {
        var sheet = game.Players[game.CurrentPlayerIndex].Scoresheet;
        double fill = sheet.TotalCells == 0 ? 1 : (double)sheet.FilledCells / sheet.TotalCells;
        double open = 1 - fill;
        int maximum = engine.GetMaximum(move.Row);
        bool numberRow = IsNumberRow(move.Row);
        bool free = move.Column == Column.Free;
        bool constrained = IsConstrainedColumn(move.Column);
        IReadOnlyDictionary<Row, int?>? cells = null;
        int columnFilled = 0;
        if (sheet.Cells.TryGetValue(move.Column, out var columnCells))
        {
            cells = columnCells;
            columnFilled = columnCells.Count(pair => pair.Value.HasValue);
        }

        int columnEmpty = Math.Max(0, Enum.GetValues<Row>().Length - columnFilled);
        // Each turn fills exactly one cell, so the remaining turn count is the
        // total number of empty cells, not the emptiest column.
        int remainingTurns = Math.Max(1, sheet.TotalCells - sheet.FilledCells);
        double columnUrgency = Math.Clamp((double)columnEmpty / remainingTurns, 0, 2.5);

        double value = score + bonusDelta;
        double regretWeight = numberRow ? 0.22 : move.Row switch
        {
            Row.Yamb => 0.4,
            Row.FourOfAKind => 0.3,
            Row.FullHouse or Row.Straight or Row.ThreeOfAKind => 0.22,
            _ => 0.06
        };
        value -= Math.Max(0, maximum - score) * regretWeight * (0.35 + 0.65 * open);
        if (score == 0) value -= (move.Row == Row.Yamb ? 20 : 12) * (0.5 + 0.5 * open);
        value -= TargetScorePenalty(move.Row, score, open, fill, engine, rules);

        if (numberRow) value += UpperBonusPotential(cells, move.Row, score, rules);
        if (move.Row is Row.Max or Row.Min or Row.Ones)
            value += MaxMinPotential(cells, move.Row, score, open, rules);
        if (IsHighCeilingRow(move.Row)) value += score * 0.06 * (0.5 + 0.5 * open);
        if (move.Row == Row.Straight && score >= rules.StraightThirdRoll && score > 0)
            value += 16 * (0.4 + 0.6 * open);

        double columnBias = move.Column switch
        {
            Column.Maximum => 3 + (columnFilled == 0 ? 2 : 0),
            Column.Announcement => 7 + (columnFilled == 0 ? 4 : 0),
            Column.Directed => 4,
            Column.Hand => 4,
            _ => 0
        };
        if (constrained)
        {
            columnBias += (columnFilled == 0 ? 9 : columnFilled <= 3 ? 6 :
                columnFilled >= 10 ? 4 + 2 * columnUrgency : 2) + 2 * columnUrgency;
        }
        if (free) columnBias = -11 + 15 * fill;

        if (IsHighCeilingRow(move.Row) && score < maximum * 0.6 &&
            columnFilled < 4 && !free)
            value -= 5 * open;

        return value + columnBias;
    }

    private static bool IsNumberRow(Row row) => row is >= Row.Ones and <= Row.Sixes;

    private static bool IsHighCeilingRow(Row row) =>
        row is Row.Yamb or Row.FourOfAKind or Row.FullHouse or Row.Straight;

    private static bool IsConstrainedColumn(Column column) =>
        column is Column.Downward or Column.Upward or Column.BothEnds or Column.MiddleOut
            or Column.Hand or Column.Directed or Column.Obligatory or Column.Announcement;

    private static double TargetScorePenalty(
        Row row,
        int score,
        double open,
        double fill,
        ScoringEngine engine,
        GameRuleset rules)
    {
        double early = Math.Clamp(1 - fill / 0.45, 0, 1);
        int scoringDice = rules.ScoringDiceCount;
        return row switch
        {
            Row.Min => Math.Max(0, score - (scoringDice + 4)) * 2.2 * (0.5 + 0.5 * open),
            Row.Max => Math.Max(0, (scoringDice * 6 - 4) - score) * 1.6 * (0.5 + 0.5 * open),
            Row.FullHouse => Math.Max(0, (engine.GetMaximum(row) - 10) - score) * 1.4 * (0.7 + 0.3 * open),
            Row.ThreeOfAKind => Math.Max(0, (engine.GetMaximum(row) - 6) - score) * 1.6 * (0.25 + 0.75 * early),
            _ => 0
        };
    }

    private static double UpperBonusPotential(
        IReadOnlyDictionary<Row, int?>? cells,
        Row row,
        int score,
        GameRuleset rules)
    {
        if (cells is null) return 0;

        int sum = 0;
        int remaining = 0;
        foreach (var candidate in Enum.GetValues<Row>())
        {
            if (!IsNumberRow(candidate)) continue;
            int? value = GetCell(cells, candidate);
            if (value.HasValue) sum += value.Value;
            else remaining++;
        }

        if (GetCell(cells, row) is null)
        {
            sum += score;
            remaining = Math.Max(0, remaining - 1);
        }

        if (remaining == 0)
            return sum >= rules.NumbersBonusThreshold ? 1.5 : -1.5;

        double needed = Math.Max(0, rules.NumbersBonusThreshold - sum) / remaining;
        double alignment = (score - needed) / Math.Max(1.0, rules.ScoringDiceCount);
        return Math.Clamp(alignment, -3, 5) * (remaining <= 2 ? 1.3 : 0.8);
    }

    private static double MaxMinPotential(
        IReadOnlyDictionary<Row, int?>? cells,
        Row row,
        int score,
        double open,
        GameRuleset rules)
    {
        if (cells is null) return 0;

        int scoringDice = rules.ScoringDiceCount;
        // An unfilled Ones cell is not worth four points; using a high default
        // made the bot over-value Max-Min potential.
        double ones = row == Row.Ones ? score : GetCell(cells, Row.Ones) ?? 0;
        int max = row == Row.Max ? score : GetCell(cells, Row.Max) ?? scoringDice * 6 - 4;
        int min = row == Row.Min ? score : GetCell(cells, Row.Min) ?? scoringDice + 4;
        double potential = Math.Max(0, max - min) * Math.Max(0, ones);
        double weight = row switch
        {
            Row.Max => 0.22,
            Row.Min => 0.24,
            Row.Ones => 0.08,
            _ => 0
        };
        return potential * weight * (0.6 + 0.4 * open);
    }

    private static int? GetCell(IReadOnlyDictionary<Row, int?> cells, Row row) =>
        cells.TryGetValue(row, out int? value) && value.HasValue ? value : null;

    private static int BonusDelta(
        GameDto game,
        ScoringEngine engine,
        AvailableMoveDto move,
        int score)
    {
        if (!game.Players[game.CurrentPlayerIndex].Scoresheet.Cells.TryGetValue(
                move.Column,
                out var cells))
            return 0;
        if (cells.TryGetValue(move.Row, out var existing) && existing.HasValue) return 0;

        int before = ColumnTotal(cells, engine);
        var updated = new Dictionary<Row, int?>(cells) { [move.Row] = score };
        int after = ColumnTotal(updated, engine);
        return after - before - score;
    }

    private static int ColumnTotal(
        IReadOnlyDictionary<Row, int?> cells,
        ScoringEngine engine)
    {
        var numberRows = new[] { Row.Ones, Row.Twos, Row.Threes, Row.Fours, Row.Fives, Row.Sixes };
        int numericSum = numberRows.Sum(row => cells.TryGetValue(row, out var value) ? value ?? 0 : 0);
        int total = engine.CalculateNumbersBonus(cells) ?? numericSum;

        if (engine.CalculateMaxMinBonus(cells) is int maxMin) total += maxMin;

        var combinationRows = new[]
        {
            Row.Straight, Row.ThreeOfAKind, Row.FullHouse, Row.FourOfAKind, Row.Yamb
        };
        foreach (var row in combinationRows)
            total += cells.TryGetValue(row, out var value) ? value ?? 0 : 0;

        return total;
    }

    private static IReadOnlyList<int> RowScores(
        int[] counts,
        int rollNumber,
        ScoringEngine engine,
        GameRuleset rules)
    {
        var key = (rules, rollNumber, string.Join('.', counts));
        return ScoreCache.GetOrAdd(key, _ =>
        {
            var values = ToValues(counts);
            var scores = new int[14];
            foreach (var row in Enum.GetValues<Row>())
                scores[(int)row] = engine.Calculate(values, row, rollNumber);
            return scores;
        });
    }

    private static int[] ToCounts(IEnumerable<int> values)
    {
        var counts = new int[6];
        foreach (int value in values)
            counts[Math.Clamp(value, 1, 6) - 1]++;
        return counts;
    }

    private static IReadOnlyList<int> ToValues(int[] counts)
    {
        var values = new List<int>();
        for (int face = 1; face <= counts.Length; face++)
            for (int i = 0; i < counts[face - 1]; i++)
                values.Add(face);
        return values;
    }

    private static IEnumerable<int[]> SubCounts(int[] counts)
    {
        IEnumerable<int[]> Enumerate(int face)
        {
            if (face == counts.Length)
            {
                yield return (int[])counts.Clone();
                yield break;
            }

            var current = new int[counts.Length];
            for (int value = 0; value <= counts[face]; value++)
            {
                current[face] = value;
                foreach (var rest in Enumerate(face + 1))
                {
                    rest[face] = value;
                    yield return rest;
                }
            }
        }

        return Enumerate(0);
    }

    private static double HoldPriority(int[] kept)
    {
        int maxCount = kept.Max();
        int maxFace = Array.IndexOf(kept, maxCount) + 1;
        int distinct = kept.Count(value => value > 0);
        double priority = 0;

        for (int face = 1; face <= kept.Length; face++)
            priority += kept[face - 1] * face;

        if (maxCount >= 5) priority += 60 + maxFace;
        else if (maxCount >= 4) priority += 28 + maxFace * 2;
        else if (maxCount >= 3) priority += 12 + maxFace;

        if (distinct >= 5) priority += 22;
        else if (distinct >= 4) priority += 8;

        return priority;
    }

    private static double TargetedHoldPriority(
        int[] kept,
        IReadOnlyList<AvailableMoveDto> candidates)
    {
        int maxCount = kept.Max();
        int maxFace = Array.IndexOf(kept, maxCount) + 1;
        int distinct = kept.Count(value => value > 0);
        double priority = HoldPriority(kept);

        if (candidates.Any(move => move.Row == Row.Straight))
        {
            if (distinct >= 5) priority += 32;
            else if (distinct >= 4) priority += 18;
        }

        if (candidates.Any(move => move.Row == Row.Yamb) && maxCount >= 4)
            priority += 20 + maxCount * maxFace;
        if (candidates.Any(move => move.Row == Row.FourOfAKind) && maxCount >= 4)
            priority += 12 + maxFace * 2;
        if (candidates.Any(move => move.Row == Row.ThreeOfAKind) && maxCount >= 3)
            priority += 8 + maxFace;
        if (candidates.Any(move => move.Row == Row.Ones)) priority += kept[0] * 4;
        if (candidates.Any(move => move.Row == Row.Max)) priority += kept[5] * 5;
        if (candidates.Any(move => move.Row == Row.Min))
            priority += kept[0] * 3 + kept[1] * 2;

        return priority;
    }

    private double ExperienceBonus(BotDecisionKind kind, string stateKey, string moveKey)
    {
        var value = _experience.Get(kind, stateKey, moveKey);
        if (value is null || value.Count <= 0) return 0;

        double sampleConfidence = value.Count / (value.Count + 8.0);
        double entryConfidence = value.Games > 0
            ? Math.Log(1 + value.Games) / Math.Log(9.0)
            : sampleConfidence;
        double training = Math.Clamp(
            Math.Log(1 + Math.Max(0, _experience.GamesCompleted)) / Math.Log(17.0),
            0,
            2);
        double kindWeight = kind switch
        {
            BotDecisionKind.Move => 1.0,
            BotDecisionKind.Hold => 0.85,
            BotDecisionKind.Announcement => 1.2,
            BotDecisionKind.StopRolling => 1.1,
            _ => 1.0
        };
        if (value.Count < 3 || value.Games <= 0) return 0;

        double confidence = Math.Min(sampleConfidence, entryConfidence) * training * kindWeight;
        return Math.Clamp(3.0 * confidence * value.Mean, -1.5, 1.5);
    }
}
