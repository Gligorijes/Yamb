using System.Text.Json;
using FluentAssertions;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;
using Yamb.Domain.Events;
using Yamb.Domain.Exceptions;
using Yamb.Domain.Rules;
using Yamb.Domain.Services;
using Yamb.Domain.Snapshots;
using Yamb.Domain.ValueObjects;

namespace Yamb.Domain.Tests;

public class FullGameIntegrationTests
{
    [Theory]
    [InlineData(SheetVariant.Four, 5)]
    [InlineData(SheetVariant.Four, 6)]
    [InlineData(SheetVariant.Five, 5)]
    [InlineData(SheetVariant.Five, 6)]
    [InlineData(SheetVariant.Six, 6)]
    [InlineData(SheetVariant.Seven, 5)]
    [InlineData(SheetVariant.Seven, 6)]
    [InlineData(SheetVariant.Eight, 6)]
    [InlineData(SheetVariant.Nine, 6)]
    [InlineData(SheetVariant.Ten, 5)]
    [InlineData(SheetVariant.Ten, 6)]
    public void CompleteGame_ReachesFinalScore_ForEverySheetVariant(SheetVariant variant, int diceCount)
    {
        var rules = GameRuleset.Default with
        {
            DiceCount = diceCount,
            ScoringDiceCount = Math.Min(5, diceCount)
        };
        var columns = SheetDefinitions.GetColumns(variant);
        var engine = new ScoringEngine(rules);
        var bestDice = FindBestDice(engine, diceCount);
        var game = new YambGame(
            GameMode.SinglePlayer,
            new[] { new Player("Player", rules, columns) },
            rules,
            columns: columns);

        int turns = 0;
        while (!game.IsGameOver)
        {
            if (turns++ > 1000)
                throw new InvalidOperationException(
                    $"Game did not finish: variant={variant}, dice={diceCount}.");

            var (column, row) = FindTarget(game, columns);
            var snapshot = game.ToSnapshot() with
            {
                Dice = bestDice[row],
                RollNumber = 1,
                AnnouncedRow = column == Column.Announcement ? row : null,
                AllDiceThrownThisRoll = true,
                LastAnnouncementRow = column == Column.Directed ? row : game.LastAnnouncementRow,
                LastAnnouncementPlayerIndex = 0
            };

            game = YambGame.FromSnapshot(snapshot, rules);
            game.WriteScore(column, row);
        }

        game.IsGameOver.Should().BeTrue();
        game.Players[0].Scoresheet.FinalScore.Should().NotBeNull();
        game.DomainEvents.OfType<GameCompletedEvent>().Should().ContainSingle();
    }

    [Fact]
    public void FromSnapshot_ClampsInvalidRollDiceAndScores()
    {
        var snapshot = new GameSnapshot(
            Guid.NewGuid(),
            GameMode.SinglePlayer,
            99,
            new[]
            {
                new PlayerSnapshot("P", new[]
                {
                    new CellSnapshot(Column.Free, Row.Yamb, 99999),
                    new CellSnapshot((Column)999, (Row)999, 5)
                })
            },
            new[] { new Die(9), new Die(0), new Die(3), new Die(4), new Die(5), new Die(6) },
            99,
            (Row)999,
            true,
            DiceCount: 99);

        var restored = YambGame.FromSnapshot(snapshot);

        restored.RollNumber.Should().Be(GameRuleset.Default.MaxRollsPerTurn);
        restored.AnnouncedRow.Should().BeNull();
        restored.CurrentDice.Count.Should().Be(GameRuleset.Default.DiceCount);
        restored.CurrentDice.Dice.Should().OnlyContain(die => die.Value >= 1 && die.Value <= 6);
        restored.Players[0].Scoresheet.GetCell(Column.Free, Row.Yamb)
            .Should().Be(new ScoringEngine().GetMaximum(Row.Yamb));
    }

    [Fact]
    public void FromSnapshot_InvalidMode_Throws()
    {
        var snapshot = ValidSnapshot() with { Mode = (GameMode)999 };

        var act = () => YambGame.FromSnapshot(snapshot);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void FromSnapshot_NoPlayers_Throws()
    {
        var snapshot = ValidSnapshot() with { Players = Array.Empty<PlayerSnapshot>() };

        var act = () => YambGame.FromSnapshot(snapshot);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void FromSnapshot_PreservesStoredRulesetAcrossJsonRoundTrip()
    {
        var rules = GameRuleset.Default with
        {
            DiceCount = 5,
            ScoringDiceCount = 5,
            YambBonus = 123,
            NumbersBonusThreshold = 42
        };
        var columns = SheetDefinitions.GetColumns(SheetVariant.Four);
        var game = new YambGame(
            GameMode.SinglePlayer,
            new[] { new Player("P", rules, columns) },
            rules,
            columns: columns);
        game.Roll();

        string json = JsonSerializer.Serialize(game.ToSnapshot());
        var snapshot = JsonSerializer.Deserialize<GameSnapshot>(json)!;
        var restored = YambGame.FromSnapshot(snapshot, GameRuleset.Default);

        snapshot.RulesVersion.Should().Be(GameRuleset.CurrentVersion);
        snapshot.Rules.Should().Be(rules);
        restored.Rules.Should().Be(rules);
        restored.Rules.YambBonus.Should().Be(123);
    }

    [Fact]
    public void FromSnapshot_LegacySnapshotWithoutRules_UsesProvidedRulesetAndDiceCount()
    {
        var supplied = GameRuleset.Default with { YambBonus = 77 };
        var snapshot = ValidSnapshot() with { DiceCount = 5, Rules = null, RulesVersion = 0 };

        var restored = YambGame.FromSnapshot(snapshot, supplied);

        restored.Rules.DiceCount.Should().Be(5);
        restored.Rules.ScoringDiceCount.Should().Be(5);
        restored.Rules.YambBonus.Should().Be(77);
    }

    [Fact]
    public void FromSnapshot_StoredRulesetOverridesFallbackRules()
    {
        var stored = GameRuleset.Default with { FullHouseBonus = 99, NumbersBonusAmount = 55 };
        var snapshot = ValidSnapshot() with { Rules = stored, RulesVersion = GameRuleset.CurrentVersion };

        var restored = YambGame.FromSnapshot(snapshot, GameRuleset.Default);

        restored.Rules.FullHouseBonus.Should().Be(99);
        restored.Rules.NumbersBonusAmount.Should().Be(55);
    }

    [Fact]
    public void FromSnapshot_NewerRulesVersion_Throws()
    {
        var snapshot = ValidSnapshot() with { RulesVersion = GameRuleset.CurrentVersion + 1 };

        var act = () => YambGame.FromSnapshot(snapshot, GameRuleset.Default);

        act.Should().Throw<DomainException>().WithMessage("*rules version*");
    }

    [Fact]
    public void FromSnapshot_DamagedStoredRuleset_IsNormalized()
    {
        var damaged = new GameRuleset
        {
            DiceCount = 99,
            ScoringDiceCount = 99,
            MaxRollsPerTurn = 0,
            YambBonus = -500,
            NumbersBonusAmount = 999_999
        };
        var snapshot = ValidSnapshot() with { Rules = damaged, RulesVersion = GameRuleset.CurrentVersion };

        var restored = YambGame.FromSnapshot(snapshot);

        restored.Rules.DiceCount.Should().Be(6);
        restored.Rules.ScoringDiceCount.Should().Be(6);
        restored.Rules.MaxRollsPerTurn.Should().Be(1);
        restored.Rules.YambBonus.Should().Be(0);
        restored.Rules.NumbersBonusAmount.Should().Be(10_000);
    }

    [Fact]
    public void WriteScore_AfterGameOver_Throws()
    {
        var snapshot = new GameSnapshot(
            Guid.NewGuid(),
            GameMode.SinglePlayer,
            0,
            new[] { new PlayerSnapshot("P", CompleteCells()) },
            new[] { new Die(1), new Die(2), new Die(3), new Die(4), new Die(5), new Die(6) },
            1,
            null,
            true);
        var game = YambGame.FromSnapshot(snapshot);

        var act = () => game.WriteScore(Column.Downward, Row.Ones);

        act.Should().Throw<DomainException>()
            .WithMessage("*already over*")
            .Which.Code.Should().Be(DomainErrorCode.GameOver);
    }

    private static (Column Column, Row Row) FindTarget(
        YambGame game,
        IReadOnlyList<Column> columns)
    {
        foreach (var column in columns)
        {
            var cells = game.CurrentPlayer.Scoresheet.GetColumnCells(column);
            foreach (var row in Enum.GetValues<Row>())
            {
                if (cells.TryGetValue(row, out var value) && value.HasValue) continue;

                var context = new TurnContext(
                    RollPhase.AfterFirstRoll,
                    column == Column.Announcement ? row : null,
                    true,
                    column == Column.Directed ? row : null,
                    game.ObligatoryUnlocked);
                if (ColumnValidator.GetAvailableRows(column, cells, context).Contains(row))
                    return (column, row);
            }
        }

        throw new InvalidOperationException("No writable cell found while the sheet is incomplete.");
    }

    private static IReadOnlyDictionary<Row, IReadOnlyList<Die>> FindBestDice(
        ScoringEngine engine,
        int diceCount)
    {
        var result = new Dictionary<Row, IReadOnlyList<Die>>();
        foreach (var row in Enum.GetValues<Row>())
        {
            int target = engine.GetMaximum(row);
            var dice = Search(new int[diceCount], 0, engine, row, target);
            dice.Should().NotBeNull($"a dice combination must reach the maximum for {row}.");
            result[row] = dice!.Select(value => new Die(value)).ToList();
        }

        return result;
    }

    private static int[]? Search(int[] dice, int index, ScoringEngine engine, Row row, int target)
    {
        if (index == dice.Length)
            return engine.Calculate(dice, row, 1) == target ? (int[])dice.Clone() : null;

        for (int value = 6; value >= 1; value--)
        {
            dice[index] = value;
            var found = Search(dice, index + 1, engine, row, target);
            if (found is not null) return found;
        }

        return null;
    }

    private static IReadOnlyList<CellSnapshot> CompleteCells() =>
        SheetDefinitions.DefaultColumns
            .SelectMany(column => Enum.GetValues<Row>().Select(row =>
                new CellSnapshot(column, row, 0)))
            .ToList();

    private static GameSnapshot ValidSnapshot() => new(
        Guid.NewGuid(),
        GameMode.SinglePlayer,
        0,
        new[] { new PlayerSnapshot("P", Array.Empty<CellSnapshot>()) },
        new[] { new Die(1), new Die(2), new Die(3), new Die(4), new Die(5), new Die(6) },
        0,
        null,
        false);
}
