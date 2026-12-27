using Yamb.Domain.Enums;
using Yamb.Domain.Events;
using Yamb.Domain.Exceptions;
using Yamb.Domain.Rules;
using Yamb.Domain.Services;
using Yamb.Domain.Snapshots;
using Yamb.Domain.ValueObjects;

namespace Yamb.Domain.Aggregates;

public sealed class YambGame
{
    public Guid Id { get; }
    public GameMode Mode { get; }
    public GameRuleset Rules { get; }
    public IReadOnlyList<Column> Columns { get; }
    public IReadOnlyList<Player> Players { get; }
    public int CurrentPlayerIndex { get; private set; }
    public Player CurrentPlayer => Players[CurrentPlayerIndex];
    public DiceSet CurrentDice { get; private set; }
    public int RollNumber { get; private set; }
    public Row? AnnouncedRow { get; private set; }
    public Row? LastAnnouncementRow { get; private set; }
    public int? LastAnnouncementPlayerIndex { get; private set; }
    public bool AllDiceThrownThisRoll { get; private set; }
    public Row? DirectedRow => GetDirectedRow();
    public bool ObligatoryUnlocked => IsObligatoryUnlocked();
    public bool IsGameOver => Players.All(p => p.Scoresheet.IsComplete);
    public bool CompletionRecorded { get; private set; }

    /// <summary>Persisted mirror of Application.Models.BotDifficulty (0..3).</summary>
    public int BotDifficulty { get; }

    public void MarkCompletionRecorded() => CompletionRecorded = true;

    private readonly ScoringEngine _engine;
    private readonly Random _rng;
    private readonly List<IDomainEvent> _domainEvents = new();

    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    public RollPhase Phase => RollNumber switch
    {
        0 => RollPhase.NotStarted,
        1 => RollPhase.AfterFirstRoll,
        2 => RollPhase.AfterSecondRoll,
        _ => RollPhase.AfterThirdRoll
    };

    public YambGame(
        GameMode mode,
        IReadOnlyList<Player> players,
        GameRuleset? rules = null,
        Random? rng = null,
        Guid? id = null,
        IReadOnlyList<Column>? columns = null,
        int botDifficulty = 1)
    {
        Mode = mode;
        Rules = rules ?? GameRuleset.Default;
        _engine = new ScoringEngine(Rules);
        _rng = rng ?? Random.Shared;
        Id = id ?? Guid.NewGuid();
        BotDifficulty = botDifficulty is >= 0 and <= 3 ? botDifficulty : 1;

        if (players is null || players.Count == 0)
            throw new DomainException("At least one player is required.");
        if (players.Count > 4)
            throw new DomainException("Yamb supports at most 4 players.");
        if (players.Select(player => player.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != players.Count)
            throw new DomainException("Player names must be unique.", DomainErrorCode.InvalidPlayerName);
        if (Mode == GameMode.SinglePlayer && players.Count != 1)
            throw new DomainException("Single player mode requires exactly one player.");
        if (Mode is GameMode.VersusComputer or GameMode.Lan && players.Count != 2)
            throw new DomainException("Two player mode requires exactly two players.");
        if (Mode == GameMode.TwoPlayer && players.Count is < 2 or > 4)
            throw new DomainException("Local multiplayer requires between two and four players.");

        Players = players;
        Columns = columns is { Count: > 0 }
            ? columns.Distinct().ToList()
            : players[0].Scoresheet.Columns;
        CurrentDice = DiceSet.Initial(Rules.DiceCount);
    }

    public DiceSet Roll()
    {
        if (RollNumber >= Rules.MaxRollsPerTurn)
            throw new DomainException($"Maximum {Rules.MaxRollsPerTurn} rolls per turn. Write a score first.", DomainErrorCode.MaxRolls);

        AllDiceThrownThisRoll = CurrentDice.AllDiceThrown || RollNumber == 0;
        CurrentDice = CurrentDice.Reroll(_rng);
        RollNumber++;
        return CurrentDice;
    }

    public void ToggleHold(int dieIndex)
    {
        if (RollNumber == 0)
            throw new DomainException("Roll the dice first.", DomainErrorCode.RollFirst);
        if (dieIndex < 0 || dieIndex >= CurrentDice.Count)
            throw new ArgumentOutOfRangeException(nameof(dieIndex));

        var dice = CurrentDice.Dice.ToList();
        bool wasHeld = dice[dieIndex].IsHeld;

        // New holds are forbidden after the final roll. Releasing an existing
        // hold stays allowed: it is the escape hatch for games saved before the
        // hold guard below existed and would otherwise have no legal move.
        if (!wasHeld && RollNumber >= Rules.MaxRollsPerTurn)
            throw new DomainException("Cannot change holds after the final roll.", DomainErrorCode.HoldsAfterFinal);

        dice[dieIndex] = dice[dieIndex].WithHeld(!wasHeld);

        if (!wasHeld && dice.Any(die => die.IsHeld) && !HasMoveWhenDiceAreHeld())
            throw new DomainException(
                "Cannot hold this die: the Hand column would become unavailable and no other move would remain.",
                DomainErrorCode.HoldWouldBlockHand);

        CurrentDice = new DiceSet(dice);

        if (RollNumber >= Rules.MaxRollsPerTurn && wasHeld && CurrentDice.AllDiceThrown)
            AllDiceThrownThisRoll = true;
    }

    private bool HasMoveWhenDiceAreHeld()
    {
        var context = new TurnContext(
            Phase,
            AnnouncedRow,
            AllDiceThrownThisRoll: false,
            GetDirectedRow(),
            IsObligatoryUnlocked());

        return Columns.Any(column =>
            ColumnValidator.GetAvailableRows(
                column,
                CurrentPlayer.Scoresheet.GetColumnCells(column),
                context).Count > 0);
    }

    public void Announce(Row row)
    {
        if (Phase != RollPhase.AfterFirstRoll)
            throw new DomainException("Announcement can only be made after the first roll.", DomainErrorCode.AnnouncePhase);
        if (AnnouncedRow is not null)
            throw new DomainException("A row has already been announced this turn.", DomainErrorCode.AlreadyAnnounced);
        if (!Enum.IsDefined(row))
            throw new ArgumentOutOfRangeException(nameof(row));
        if (CurrentPlayer.Scoresheet.IsCellFilled(Column.Announcement, row))
            throw new DomainException($"Row {row} in the Announcement column is already filled.", DomainErrorCode.AnnouncementFilled);

        AnnouncedRow = row;
    }

    public void WriteScore(Column column, Row row)
    {
        if (IsGameOver)
            throw new DomainException("The game is already over.", DomainErrorCode.GameOver);

        if (RollNumber == 0)
            throw new DomainException("You must roll at least once before writing a score.", DomainErrorCode.RollFirst);

        if (AnnouncedRow is not null && (column != Column.Announcement || row != AnnouncedRow.Value))
            throw new DomainException(
                $"You announced {AnnouncedRow.Value}; you must write it in the Announcement column this turn.",
                DomainErrorCode.AnnouncementRequired);

        if (!Columns.Contains(column))
            throw new DomainException($"Column {column} is not part of this sheet.", DomainErrorCode.ColumnNotInSheet);

        var context = new TurnContext(
            Phase,
            AnnouncedRow,
            AllDiceThrownThisRoll,
            GetDirectedRow(),
            IsObligatoryUnlocked());
        var availableRows = ColumnValidator.GetAvailableRows(
            column, CurrentPlayer.Scoresheet.GetColumnCells(column), context);

        if (!availableRows.Contains(row))
            throw new DomainException($"Cannot write to [{column}][{row}] under current rules.", DomainErrorCode.CellNotAvailable);

        int score = _engine.Calculate(CurrentDice.Values, row, RollNumber);

        // Maximum column: write the theoretical maximum when achieved; otherwise
        // allow a 0 (scratch) so the game can never deadlock.
        if (column == Column.Maximum)
        {
            int maxScore = _engine.GetMaximum(row);
            if (score != maxScore)
                score = 0;
        }

        int writingPlayerIndex = CurrentPlayerIndex;
        CurrentPlayer.Scoresheet.WriteScore(column, row, score);
        _domainEvents.Add(new CellFilledEvent(column, row, score, DateTime.UtcNow));

        if (column == Column.Announcement)
        {
            LastAnnouncementRow = row;
            LastAnnouncementPlayerIndex = writingPlayerIndex;
        }

        if (IsGameOver)
            _domainEvents.Add(new GameCompletedEvent(GetResult(), DateTime.UtcNow));

        AdvanceTurn();
    }

    public int PreviewScore(Row row)
    {
        if (RollNumber == 0) return 0;
        return _engine.Calculate(CurrentDice.Values, row, RollNumber);
    }

    public int GetMaximumScore(Row row) => _engine.GetMaximum(row);

    public GameResult GetResult()
    {
        if (!IsGameOver) return GameResult.InProgress;
        if (Players.Count == 1) return GameResult.PlayerOneWins;

        int bestScore = Players.Max(player => player.Scoresheet.FinalScore ?? 0);
        int winnerIndex = -1;
        int winners = 0;
        for (int i = 0; i < Players.Count; i++)
        {
            if ((Players[i].Scoresheet.FinalScore ?? 0) != bestScore) continue;
            winners++;
            winnerIndex = i;
        }

        if (winners != 1) return GameResult.Draw;
        return winnerIndex switch
        {
            0 => GameResult.PlayerOneWins,
            1 => GameResult.PlayerTwoWins,
            2 => GameResult.PlayerThreeWins,
            _ => GameResult.PlayerFourWins
        };
    }

    private Row? GetDirectedRow()
    {
        if (!Columns.Contains(Column.Directed)) return null;
        if (LastAnnouncementRow is null) return null;

        if (Mode == GameMode.SinglePlayer) return LastAnnouncementRow;
        return LastAnnouncementPlayerIndex != CurrentPlayerIndex ? LastAnnouncementRow : null;
    }

    private bool IsObligatoryUnlocked()
    {
        if (!Columns.Contains(Column.Obligatory)) return false;

        return Columns
            .Where(column => column is not Column.Obligatory and not Column.Maximum)
            .All(column => CurrentPlayer.Scoresheet
                .GetColumnCells(column)
                .Values
                .All(value => value.HasValue));
    }

    private void AdvanceTurn()
    {
        RollNumber = 0;
        AnnouncedRow = null;
        AllDiceThrownThisRoll = false;
        CurrentDice = new DiceSet(CurrentDice.Dice.Select(d => d.WithHeld(false)).ToList());

        if (!IsGameOver)
            CurrentPlayerIndex = NextActivePlayerIndex();
    }

    private int NextActivePlayerIndex()
    {
        for (int offset = 1; offset <= Players.Count; offset++)
        {
            int candidate = (CurrentPlayerIndex + offset) % Players.Count;
            if (!Players[candidate].Scoresheet.IsComplete)
                return candidate;
        }
        return CurrentPlayerIndex;
    }

    public GameSnapshot ToSnapshot() => new(
        Id,
        Mode,
        CurrentPlayerIndex,
        Players.Select(p => new PlayerSnapshot(
            p.Name,
            p.Scoresheet.GetAllCells()
                .SelectMany(column => column.Value.Select(cell => new CellSnapshot(column.Key, cell.Key, cell.Value)))
                .ToList())).ToList(),
        CurrentDice.Dice.ToList(),
        RollNumber,
        AnnouncedRow,
        AllDiceThrownThisRoll,
        Columns,
        LastAnnouncementRow,
        LastAnnouncementPlayerIndex,
        Rules.DiceCount,
        CompletionRecorded,
        Rules,
        GameRuleset.CurrentVersion,
        BotDifficulty);

    public static YambGame FromSnapshot(GameSnapshot snapshot, GameRuleset? rules = null, Random? rng = null)
    {
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));
        if (snapshot.Players is null || snapshot.Players.Count == 0)
            throw new DomainException("Saved game has no players.");
        if (snapshot.Players.Count > 4)
            throw new DomainException("Saved game has too many players.");
        if (snapshot.Players.Any(player => player is null))
            throw new DomainException("Saved game contains an empty player.");
        if (!Enum.IsDefined(snapshot.Mode))
            throw new DomainException("Saved game has an invalid mode.");
        if (snapshot.RulesVersion > GameRuleset.CurrentVersion)
            throw new DomainException(
                $"Saved game uses rules version {snapshot.RulesVersion}, but this build supports up to {GameRuleset.CurrentVersion}.");

        var ruleset = snapshot.Rules?.Normalized() ?? (rules ?? GameRuleset.Default).Normalized();
        if (snapshot.Rules is null)
        {
            // Legacy snapshots did not store the ruleset, only the dice count.
            var legacyDiceCount = Math.Clamp(snapshot.DiceCount, 5, 6);
            if (legacyDiceCount != ruleset.DiceCount)
            {
                ruleset = ruleset with
                {
                    DiceCount = legacyDiceCount,
                    ScoringDiceCount = Math.Min(ruleset.ScoringDiceCount, legacyDiceCount)
                };
            }
        }

        var activeColumns = (snapshot.Columns is { Count: > 0 }
            ? snapshot.Columns
            : snapshot.Players.SelectMany(player => player.Cells ?? Array.Empty<CellSnapshot>())
                .Where(cell => cell is not null)
                .Select(cell => cell.Column))
            .Where(column => Enum.IsDefined(column))
            .Distinct()
            .ToList();

        if (activeColumns.Count == 0)
            activeColumns = SheetDefinitions.DefaultColumns.ToList();

        var players = snapshot.Players
            .Select(ps => Player.Restore(
                ps.Name,
                Scoresheet.Restore(ruleset, ps.Cells ?? Array.Empty<CellSnapshot>(), activeColumns)))
            .ToList();
        if (players.Select(player => player.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != players.Count)
            throw new DomainException("Player names must be unique.", DomainErrorCode.InvalidPlayerName);

        int rollNumber = Math.Clamp(snapshot.RollNumber, 0, ruleset.MaxRollsPerTurn);

        Row? announcedRow = rollNumber > 0 && snapshot.AnnouncedRow.HasValue &&
                            Enum.IsDefined(snapshot.AnnouncedRow.Value)
            ? snapshot.AnnouncedRow
            : null;

        Row? lastAnnouncementRow = snapshot.LastAnnouncementRow.HasValue &&
                                   Enum.IsDefined(snapshot.LastAnnouncementRow.Value)
            ? snapshot.LastAnnouncementRow
            : null;

        int? lastAnnouncementPlayerIndex =
            snapshot.LastAnnouncementPlayerIndex is int announcer &&
            announcer >= 0 && announcer < players.Count
                ? announcer
                : null;

        var dice = snapshot.Dice is null
            ? new List<Die>()
            : snapshot.Dice
                .Where(die => die is not null && die.Value >= 1 && die.Value <= 6)
                .Take(ruleset.DiceCount)
                .Select(die => new Die(die.Value, rollNumber > 0 && die.IsHeld))
                .ToList();
        while (dice.Count < ruleset.DiceCount) dice.Add(new Die(1));

        return new YambGame(snapshot.Mode, players, ruleset, rng, snapshot.Id, activeColumns, Math.Clamp(snapshot.BotDifficulty, 0, 3))
        {
            CurrentPlayerIndex = Math.Clamp(snapshot.CurrentPlayerIndex, 0, players.Count - 1),
            CurrentDice = new DiceSet(dice),
            RollNumber = rollNumber,
            AnnouncedRow = announcedRow,
            LastAnnouncementRow = lastAnnouncementRow,
            LastAnnouncementPlayerIndex = lastAnnouncementPlayerIndex,
            AllDiceThrownThisRoll = rollNumber > 0 && snapshot.AllDiceThrownThisRoll,
            CompletionRecorded = snapshot.CompletionRecorded
        };
    }
}

