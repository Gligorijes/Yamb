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
    private sealed class Plan
    {
        private readonly int _rootHoldLimit;
        private readonly int _nestedHoldLimit;
        private readonly int _rootOutcomeLimit;
        private readonly int _nestedOutcomeLimit;

        private readonly BotAdvisor _owner;
        private readonly GameDto _game;
        private readonly GameRuleset _rules;
        private readonly ScoringEngine _engine;
        private readonly IReadOnlyList<AvailableMoveDto> _candidates;
        private readonly Dictionary<(AvailableMoveDto Move, int Score), int> _bonusDeltas = new();
        private readonly Row? _announcedRow;
        private readonly int _startRoll;
        private readonly bool _isFinalMove;
        private readonly string _stateKey;
        private readonly Dictionary<string, double> _cache = new(StringComparer.Ordinal);

        public Plan(
            BotAdvisor owner,
            GameDto game,
            GameRuleset rules,
            ScoringEngine engine,
            IReadOnlyList<AvailableMoveDto> candidates,
            Row? announcedRow,
            BotDifficulty difficulty)
        {
            switch (difficulty)
            {
                case BotDifficulty.Normal:
                    _rootHoldLimit = 32;
                    _nestedHoldLimit = 6;
                    _rootOutcomeLimit = 72;
                    _nestedOutcomeLimit = 16;
                    break;
                case BotDifficulty.Hard:
                    _rootHoldLimit = 64;
                    _nestedHoldLimit = 8;
                    _rootOutcomeLimit = int.MaxValue;
                    _nestedOutcomeLimit = 24;
                    break;
                case BotDifficulty.Expert:
                    _rootHoldLimit = 64;
                    _nestedHoldLimit = 10;
                    _rootOutcomeLimit = int.MaxValue;
                    _nestedOutcomeLimit = 48;
                    break;
                default:
                    _rootHoldLimit = 64;
                    _nestedHoldLimit = 12;
                    _rootOutcomeLimit = int.MaxValue;
                    _nestedOutcomeLimit = 64;
                    break;
            }

            _owner = owner;
            _game = game;
            _rules = rules;
            _engine = engine;
            _candidates = candidates
                .Where(move => !IsFilled(game, move.Column, move.Row))
                .Where(move => !announcedRow.HasValue ||
                    (move.Column == Column.Announcement && move.Row == announcedRow.Value))
                .ToList();
            _announcedRow = announcedRow;
            _startRoll = game.RollNumber;
            _isFinalMove = IsFinalMove(game);
            _stateKey = BotExperienceKeys.State(game);
        }

        public double ExpectedValue(int[] counts, int rollNumber, bool allThrown) =>
            Evaluate(counts, rollNumber, allThrown);

        public MoveChoice? BestMove(int[] counts, int rollNumber, bool allThrown) =>
            BestMoveInternal(counts, rollNumber, allThrown);

        public bool IsPremiumWrite(
            AvailableMoveDto move,
            int[] counts,
            int rollNumber,
            bool allThrown)
        {
            return PremiumValue(move, counts, rollNumber, allThrown) > 0;
        }

        public double PremiumValue(
            AvailableMoveDto move,
            int[] counts,
            int rollNumber,
            bool allThrown)
        {
            var scores = RowScores(counts, rollNumber, _engine, _rules);
            return LockPremium(move, scores[(int)move.Row], rollNumber);
        }

        public HoldDecision ChooseHold(int[] counts, int rollNumber, bool allThrown)
        {
            if (rollNumber >= _rules.MaxRollsPerTurn)
                return new HoldDecision(
                    BestMoveInternal(counts, rollNumber, allThrown)?.Value ?? 0,
                    (int[])counts.Clone());

            double best = double.NegativeInfinity;
            int[] bestKept = (int[])counts.Clone();
            foreach (var kept in HoldChoices(counts, rollNumber))
            {
                int nextRoll = rollNumber + 1;
                bool nextAllThrown = Sum(kept) == 0;
                double value = ExpectedRolls(kept, counts, nextRoll, nextAllThrown, OutcomeLimitFor(rollNumber));
                value += _owner.ExperienceBonus(BotDecisionKind.Hold, _stateKey, BotExperienceKeys.Hold(kept));
                if (value > best + 0.0001 ||
                    (Math.Abs(value - best) <= 0.0001 && Sum(kept) < Sum(bestKept)))
                {
                    best = value;
                    bestKept = (int[])kept.Clone();
                }
            }

            return new HoldDecision(best, bestKept);
        }

        /// <summary>
        /// Compares writing now with rolling again using the same expected-value model.
        /// Experience is added to both sides by the caller so it cannot silently decide
        /// the outcome by itself.
        /// </summary>
        public (double Stop, double Roll) CompareStopAndRoll(int[] counts, int rollNumber, bool allThrown)
        {
            if (rollNumber >= _rules.MaxRollsPerTurn)
                return (Evaluate(counts, rollNumber, allThrown), double.NegativeInfinity);

            var scores = RowScores(counts, rollNumber, _engine, _rules);
            double stop = BestMoveInternal(counts, rollNumber, allThrown)?.Value ?? double.NegativeInfinity;
            double locked = BestLockedValue(counts, rollNumber, allThrown, scores);
            if (locked > stop) stop = locked;

            double roll = double.NegativeInfinity;
            foreach (var kept in HoldChoices(counts, rollNumber))
            {
                double value = ExpectedRolls(
                    kept,
                    counts,
                    rollNumber + 1,
                    Sum(kept) == 0,
                    OutcomeLimitFor(rollNumber));
                if (value > roll) roll = value;
            }

            return (stop, roll);
        }

        private bool IsRoot(int rollNumber) => rollNumber == _startRoll;

        private int HoldLimitFor(int rollNumber) => IsRoot(rollNumber) ? _rootHoldLimit : _nestedHoldLimit;

        private int OutcomeLimitFor(int rollNumber) => IsRoot(rollNumber) ? _rootOutcomeLimit : _nestedOutcomeLimit;

        private IReadOnlyList<int[]> HoldChoices(int[] counts, int rollNumber)
        {
            int total = Sum(counts);
            var choices = SubCounts(counts)
                .Where(kept => Sum(kept) < total)
                .Select(kept => (int[])kept.Clone())
                .OrderByDescending(kept => TargetedHoldPriority(kept, _candidates))
                .ThenByDescending(Sum)
                .ThenBy(CountKey, StringComparer.Ordinal)
                .Take(HoldLimitFor(rollNumber))
                .ToList();

            if (!choices.Any(kept => Sum(kept) == 0)) choices.Insert(0, new int[counts.Length]);
            return choices;
        }

        private double LockPremium(AvailableMoveDto move, int score, int rollNumber)
        {
            if (_isFinalMove || score <= 0) return 0;
            int maximum = _engine.GetMaximum(move.Row);
            if (move.Row == Row.Straight) return rollNumber == 1 ? 22 : 8;
            if (IsHighCeilingRow(move.Row) && score == maximum)
                return rollNumber == 1 ? 12 : 6;
            if (move.Row == Row.Ones && score == maximum && rollNumber == 1) return 5;
            return 0;
        }

        private double Evaluate(int[] counts, int rollNumber, bool allThrown)
        {
            string key = $"{rollNumber}{(allThrown ? '1' : '0')}:{string.Join('.', counts)}";
            if (_cache.TryGetValue(key, out double cached)) return cached;

            if (rollNumber >= _rules.MaxRollsPerTurn)
            {
                double terminal = BestMoveInternal(counts, rollNumber, allThrown)?.Value ?? 0;
                _cache[key] = terminal;
                return terminal;
            }

            // Stopping is a legal action at every roll, not only for premium
            // combinations. Without this, nested evaluations over-value rolling.
            double best = BestMoveInternal(counts, rollNumber, allThrown)?.Value ?? double.NegativeInfinity;
            var scores = RowScores(counts, rollNumber, _engine, _rules);
            double locked = BestLockedValue(counts, rollNumber, allThrown, scores);
            if (locked > best) best = locked;

            foreach (var kept in HoldChoices(counts, rollNumber))
            {
                bool nextAllThrown = Sum(kept) == 0;
                double value = ExpectedRolls(
                    kept,
                    counts,
                    rollNumber + 1,
                    nextAllThrown,
                    OutcomeLimitFor(rollNumber));
                if (value > best) best = value;
            }

            _cache[key] = best;
            return best;
        }

        private double ExpectedRolls(
            int[] kept,
            int[] counts,
            int nextRoll,
            bool nextAllThrown,
            int outcomeLimit)
        {
            var rerolled = Subtract(counts, kept);
            int diceToRoll = Sum(rerolled);
            double expected = 0;
            foreach (var outcome in Outcomes(diceToRoll, outcomeLimit))
            {
                var next = Add(kept, outcome.Counts);
                expected += outcome.Probability * Evaluate(next, nextRoll, nextAllThrown);
            }

            return expected;
        }

        private int BonusDeltaFor(AvailableMoveDto move, int score)
        {
            var key = (move, score);
            if (_bonusDeltas.TryGetValue(key, out int cached)) return cached;

            int delta = BonusDelta(_game, _engine, move, score);
            _bonusDeltas[key] = delta;
            return delta;
        }

        private MoveChoice? BestMoveInternal(int[] counts, int rollNumber, bool allThrown)
        {
            var scores = RowScores(counts, rollNumber, _engine, _rules);
            MoveChoice? best = null;
            foreach (var move in _candidates)
            {
                if (!IsMoveAvailable(move, allThrown)) continue;

                int score = scores[(int)move.Row];
                if (move.Column == Column.Maximum && !IsMaximumScore(move.Row, score))
                    score = 0; // scratch allowed to avoid deadlock

                double value = CandidateValue(move, score);
                if (best is null || value > best.Value)
                    best = new MoveChoice(value, move);
            }

            return best;
        }

        private bool IsMoveAvailable(AvailableMoveDto move, bool allThrown) =>
            move.Column != Column.Hand || allThrown;

        private bool IsMaximumScore(Row row, int score) =>
            score == _engine.GetMaximum(row);

        private double CandidateValue(AvailableMoveDto move, int score)
        {
            int bonusDelta = BonusDeltaFor(move, score);
            if (_isFinalMove)
            {
                // The last cell decides the exact final score. Do not dilute it
                // with heuristic weights or stale experience.
                return _game.Players[_game.CurrentPlayerIndex].Scoresheet.CurrentScore +
                       score + bonusDelta;
            }

            return _owner.MoveValue(_game, _engine, _rules, move, score, bonusDelta) +
                   _owner.ExperienceBonus(
                       BotDecisionKind.Move,
                       _stateKey,
                       BotExperienceKeys.Move(move));
        }

        private static bool IsFinalMove(GameDto game)
        {
            for (int i = 0; i < game.Players.Count; i++)
            {
                var sheet = game.Players[i].Scoresheet;
                int empty = sheet.TotalCells - sheet.FilledCells;
                if (i == game.CurrentPlayerIndex)
                {
                    if (empty != 1) return false;
                }
                else if (empty != 0)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Best immediately lockable score across all candidates, not just the
        /// heuristic's top move. This prevents a premium Straight or Yamb in a
        /// secondary column from being ignored.
        /// </summary>
        private double BestLockedValue(
            int[] counts,
            int rollNumber,
            bool allThrown,
            IReadOnlyList<int> scores)
        {
            double best = double.NegativeInfinity;
            foreach (var move in _candidates)
            {
                if (!IsMoveAvailable(move, allThrown)) continue;

                int score = scores[(int)move.Row];
                if (move.Column == Column.Maximum && !IsMaximumScore(move.Row, score))
                    continue; // don't "lock in" a scratch as premium

                double premium = LockPremium(move, score, rollNumber);
                if (premium <= 0) continue;

                double value = CandidateValue(move, score) + premium;
                if (value > best) best = value;
            }

            return best;
        }
    }
}
