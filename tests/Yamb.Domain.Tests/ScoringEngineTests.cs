using FluentAssertions;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;
using Yamb.Domain.Services;

namespace Yamb.Domain.Tests;

public class ScoringEngineTests
{
    private readonly ScoringEngine _engine = new();

    [Theory]
    [InlineData(Row.Ones, 1, 5)]
    [InlineData(Row.Twos, 2, 10)]
    [InlineData(Row.Threes, 3, 15)]
    [InlineData(Row.Fours, 4, 20)]
    [InlineData(Row.Fives, 5, 25)]
    [InlineData(Row.Sixes, 6, 30)]
    public void NumberRows_WithSixMatchingDice_CountAtMostFive(Row row, int face, int expected)
    {
        var dice = Enumerable.Repeat(face, 6).ToArray();

        _engine.Calculate(dice, row, 1).Should().Be(expected);
    }

    [Fact]
    public void Twos_WithThreeTwos_SumsMatchingDice()
    {
        _engine.Calculate(new[] { 2, 2, 2, 4, 5, 6 }, Row.Twos, 1).Should().Be(6);
    }

    [Fact]
    public void Max_SumsTopFiveDice()
    {
        _engine.Calculate(new[] { 1, 6, 6, 6, 6, 6 }, Row.Max, 1).Should().Be(30);
    }

    [Fact]
    public void Max_MixedDice_SumsTopFive()
    {
        _engine.Calculate(new[] { 1, 2, 3, 4, 5, 6 }, Row.Max, 1).Should().Be(20);
    }

    [Fact]
    public void Min_AllSixes_SumsBottomFive()
    {
        _engine.Calculate(new[] { 6, 6, 6, 6, 6, 6 }, Row.Min, 1).Should().Be(30);
    }

    [Fact]
    public void Min_AllOnes_SumsBottomFive()
    {
        _engine.Calculate(new[] { 1, 1, 1, 1, 1, 1 }, Row.Min, 1).Should().Be(5);
    }

    [Fact]
    public void Min_MixedDice_SumsBottomFive()
    {
        _engine.Calculate(new[] { 1, 2, 3, 4, 5, 6 }, Row.Min, 1).Should().Be(15);
    }

    [Theory]
    [InlineData(1, 66)]
    [InlineData(2, 56)]
    [InlineData(3, 46)]
    public void Straight_PaysByRollNumber(int rollNumber, int expected)
    {
        _engine.Calculate(new[] { 1, 2, 3, 4, 5, 6 }, Row.Straight, rollNumber).Should().Be(expected);
    }

    [Fact]
    public void Straight_HighStraight_IsValid()
    {
        _engine.Calculate(new[] { 2, 3, 4, 5, 6, 2 }, Row.Straight, 1).Should().Be(66);
    }

    [Fact]
    public void Straight_InvalidSequence_ScoresZero()
    {
        _engine.Calculate(new[] { 1, 2, 3, 4, 6, 6 }, Row.Straight, 1).Should().Be(0);
    }

    [Fact]
    public void ThreeOfAKind_HighestTriple()
    {
        _engine.Calculate(new[] { 6, 6, 6, 3, 3, 1 }, Row.ThreeOfAKind, 1).Should().Be(38);
    }

    [Fact]
    public void ThreeOfAKind_TwoTriples_PicksHighestFace()
    {
        _engine.Calculate(new[] { 5, 5, 5, 6, 6, 6 }, Row.ThreeOfAKind, 1).Should().Be(38);
    }

    [Fact]
    public void ThreeOfAKind_None_ScoresZero()
    {
        _engine.Calculate(new[] { 1, 2, 3, 4, 5, 6 }, Row.ThreeOfAKind, 1).Should().Be(0);
    }

    [Fact]
    public void FullHouse_ValidCombo_CorrectScore()
    {
        _engine.Calculate(new[] { 4, 4, 4, 5, 5, 1 }, Row.FullHouse, 1).Should().Be(52);
    }

    [Fact]
    public void FullHouse_PicksBestCombination_FromFourPlusPair()
    {
        _engine.Calculate(new[] { 6, 6, 6, 6, 5, 5 }, Row.FullHouse, 1).Should().Be(58);
    }

    [Fact]
    public void FullHouse_FiveOfAKind_ScoresZero()
    {
        _engine.Calculate(new[] { 5, 5, 5, 5, 5, 2 }, Row.FullHouse, 1).Should().Be(0);
    }

    [Fact]
    public void FourOfAKind_CorrectScore()
    {
        _engine.Calculate(new[] { 4, 4, 4, 4, 2, 2 }, Row.FourOfAKind, 1).Should().Be(56);
    }

    [Fact]
    public void FourOfAKind_SixDice_PicksHighestFace()
    {
        _engine.Calculate(new[] { 6, 6, 6, 6, 6, 6 }, Row.FourOfAKind, 1).Should().Be(64);
    }

    [Fact]
    public void Yamb_FiveOfAKind_CorrectScore()
    {
        _engine.Calculate(new[] { 6, 6, 6, 6, 6, 1 }, Row.Yamb, 1).Should().Be(80);
    }

    [Fact]
    public void Yamb_None_ScoresZero()
    {
        _engine.Calculate(new[] { 1, 2, 3, 4, 5, 6 }, Row.Yamb, 1).Should().Be(0);
    }

    [Fact]
    public void Calculate_WrongDiceCount_Throws()
    {
        var act = () => _engine.Calculate(new[] { 1, 2, 3, 4, 5 }, Row.Ones, 1);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Calculate_InvalidRollNumber_Throws()
    {
        var act = () => _engine.Calculate(new[] { 1, 2, 3, 4, 5, 6 }, Row.Ones, 0);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void NumbersBonus_AboveThreshold_AddsBonus()
    {
        var cells = Cells((Row.Ones, 5), (Row.Twos, 10), (Row.Threes, 15),
                          (Row.Fours, 20), (Row.Fives, 5), (Row.Sixes, 6));
        _engine.CalculateNumbersBonus(cells).Should().Be(91);
    }

    [Fact]
    public void NumbersBonus_ExactlyAtThreshold_AddsBonus()
    {
        var cells = Cells((Row.Ones, 5), (Row.Twos, 10), (Row.Threes, 15),
                          (Row.Fours, 20), (Row.Fives, 5), (Row.Sixes, 5));
        _engine.CalculateNumbersBonus(cells).Should().Be(90);
    }

    [Fact]
    public void NumbersBonus_BelowThreshold_NoBonus()
    {
        var cells = Cells((Row.Ones, 5), (Row.Twos, 10), (Row.Threes, 15),
                          (Row.Fours, 20), (Row.Fives, 5), (Row.Sixes, 0));
        _engine.CalculateNumbersBonus(cells).Should().Be(55);
    }

    [Fact]
    public void NumbersBonus_Incomplete_IsNull()
    {
        var cells = Cells((Row.Ones, 5), (Row.Twos, 10), (Row.Threes, 15),
                          (Row.Fours, 20), (Row.Fives, 5));
        _engine.CalculateNumbersBonus(cells).Should().BeNull();
    }

    [Fact]
    public void MaxMinBonus_CorrectFormula()
    {
        var cells = Cells((Row.Max, 28), (Row.Min, 8), (Row.Ones, 3));
        _engine.CalculateMaxMinBonus(cells).Should().Be(60);
    }

    [Fact]
    public void MaxMinBonus_Incomplete_IsNull()
    {
        var cells = Cells((Row.Max, 28), (Row.Min, 8));
        _engine.CalculateMaxMinBonus(cells).Should().BeNull();
    }

    [Fact]
    public void CombinationsBonus_SumsAllComboRows()
    {
        var cells = Cells((Row.Straight, 66), (Row.ThreeOfAKind, 38), (Row.FullHouse, 58),
                          (Row.FourOfAKind, 64), (Row.Yamb, 80));
        _engine.CalculateCombinationsBonus(cells).Should().Be(306);
    }

    [Fact]
    public void CombinationsBonus_Incomplete_IsNull()
    {
        var cells = Cells((Row.Straight, 66), (Row.ThreeOfAKind, 38), (Row.FullHouse, 58),
                          (Row.FourOfAKind, 64));
        _engine.CalculateCombinationsBonus(cells).Should().BeNull();
    }

    [Fact]
    public void FiveDiceRuleset_UsesAllFiveDiceForMaxMinStraightAndCombinations()
    {
        var engine = new ScoringEngine(GameRuleset.Default with { DiceCount = 5 });

        engine.Calculate(new[] { 1, 2, 3, 4, 5 }, Row.Max, 1).Should().Be(15);
        engine.Calculate(new[] { 1, 2, 3, 4, 5 }, Row.Min, 1).Should().Be(15);
        engine.Calculate(new[] { 1, 2, 3, 4, 5 }, Row.Straight, 1).Should().Be(66);
        engine.Calculate(new[] { 5, 5, 5, 4, 4 }, Row.FullHouse, 1).Should().Be(53);
        engine.Calculate(new[] { 5, 5, 5, 5, 5 }, Row.Yamb, 1).Should().Be(75);
        engine.Calculate(new[] { 5, 5, 5, 5, 5 }, Row.Ones, 1).Should().Be(0);
    }

    [Fact]
    public void Calculate_NullDice_ThrowsArgumentNullException()
    {
        var act = () => _engine.Calculate(null!, Row.Ones, 1);
        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(Row.Ones, 5)]
    [InlineData(Row.Twos, 10)]
    [InlineData(Row.Threes, 15)]
    [InlineData(Row.Fours, 20)]
    [InlineData(Row.Fives, 25)]
    [InlineData(Row.Sixes, 30)]
    [InlineData(Row.Max, 30)]
    [InlineData(Row.Min, 30)]
    [InlineData(Row.Straight, 66)]
    [InlineData(Row.ThreeOfAKind, 38)]
    [InlineData(Row.FullHouse, 58)]
    [InlineData(Row.FourOfAKind, 64)]
    [InlineData(Row.Yamb, 80)]
    public void GetMaximum_ReturnsHighestPossibleRowScore(Row row, int expected)
    {
        _engine.GetMaximum(row).Should().Be(expected);
    }

    [Theory]
    [InlineData(5, 252)]
    [InlineData(6, 462)]
    public void AllDiceMultisets_RespectScoreBoundsAndOrderInvariance(int diceCount, int expectedCombinations)
    {
        var rules = GameRuleset.Default with
        {
            DiceCount = diceCount,
            ScoringDiceCount = Math.Min(5, diceCount)
        };
        var engine = new ScoringEngine(rules);
        int combinations = 0;

        foreach (var dice in DiceMultisets(diceCount))
        {
            combinations++;
            if (engine.Calculate(dice, Row.Min, 1) > engine.Calculate(dice, Row.Max, 1))
                throw new Xunit.Sdk.XunitException($"Min exceeds Max for [{string.Join(",", dice)}].");

            var reversed = dice.Reverse().ToArray();
            foreach (var row in Enum.GetValues<Row>())
            {
                int maximum = engine.GetMaximum(row);
                for (int roll = 1; roll <= rules.MaxRollsPerTurn; roll++)
                {
                    int score = engine.Calculate(dice, row, roll);
                    if (score < 0 || score > maximum)
                        throw new Xunit.Sdk.XunitException(
                            $"{row} rolled {roll} scored {score} (max {maximum}) for [{string.Join(",", dice)}].");
                    if (engine.Calculate(reversed, row, roll) != score)
                        throw new Xunit.Sdk.XunitException(
                            $"{row} depends on dice order for [{string.Join(",", dice)}].");
                }
            }
        }

        combinations.Should().Be(expectedCombinations);
    }

    private static IEnumerable<int[]> DiceMultisets(int diceCount)
    {
        var dice = new int[diceCount];

        IEnumerable<int[]> Enumerate(int index, int minimum)
        {
            if (index == diceCount)
            {
                yield return (int[])dice.Clone();
                yield break;
            }

            for (int value = minimum; value <= 6; value++)
            {
                dice[index] = value;
                foreach (var result in Enumerate(index + 1, value))
                    yield return result;
            }
        }

        return Enumerate(0, 1);
    }

    private static IReadOnlyDictionary<Row, int?> Cells(params (Row Row, int Value)[] filled)
    {
        var cells = Enum.GetValues<Row>().ToDictionary(r => r, _ => (int?)null);
        foreach (var (row, value) in filled)
        {
            cells[row] = value;
        }
        return cells;
    }
}
