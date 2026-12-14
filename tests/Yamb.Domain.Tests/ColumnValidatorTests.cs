using FluentAssertions;
using Yamb.Domain.Enums;
using Yamb.Domain.Services;

namespace Yamb.Domain.Tests;

public class ColumnValidatorTests
{
    private static TurnContext Context(
        Row? announced = null,
        bool allThrown = true,
        Row? directed = null,
        bool obligatoryUnlocked = false) =>
        new(RollPhase.AfterFirstRoll, announced, allThrown, directed, obligatoryUnlocked);

    private static IReadOnlyDictionary<Row, int?> Cells(params (Row Row, int Value)[] filled)
    {
        var cells = Enum.GetValues<Row>().ToDictionary(r => r, _ => (int?)null);
        foreach (var (row, value) in filled)
        {
            cells[row] = value;
        }
        return cells;
    }

    [Fact]
    public void Downward_FirstEntry_MustBeOnes()
    {
        var available = ColumnValidator.GetAvailableRows(Column.Downward, Cells(), Context());
        available.Should().ContainSingle().Which.Should().Be(Row.Ones);
    }

    [Fact]
    public void Downward_Sequence_AdvancesAfterWrite()
    {
        var cells = Cells((Row.Ones, 5));
        var available = ColumnValidator.GetAvailableRows(Column.Downward, cells, Context());
        available.Should().ContainSingle().Which.Should().Be(Row.Twos);
    }

    [Fact]
    public void Downward_Complete_ReturnsNothing()
    {
        var cells = Enum.GetValues<Row>().ToDictionary(r => r, _ => (int?)0);
        var available = ColumnValidator.GetAvailableRows(Column.Downward, cells, Context());
        available.Should().BeEmpty();
    }

    [Fact]
    public void Upward_FirstEntry_MustBeYamb()
    {
        var available = ColumnValidator.GetAvailableRows(Column.Upward, Cells(), Context());
        available.Should().ContainSingle().Which.Should().Be(Row.Yamb);
    }

    [Fact]
    public void Upward_Sequence_AdvancesAfterWrite()
    {
        var cells = Cells((Row.Yamb, 0));
        var available = ColumnValidator.GetAvailableRows(Column.Upward, cells, Context());
        available.Should().ContainSingle().Which.Should().Be(Row.FourOfAKind);
    }

    [Fact]
    public void Free_AllowsAnyEmptyCell()
    {
        var cells = Cells((Row.Ones, 5), (Row.Yamb, 80));
        var available = ColumnValidator.GetAvailableRows(Column.Free, cells, Context());
        available.Should().HaveCount(11);
        available.Should().NotContain(Row.Ones);
        available.Should().NotContain(Row.Yamb);
    }

    [Fact]
    public void Announcement_WithoutAnnouncement_ReturnsNothing()
    {
        var available = ColumnValidator.GetAvailableRows(Column.Announcement, Cells(), Context());
        available.Should().BeEmpty();
    }

    [Fact]
    public void Announcement_WithAnnouncement_ReturnsAnnouncedRow()
    {
        var available = ColumnValidator.GetAvailableRows(Column.Announcement, Cells(), Context(Row.Yamb));
        available.Should().ContainSingle().Which.Should().Be(Row.Yamb);
    }

    [Fact]
    public void Announcement_WithAlreadyFilledAnnouncedRow_ReturnsNothing()
    {
        var cells = Cells((Row.Yamb, 80));
        var available = ColumnValidator.GetAvailableRows(Column.Announcement, cells, Context(Row.Yamb));
        available.Should().BeEmpty();
    }

    [Fact]
    public void Hand_WhenDiceWereHeld_ReturnsNothing()
    {
        var available = ColumnValidator.GetAvailableRows(Column.Hand, Cells(), Context(allThrown: false));
        available.Should().BeEmpty();
    }

    [Fact]
    public void Hand_WhenAllDiceThrown_AllowsAnyEmptyCell()
    {
        var available = ColumnValidator.GetAvailableRows(Column.Hand, Cells(), Context(allThrown: true));
        available.Should().HaveCount(13);
    }

    [Fact]
    public void BothEnds_Initially_OffersTopAndBottom()
    {
        var available = ColumnValidator.GetAvailableRows(Column.BothEnds, Cells(), Context());
        available.Should().HaveCount(2);
        available.Should().Contain(Row.Ones);
        available.Should().Contain(Row.Yamb);
    }

    [Fact]
    public void BothEnds_SingleRemainingCell_ServedFromEitherDirection()
    {
        var filled = Enum.GetValues<Row>().Where(r => r != Row.Max).ToArray();
        var cells = filled.ToDictionary(r => r, _ => (int?)0);
        var available = ColumnValidator.GetAvailableRows(Column.BothEnds, cells, Context());
        available.Should().ContainSingle().Which.Should().Be(Row.Max);
    }

    [Fact]
    public void MiddleOut_Initially_OffersMaxAndMin()
    {
        var available = ColumnValidator.GetAvailableRows(Column.MiddleOut, Cells(), Context());
        available.Should().HaveCount(2);
        available.Should().Contain(Row.Max);
        available.Should().Contain(Row.Min);
    }

    [Fact]
    public void MiddleOut_SequenceAdvancesIndependently()
    {
        var cells = Cells((Row.Max, 30), (Row.Min, 5));
        var available = ColumnValidator.GetAvailableRows(Column.MiddleOut, cells, Context());
        available.Should().HaveCount(2);
        available.Should().Contain(Row.Sixes);
        available.Should().Contain(Row.Straight);
    }

    [Fact]
    public void Directed_WithoutTarget_ReturnsNothing()
    {
        var available = ColumnValidator.GetAvailableRows(Column.Directed, Cells(), Context());
        available.Should().BeEmpty();
    }

    [Fact]
    public void Directed_WithTarget_ReturnsTargetRow()
    {
        var available = ColumnValidator.GetAvailableRows(
            Column.Directed, Cells(), Context(directed: Row.FullHouse));
        available.Should().ContainSingle().Which.Should().Be(Row.FullHouse);
    }

    [Fact]
    public void Directed_WithFilledTarget_ReturnsNothing()
    {
        var cells = Cells((Row.FullHouse, 58));
        var available = ColumnValidator.GetAvailableRows(
            Column.Directed, cells, Context(directed: Row.FullHouse));
        available.Should().BeEmpty();
    }

    [Fact]
    public void Obligatory_Locked_ReturnsNothing()
    {
        var available = ColumnValidator.GetAvailableRows(
            Column.Obligatory, Cells(), Context(obligatoryUnlocked: false));
        available.Should().BeEmpty();
    }

    [Fact]
    public void Obligatory_Unlocked_FillsTopDown()
    {
        var available = ColumnValidator.GetAvailableRows(
            Column.Obligatory, Cells(), Context(obligatoryUnlocked: true));
        available.Should().ContainSingle().Which.Should().Be(Row.Ones);

        var next = ColumnValidator.GetAvailableRows(
            Column.Obligatory, Cells((Row.Ones, 5)), Context(obligatoryUnlocked: true));
        next.Should().ContainSingle().Which.Should().Be(Row.Twos);
    }

    [Fact]
    public void Maximum_AllowsAnyEmptyCell()
    {
        var available = ColumnValidator.GetAvailableRows(
            Column.Maximum, Cells((Row.Ones, 5)), Context());
        available.Should().HaveCount(12);
        available.Should().NotContain(Row.Ones);
    }

    [Fact]
    public void MiddleOut_UpFrontExhausted_OnlyDownRemains()
    {
        var upRows = new[] { Row.Max, Row.Sixes, Row.Fives, Row.Fours, Row.Threes, Row.Twos, Row.Ones };
        var cells = upRows.ToDictionary(r => r, _ => (int?)0);
        var available = ColumnValidator.GetAvailableRows(Column.MiddleOut, cells, Context());
        available.Should().ContainSingle().Which.Should().Be(Row.Min);
    }

    [Fact]
    public void AllFilledSubsets_RespectEveryColumnRule()
    {
        var rows = Enum.GetValues<Row>();
        Row[] topToBottom = rows;
        Row[] bottomToTop = rows.Reverse().ToArray();
        Row[] middleUp = { Row.Max, Row.Sixes, Row.Fives, Row.Fours, Row.Threes, Row.Twos, Row.Ones };
        Row[] middleDown = { Row.Min, Row.Straight, Row.ThreeOfAKind, Row.FullHouse, Row.FourOfAKind, Row.Yamb };
        var failures = new List<string>();

        static Row? NextUnfilled(Row[] sequence, IReadOnlyDictionary<Row, int?> cells)
        {
            foreach (var row in sequence)
                if (!cells[row].HasValue) return row;
            return null;
        }

        static HashSet<Row> Single(Row? row) =>
            row.HasValue ? new HashSet<Row> { row.Value } : new HashSet<Row>();

        void Check(string name, Column column, IReadOnlyDictionary<Row, int?> cells, TurnContext ctx, HashSet<Row> expected)
        {
            var actual = ColumnValidator.GetAvailableRows(column, cells, ctx);
            if (!actual.SetEquals(expected))
                failures.Add($"{name}: expected [{string.Join(",", expected)}], got [{string.Join(",", actual)}]");
        }

        for (int mask = 0; mask < 1 << rows.Length; mask++)
        {
            var cells = rows.ToDictionary(
                row => row,
                row => ((mask >> (int)row - 1) & 1) == 1 ? (int?)0 : null);
            var unfilled = rows.Where(row => !cells[row].HasValue).ToHashSet();
            Row? top = NextUnfilled(topToBottom, cells);
            Row? bottom = NextUnfilled(bottomToTop, cells);
            Row? up = NextUnfilled(middleUp, cells);
            Row? down = NextUnfilled(middleDown, cells);
            string label = $"mask {mask}";

            Check("Downward", Column.Downward, cells, Context(), Single(top));
            Check("Upward", Column.Upward, cells, Context(), Single(bottom));
            Check("Free", Column.Free, cells, Context(), unfilled);
            Check("Maximum", Column.Maximum, cells, Context(), unfilled);
            Check("BothEnds", Column.BothEnds, cells, Context(), Single(top).Concat(Single(bottom)).ToHashSet());
            Check("MiddleOut", Column.MiddleOut, cells, Context(), Single(up).Concat(Single(down)).ToHashSet());
            Check("Announcement none", Column.Announcement, cells, Context(), new HashSet<Row>());
            Check("Announcement Yamb", Column.Announcement, cells, Context(Row.Yamb), Single(cells[Row.Yamb].HasValue ? null : Row.Yamb));
            Check("Directed none", Column.Directed, cells, Context(), new HashSet<Row>());
            Check("Directed FullHouse", Column.Directed, cells, Context(directed: Row.FullHouse), Single(cells[Row.FullHouse].HasValue ? null : Row.FullHouse));
            Check("Hand held", Column.Hand, cells, Context(allThrown: false), new HashSet<Row>());
            Check("Hand thrown", Column.Hand, cells, Context(allThrown: true), unfilled);
            Check("Obligatory locked", Column.Obligatory, cells, Context(obligatoryUnlocked: false), new HashSet<Row>());
            Check("Obligatory unlocked", Column.Obligatory, cells, Context(obligatoryUnlocked: true), Single(top));
        }

        failures.Should().BeEmpty();
    }
}
