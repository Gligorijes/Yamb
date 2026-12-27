using FluentAssertions;
using Xunit;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;
using Yamb.Domain.Exceptions;
using Yamb.Domain.Rules;
using Yamb.Domain.Snapshots;
using Yamb.Domain.ValueObjects;

namespace Yamb.Domain.Tests;

public class SnapshotRobustnessTests
{
    private static GameSnapshot Snapshot(IReadOnlyList<PlayerSnapshot> players, GameMode mode = GameMode.TwoPlayer) =>
        new(Guid.NewGuid(), mode, 0, players, Array.Empty<Die>(), 0, null, false);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("Line\nBreak")]
    public void FromSnapshot_InvalidPlayerName_ThrowsDomainException(string name)
    {
        var act = () => YambGame.FromSnapshot(Snapshot(new[] { new PlayerSnapshot(name, Array.Empty<CellSnapshot>()) }));

        act.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCode.InvalidPlayerName);
    }

    [Fact]
    public void FromSnapshot_NullAndDuplicatePlayers_AreRejected()
    {
        var valid = new PlayerSnapshot("Ana", Array.Empty<CellSnapshot>());
        var nullEntry = () => YambGame.FromSnapshot(Snapshot(new[] { valid, null! }));
        nullEntry.Should().Throw<DomainException>();

        var duplicate = new[] { new PlayerSnapshot("Ana", Array.Empty<CellSnapshot>()), new PlayerSnapshot(" ana ", Array.Empty<CellSnapshot>()) };
        var duplicateAct = () => YambGame.FromSnapshot(Snapshot(duplicate));
        duplicateAct.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCode.InvalidPlayerName);

        var tooMany = Enumerable.Range(0, 5).Select(i => new PlayerSnapshot($"P{i}", Array.Empty<CellSnapshot>())).ToList();
        var tooManyAct = () => YambGame.FromSnapshot(Snapshot(tooMany));
        tooManyAct.Should().Throw<DomainException>();
    }

    [Fact]
    public void FromSnapshot_SanitizesNullCellsDiceAndUnsupportedRulesVersion()
    {
        var snapshot = new GameSnapshot(
            Guid.NewGuid(),
            GameMode.TwoPlayer,
            0,
            new[]
            {
                new PlayerSnapshot("Ana", new CellSnapshot[] { null!, new((Column)99, (Row)99, 50), new(Column.Downward, Row.Ones, int.MaxValue) }),
                new PlayerSnapshot("Bane", null!)
            },
            new Die[] { null!, new(99), new(4) },
            99,
            (Row)99,
            true,
            new[] { (Column)99, Column.Downward },
            (Row)99,
            99,
            12,
            true,
            null,
            0,
            99);

        var game = YambGame.FromSnapshot(snapshot);
        var restored = game.ToSnapshot();

        restored.Players.Should().HaveCount(2);
        restored.RollNumber.Should().BeInRange(0, game.Rules.MaxRollsPerTurn);
        restored.Dice.Should().HaveCount(game.Rules.DiceCount);
        restored.Dice.Should().OnlyContain(die => die.Value >= 1 && die.Value <= 6);
        restored.BotDifficulty.Should().Be(3);

        var unsupported = snapshot with { RulesVersion = GameRuleset.CurrentVersion + 1 };
        var act = () => YambGame.FromSnapshot(unsupported);
        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void FromSnapshot_RandomCorruptedSnapshots_NeverThrowUnexpectedExceptions()
    {
        var random = new Random(424242);
        string?[] names = { "Ana", "ana", "", "   ", null, new string('x', 40), "Bad\tName", "Bane", "Ceca" };

        for (int iteration = 0; iteration < 500; iteration++)
        {
            int playerCount = random.Next(0, 6);
            var players = new List<PlayerSnapshot>();
            for (int p = 0; p < playerCount; p++)
            {
                if (random.Next(12) == 0)
                {
                    players.Add(null!);
                    continue;
                }

                IReadOnlyList<CellSnapshot> cells;
                if (random.Next(8) == 0)
                {
                    cells = null!;
                }
                else
                {
                    var list = new List<CellSnapshot>();
                    int cellCount = random.Next(0, 5);
                    for (int c = 0; c < cellCount; c++)
                    {
                        if (random.Next(10) == 0)
                        {
                            list.Add(null!);
                            continue;
                        }

                        Column column = random.Next(3) == 0 ? (Column)random.Next(-2, 14) : Column.Downward;
                        Row row = random.Next(3) == 0 ? (Row)random.Next(-2, 14) : Row.Ones;
                        int? value = random.Next(4) == 0 ? null : random.Next(-10, 10000);
                        list.Add(new CellSnapshot(column, row, value));
                    }

                    cells = list;
                }

                players.Add(new PlayerSnapshot(names[random.Next(names.Length)]!, cells));
            }

            IReadOnlyList<Die> dice;
            if (random.Next(8) == 0)
            {
                dice = null!;
            }
            else
            {
                var list = new List<Die>();
                int diceCount = random.Next(0, 9);
                for (int d = 0; d < diceCount; d++)
                {
                    if (random.Next(10) == 0) list.Add(null!);
                    else list.Add(new Die(random.Next(-3, 9), random.Next(2) == 0));
                }

                dice = list;
            }

            IReadOnlyList<Column>? columns = random.Next(3) == 0
                ? null
                : Enumerable.Range(0, random.Next(0, 4)).Select(_ => (Column)random.Next(-2, 13)).ToList();

            GameRuleset? rules = random.Next(4) == 0
                ? null
                : new GameRuleset
                {
                    DiceCount = random.Next(-5, 12),
                    ScoringDiceCount = random.Next(-2, 12),
                    MaxRollsPerTurn = random.Next(-2, 15),
                    NumbersBonusThreshold = random.Next(-100, 1000),
                    NumbersBonusAmount = random.Next(-100, 1000)
                };

            var snapshot = new GameSnapshot(
                Guid.NewGuid(),
                random.Next(3) == 0 ? (GameMode)random.Next(-2, 7) : GameMode.TwoPlayer,
                random.Next(-3, 7),
                players,
                dice,
                random.Next(-5, 10),
                random.Next(4) == 0 ? null : (Row)random.Next(-2, 14),
                random.Next(2) == 0,
                columns,
                random.Next(4) == 0 ? null : (Row)random.Next(-2, 14),
                random.Next(4) == 0 ? null : random.Next(-2, 9),
                random.Next(-2, 10),
                random.Next(2) == 0,
                rules,
                random.Next(3) == 0 ? random.Next(-2, 5) : 0,
                random.Next(-3, 9));

            try
            {
                var game = YambGame.FromSnapshot(snapshot);
                var copy = game.ToSnapshot();

                copy.Players.Should().NotBeEmpty();
                copy.Players.Count.Should().BeLessThanOrEqualTo(4);
                copy.Players.Select(player => player.Name).Should().OnlyContain(name => !string.IsNullOrWhiteSpace(name));
                copy.Players.Select(player => player.Name.Trim().ToUpperInvariant()).Should().OnlyHaveUniqueItems();
                copy.Dice.Should().HaveCount(game.Rules.DiceCount);
                copy.Dice.Should().OnlyContain(die => die.Value >= 1 && die.Value <= 6);
                copy.RollNumber.Should().BeInRange(0, game.Rules.MaxRollsPerTurn);
                _ = game.IsGameOver;
            }
            catch (DomainException)
            {
            }
        }
    }
}
