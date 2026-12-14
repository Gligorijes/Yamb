using System.Collections.Concurrent;
using System.Text;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;
using Yamb.Domain.Services;

namespace Yamb.Application.Services;

public sealed partial class BotAdvisor : IBotAdvisor
{
    private static readonly ConcurrentDictionary<int, IReadOnlyList<RollOutcome>> OutcomeCache = new();
    private static readonly ConcurrentDictionary<(int Count, int Limit), IReadOnlyList<RollOutcome>> SampledOutcomeCache = new();
    private static readonly ConcurrentDictionary<(GameRuleset Rules, int RollNumber, string Counts), IReadOnlyList<int>> ScoreCache = new();
    private readonly GameRuleset _rules;
    private readonly IBotExperienceStore _experience;
    private readonly object _planLock = new();
    private string? _planKey;
    private Plan? _plan;
    private BotDifficulty _planDifficulty;

    public BotDifficulty Difficulty { get; set; } = BotDifficulty.Hard;

    /// <summary>
    /// Optional per-decision rollout budget override (milliseconds). Used by
    /// benchmarks and tests; production uses the per-difficulty default.
    /// </summary>
    public int? TimeBudgetOverrideMs { get; set; }

    public BotAdvisor(GameRuleset? ruleset = null, IBotExperienceStore? experience = null)
    {
        _rules = ruleset ?? GameRuleset.Default;
        _experience = experience ?? NullBotExperienceStore.Instance;
    }

    public AvailableMoveDto? ChooseMove(GameDto game, IReadOnlyList<AvailableMoveDto> moves)
    {
        var rules = RulesFor(game);
        if (Difficulty is BotDifficulty.Expert or BotDifficulty.Master)
        {
            var rolloutChoice = ChooseMoveWithRollouts(game, moves, rules);
            if (rolloutChoice is not null)
            {
                Remember(game, BotDecisionKind.Move, BotExperienceKeys.Move(rolloutChoice));
                return rolloutChoice;
            }
        }

        var plan = GetPlan(game, moves, rules, game.AnnouncedRow);
        var counts = ToCounts(game.Dice.Dice.Select(die => die.Value));
        var choice = plan.BestMove(counts, game.RollNumber, game.AllDiceThrownThisRoll);
        if (choice?.Move is { } chosen)
            Remember(game, BotDecisionKind.Move, BotExperienceKeys.Move(chosen));
        return choice?.Move;
    }

    public IReadOnlyList<int> ChooseDiceToHold(GameDto game, IReadOnlyList<AvailableMoveDto> moves)
    {
        var rules = RulesFor(game);
        if (game.RollNumber < 1 || game.RollNumber >= rules.MaxRollsPerTurn ||
            game.Dice.Dice.Count == 0)
            return Array.Empty<int>();

        if (OnlyHandMovesRemain(moves))
            return Array.Empty<int>();

        var plan = GetPlan(game, moves, rules, game.AnnouncedRow);
        var counts = ToCounts(game.Dice.Dice.Select(die => die.Value));
        var decision = plan.ChooseHold(counts, game.RollNumber, game.AllDiceThrownThisRoll);
        Remember(game, BotDecisionKind.Hold, BotExperienceKeys.Hold(decision.KeptCounts));

        var toggles = DiceToToggle(game, decision.KeptCounts);
        if (IsSafeHold(game, toggles)) return toggles;

        // Never leave the bot in a position where the domain rejects the hold
        // and the turn cannot continue. Releasing held dice is always safe.
        return Enumerable.Range(0, game.Dice.Dice.Count)
            .Where(index => game.Dice.Dice[index].IsHeld)
            .ToList();
    }

    public bool ShouldFinishTurn(GameDto game, IReadOnlyList<AvailableMoveDto> moves)
    {
        var rules = RulesFor(game);
        if (game.RollNumber < 1 || game.RollNumber >= rules.MaxRollsPerTurn)
            return false;

        if (OnlyHandMovesRemain(moves))
            return true;

        var plan = GetPlan(game, moves, rules, game.AnnouncedRow);
        var counts = ToCounts(game.Dice.Dice.Select(die => die.Value));
        var (stop, roll) = plan.CompareStopAndRoll(
            counts,
            game.RollNumber,
            game.AllDiceThrownThisRoll);
        var stateKey = BotExperienceKeys.State(game);
        double finishValue = stop +
            ExperienceBonus(BotDecisionKind.StopRolling, stateKey, BotExperienceKeys.Stop(true));
        double continueValue = roll +
            ExperienceBonus(BotDecisionKind.StopRolling, stateKey, BotExperienceKeys.Stop(false));
        bool finish = finishValue >= continueValue;
        Remember(
            game,
            BotDecisionKind.StopRolling,
            BotExperienceKeys.Stop(finish));
        return finish;
    }

    public Row? ChooseAnnouncement(
        GameDto game,
        IReadOnlyList<AvailableMoveDto> moves,
        IReadOnlyList<AvailableMoveDto> candidates)
    {
        if (game.AnnouncedRow.HasValue || game.RollNumber == 0 || candidates.Count == 0)
            return null;

        var rules = RulesFor(game);
        if (Difficulty is BotDifficulty.Expert or BotDifficulty.Master)
        {
            var rolloutRow = ChooseAnnouncementWithRollouts(game, candidates, rules);
            Remember(game, BotDecisionKind.Announcement, BotExperienceKeys.Announcement(rolloutRow));
            return rolloutRow;
        }

        var counts = ToCounts(game.Dice.Dice.Select(die => die.Value));
        var stateKey = BotExperienceKeys.State(game);
        var baseline = GetPlan(game, moves, rules, null)
            .ExpectedValue(counts, game.RollNumber, game.AllDiceThrownThisRoll) +
            ExperienceBonus(BotDecisionKind.Announcement, stateKey, BotExperienceKeys.Announcement(null));

        AvailableMoveDto? best = null;
        double bestValue = double.NegativeInfinity;
        foreach (var candidate in candidates.Where(candidate => !IsFilled(game, candidate.Column, candidate.Row)))
        {
            double value = GetPlan(game, new[] { candidate }, rules, candidate.Row)
                .ExpectedValue(counts, game.RollNumber, game.AllDiceThrownThisRoll) +
                ExperienceBonus(BotDecisionKind.Announcement, stateKey, BotExperienceKeys.Announcement(candidate.Row));
            if (value > bestValue)
            {
                bestValue = value;
                best = candidate;
            }
        }

        var selection = bestValue > baseline + 0.0001 ? best?.Row : null;
        Remember(game, BotDecisionKind.Announcement, BotExperienceKeys.Announcement(selection));
        return selection;
    }

    /// <summary>
    /// The Hand column is the only one that depends on all dice being thrown in
    /// the current roll. Holding dice there would leave the bot with no legal
    /// move on the final roll, so always finish the turn instead of rolling.
    /// </summary>
    private static bool OnlyHandMovesRemain(IReadOnlyList<AvailableMoveDto> moves) =>
        moves.Count == 0 || moves.All(move => move.Column == Column.Hand);

    private void Remember(GameDto game, BotDecisionKind kind, string moveKey)
    {
        _experience.RememberDecision(new BotDecisionRecord(
            game.Id,
            kind,
            BotExperienceKeys.State(game),
            moveKey,
            DateTime.UtcNow,
            game.Players.Sum(player => player.Scoresheet.FilledCells) * 10 + game.RollNumber));
    }

    private Plan GetPlan(
        GameDto game,
        IReadOnlyList<AvailableMoveDto> moves,
        GameRuleset rules,
        Row? announcedRow)
    {
        string key = PlanKey(game, moves, rules, announcedRow);
        lock (_planLock)
        {
            if (_plan is not null &&
                _planDifficulty == Difficulty &&
                string.Equals(_planKey, key, StringComparison.Ordinal))
            {
                return _plan;
            }

            var engine = new ScoringEngine(rules);
            var candidates = BuildCandidates(game, moves, announcedRow);
            _plan = new Plan(this, game, rules, engine, candidates, announcedRow, Difficulty);
            _planKey = key;
            _planDifficulty = Difficulty;
            return _plan;
        }
    }

    private static string PlanKey(
        GameDto game,
        IReadOnlyList<AvailableMoveDto> moves,
        GameRuleset rules,
        Row? announcedRow)
    {
        var builder = new StringBuilder(512);
        builder.Append(game.Id).Append('|')
            .Append(game.CurrentPlayerIndex).Append('|')
            .Append(game.RollNumber).Append('|')
            .Append(game.AllDiceThrownThisRoll ? '1' : '0').Append('|')
            .Append(announcedRow.HasValue ? (int)announcedRow.Value : -1).Append('|')
            .Append(rules.DiceCount).Append('|');

        foreach (var die in game.Dice.Dice)
            builder.Append(die.Value).Append(die.IsHeld ? 'h' : 'u');

        builder.Append('|');
        var sheet = game.Players[game.CurrentPlayerIndex].Scoresheet;
        foreach (var column in game.Columns)
        {
            builder.Append((int)column).Append(':');
            if (sheet.Cells.TryGetValue(column, out var cells))
            {
                foreach (var row in Enum.GetValues<Row>())
                {
                    builder.Append(cells.TryGetValue(row, out int? value) && value.HasValue
                        ? value.Value
                        : -1).Append(',');
                }
            }

            builder.Append(';');
        }

        builder.Append('|');
        foreach (var move in moves)
            builder.Append((int)move.Column).Append((int)move.Row).Append(move.PreviewScore).Append(';');

        return builder.ToString();
    }

    private static bool IsSafeHold(GameDto game, IReadOnlyList<int> toggleIndices)
    {
        if (toggleIndices.Count == 0) return true;

        var desired = game.Dice.Dice.Select(die => die.IsHeld).ToArray();
        foreach (int index in toggleIndices)
            desired[index] = !desired[index];

        if (!desired.Any(held => held)) return true;

        bool addsHold = false;
        for (int i = 0; i < desired.Length; i++)
        {
            if (desired[i] && !game.Dice.Dice[i].IsHeld)
            {
                addsHold = true;
                break;
            }
        }

        if (!addsHold) return true;

        var context = new TurnContext(
            game.Phase,
            game.AnnouncedRow,
            AllDiceThrownThisRoll: false,
            game.DirectedRow,
            game.ObligatoryUnlocked);
        var sheet = game.Players[game.CurrentPlayerIndex].Scoresheet;
        return game.Columns.Any(column =>
            ColumnValidator.GetAvailableRows(column, sheet.Cells[column], context).Count > 0);
    }

    private GameRuleset RulesFor(GameDto game)
    {
        int diceCount = Math.Clamp(game.Dice.Dice.Count, 5, 6);
        return _rules with
        {
            DiceCount = diceCount,
            ScoringDiceCount = Math.Min(_rules.ScoringDiceCount, diceCount)
        };
    }
}
