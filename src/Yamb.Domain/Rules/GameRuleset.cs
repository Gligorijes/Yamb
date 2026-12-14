namespace Yamb.Domain.Rules;

public sealed record GameRuleset
{
    public const int CurrentVersion = 1;

    public static GameRuleset Default { get; } = new();

    public int DiceCount { get; init; } = 6;

    public int ScoringDiceCount { get; init; } = 5;

    public int MaxRollsPerTurn { get; init; } = 3;

    public int StraightFirstRoll { get; init; } = 66;

    public int StraightSecondRoll { get; init; } = 56;

    public int StraightThirdRoll { get; init; } = 46;

    public int ThreeOfAKindBonus { get; init; } = 20;

    public int FullHouseBonus { get; init; } = 30;

    public int FourOfAKindBonus { get; init; } = 40;

    public int YambBonus { get; init; } = 50;

    public int NumbersBonusThreshold { get; init; } = 60;

    public int NumbersBonusAmount { get; init; } = 30;

    /// <summary>
    /// Returns a ruleset with every value clamped to a sensible range so damaged
    /// or hand-edited saved games cannot create negative scores or infinite turns.
    /// </summary>
    public GameRuleset Normalized()
    {
        int diceCount = Math.Clamp(DiceCount, 5, 6);
        return this with
        {
            DiceCount = diceCount,
            ScoringDiceCount = Math.Clamp(ScoringDiceCount, 1, diceCount),
            MaxRollsPerTurn = Math.Clamp(MaxRollsPerTurn, 1, 10),
            StraightFirstRoll = Math.Clamp(StraightFirstRoll, 0, 10_000),
            StraightSecondRoll = Math.Clamp(StraightSecondRoll, 0, 10_000),
            StraightThirdRoll = Math.Clamp(StraightThirdRoll, 0, 10_000),
            ThreeOfAKindBonus = Math.Clamp(ThreeOfAKindBonus, 0, 10_000),
            FullHouseBonus = Math.Clamp(FullHouseBonus, 0, 10_000),
            FourOfAKindBonus = Math.Clamp(FourOfAKindBonus, 0, 10_000),
            YambBonus = Math.Clamp(YambBonus, 0, 10_000),
            NumbersBonusThreshold = Math.Clamp(NumbersBonusThreshold, 0, 10_000),
            NumbersBonusAmount = Math.Clamp(NumbersBonusAmount, 0, 10_000)
        };
    }
}
