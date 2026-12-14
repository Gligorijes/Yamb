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
    private static string CountKey(int[] counts) => string.Join('.', counts);

    private static int[] Add(int[] left, int[] right) =>
        Enumerable.Range(0, left.Length).Select(i => left[i] + right[i]).ToArray();

    private static int[] Subtract(int[] left, int[] right) =>
        Enumerable.Range(0, left.Length).Select(i => left[i] - right[i]).ToArray();

    private static int Sum(int[] counts) => counts.Sum();

    private static IReadOnlyList<RollOutcome> Outcomes(int diceCount) =>
        OutcomeCache.GetOrAdd(diceCount, static count =>
        {
            var outcomes = new List<RollOutcome>();
            var counts = new int[6];

            void Enumerate(int face, int remaining)
            {
                if (face == 6)
                {
                    if (remaining != 0) return;
                    int factorial = Factorial(count);
                    for (int i = 0; i < counts.Length; i++)
                        factorial /= Factorial(counts[i]);
                    outcomes.Add(new RollOutcome(
                        (int[])counts.Clone(),
                        factorial / Math.Pow(6, count)));
                    return;
                }

                for (int value = 0; value <= remaining; value++)
                {
                    counts[face] = value;
                    Enumerate(face + 1, remaining - value);
                }

                counts[face] = 0;
            }

            Enumerate(0, count);
            return outcomes;
        });

    internal static IReadOnlyList<RollOutcome> Outcomes(int diceCount, int limit)
    {
        var all = Outcomes(diceCount);
        if (all.Count <= limit) return all;

        return SampledOutcomeCache.GetOrAdd((diceCount, limit), _ =>
        {
            // Deterministic stratified sample over the full distribution. Each stratum
            // carries exactly 1/limit of the probability mass, so rare tail outcomes
            // are no longer amplified and the expected value stays unbiased.
            var ordered = all
                .OrderBy(outcome => CountKey(outcome.Counts), StringComparer.Ordinal)
                .ToList();
            double total = ordered.Sum(outcome => outcome.Probability);
            double stride = total / limit;
            var selected = new List<RollOutcome>(limit);
            double cumulative = 0;
            int index = 0;

            for (int stratum = 0; stratum < limit; stratum++)
            {
                double target = (stratum + 0.5) * stride;
                while (index < ordered.Count - 1 && cumulative + ordered[index].Probability < target)
                {
                    cumulative += ordered[index].Probability;
                    index++;
                }

                selected.Add(ordered[index] with { Probability = 1.0 / limit });
            }

            return selected;
        });
    }

    private static int Factorial(int value)
    {
        int result = 1;
        for (int i = 2; i <= value; i++) result *= i;
        return result;
    }

    internal sealed record RollOutcome(int[] Counts, double Probability);

    private sealed record MoveChoice(double Value, AvailableMoveDto Move);

    private sealed record HoldDecision(double Value, int[] KeptCounts);
}
