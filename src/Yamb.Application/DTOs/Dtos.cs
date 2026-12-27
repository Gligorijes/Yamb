using Yamb.Application.Models;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;

namespace Yamb.Application.DTOs;

public record DieDto(int Value, bool IsHeld);

public record DiceSetDto(IReadOnlyList<DieDto> Dice);

public record BonusesDto(int? NumbersBonus, int? MaxMinBonus, int? CombinationsBonus);

public record ScoresheetDto(
    IReadOnlyDictionary<Column, IReadOnlyDictionary<Row, int?>> Cells,
    IReadOnlyDictionary<Column, BonusesDto> Bonuses,
    IReadOnlyDictionary<Row, int?> RowTotals,
    BonusesDto BonusTotals,
    IReadOnlyDictionary<Column, int> ColumnTotals,
    int CurrentScore,
    int FilledCells,
    int TotalCells,
    int? FinalScore);

public record PlayerDto(string Name, ScoresheetDto Scoresheet);

public record GameDto(
    Guid Id,
    GameMode Mode,
    IReadOnlyList<Column> Columns,
    IReadOnlyList<PlayerDto> Players,
    int CurrentPlayerIndex,
    DiceSetDto Dice,
    int RollNumber,
    Row? AnnouncedRow,
    bool AllDiceThrownThisRoll,
    bool IsGameOver,
    GameResult Result)
{
    /// <summary>Rule-driven values exposed so frontends do not hardcode UI rules.</summary>
    public RollPhase Phase { get; init; }

    public int MaxRollsPerTurn { get; init; }

    public int ScoringDiceCount { get; init; }

    public Row? DirectedRow { get; init; }

    public bool ObligatoryUnlocked { get; init; }

    public Row? LastAnnouncementRow { get; init; }

    public int? LastAnnouncementPlayerIndex { get; init; }

    public BotDifficulty BotDifficulty { get; init; } = BotDifficulty.Hard;

    public bool CompletionRecorded { get; init; }

    public IReadOnlyList<AchievementDto> UnlockedAchievements { get; init; } = Array.Empty<AchievementDto>();
}

public record AvailableMoveDto(Column Column, Row Row, int PreviewScore);

public record PlayerScoreDto(string Name, int Score);

public record LeaderboardEntryDto(
    int Rank,
    int ColumnCount,
    string Participants,
    int Score,
    DateTime AchievedAt,
    int DiceCount = 6,
    GameMode Mode = GameMode.SinglePlayer);

public record GameHistoryEntryDto(
    Guid GameId,
    GameMode Mode,
    int ColumnCount,
    int DiceCount,
    DateTime CompletedAt,
    IReadOnlyList<PlayerScoreDto> Players);

public record GameStatsDto(
    int TotalGames,
    int SoloGames,
    int LocalGames,
    int BotGames,
    int LanGames,
    int BotWins,
    int BotLosses,
    int BotDraws,
    int BestScore,
    int AverageScore,
    int CurrentBotWinStreak,
    IReadOnlyList<GameHistoryEntryDto> RecentGames);

public record PlayerStatsDto(
    string Name,
    int Games,
    int Wins,
    int Draws,
    int AverageScore,
    int BestScore,
    DateTime LastPlayed,
    int BotGames,
    int BotWins);

public record AchievementDto(
    string Id,
    string NameKey,
    string DescriptionKey,
    string Glyph,
    bool Unlocked,
    DateTime? UnlockedAt);

public record SavedPlayerSummaryDto(string Name, int Score, int FilledCells);

public record GameSummaryDto(
    Guid Id,
    GameMode Mode,
    string PlayerNames,
    DateTime SavedAt,
    int ColumnCount,
    int DiceCount,
    int TotalCells,
    int CurrentPlayerIndex,
    IReadOnlyList<SavedPlayerSummaryDto> Players)
{
    public static GameSummaryDto FromGame(YambGame game, DateTime savedAt) => new(
        game.Id,
        game.Mode,
        string.Join(" vs ", game.Players.Select(p => p.Name)),
        savedAt,
        game.Columns.Count,
        game.Rules.DiceCount,
        game.CurrentPlayer.Scoresheet.TotalCellCount,
        game.CurrentPlayerIndex,
        game.Players
            .Select(p => new SavedPlayerSummaryDto(
                p.Name,
                p.Scoresheet.CurrentScore,
                p.Scoresheet.FilledCellCount))
            .ToList());
}

public record StartGameCommand(
    GameMode Mode,
    IReadOnlyList<string> PlayerNames,
    SheetVariant Variant = SheetVariant.Seven,
    int DiceCount = 6,
    bool LanHost = false,
    string? LanAddress = null,
    int? LanPort = null,
    BotDifficulty BotDifficulty = BotDifficulty.Hard);
