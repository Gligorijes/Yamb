using Yamb.Domain.Enums;

namespace Yamb.Application.Models;

public static class AchievementIds
{
    public const string FirstGame = "first_game";
    public const string FirstJamb = "first_jamb";
    public const string HandJamb = "hand_jamb";
    public const string SixtyClub = "sixty_club";
    public const string PerfectBalance = "perfect_balance";
    public const string StraightShooter = "straight_shooter";
    public const string BotNormal = "bot_normal";
    public const string BotHard = "bot_hard";
    public const string BotExpert = "bot_expert";
    public const string BotMaster = "bot_master";
    public const string FullTable = "full_table";
    public const string FullBoard = "full_board";
    public const string FiveDice = "five_dice";
    public const string LanGame = "lan_game";
    public const string TenGames = "ten_games";
    public const string HundredGames = "hundred_games";
}

public sealed record AchievementDefinition(
    string Id,
    string NameKey,
    string DescriptionKey,
    string Glyph);

public sealed record GameAchievementContext(
    Guid GameId,
    GameMode Mode,
    int ColumnCount,
    int DiceCount,
    BotDifficulty BotDifficulty,
    int PlayerCount,
    bool HumanWonVersusBot,
    bool AnyYamb,
    bool HandYamb,
    bool UpperBonus,
    bool MaxMinBonus,
    bool AnyStraight);

public static class AchievementCatalog
{
    public static IReadOnlyList<AchievementDefinition> All { get; } = new[]
    {
        new AchievementDefinition(AchievementIds.FirstGame, "L.Achievements.FirstGame.Name", "L.Achievements.FirstGame.Desc", "★"),
        new AchievementDefinition(AchievementIds.FirstJamb, "L.Achievements.FirstJamb.Name", "L.Achievements.FirstJamb.Desc", "✦"),
        new AchievementDefinition(AchievementIds.HandJamb, "L.Achievements.HandJamb.Name", "L.Achievements.HandJamb.Desc", "♛"),
        new AchievementDefinition(AchievementIds.SixtyClub, "L.Achievements.SixtyClub.Name", "L.Achievements.SixtyClub.Desc", "▲"),
        new AchievementDefinition(AchievementIds.PerfectBalance, "L.Achievements.PerfectBalance.Name", "L.Achievements.PerfectBalance.Desc", "◆"),
        new AchievementDefinition(AchievementIds.StraightShooter, "L.Achievements.StraightShooter.Name", "L.Achievements.StraightShooter.Desc", "≡"),
        new AchievementDefinition(AchievementIds.BotNormal, "L.Achievements.BotNormal.Name", "L.Achievements.BotNormal.Desc", "○"),
        new AchievementDefinition(AchievementIds.BotHard, "L.Achievements.BotHard.Name", "L.Achievements.BotHard.Desc", "●"),
        new AchievementDefinition(AchievementIds.BotExpert, "L.Achievements.BotExpert.Name", "L.Achievements.BotExpert.Desc", "◐"),
        new AchievementDefinition(AchievementIds.BotMaster, "L.Achievements.BotMaster.Name", "L.Achievements.BotMaster.Desc", "♔"),
        new AchievementDefinition(AchievementIds.FullTable, "L.Achievements.FullTable.Name", "L.Achievements.FullTable.Desc", "♣"),
        new AchievementDefinition(AchievementIds.FullBoard, "L.Achievements.FullBoard.Name", "L.Achievements.FullBoard.Desc", "■"),
        new AchievementDefinition(AchievementIds.FiveDice, "L.Achievements.FiveDice.Name", "L.Achievements.FiveDice.Desc", "⚄"),
        new AchievementDefinition(AchievementIds.LanGame, "L.Achievements.LanGame.Name", "L.Achievements.LanGame.Desc", "∞"),
        new AchievementDefinition(AchievementIds.TenGames, "L.Achievements.TenGames.Name", "L.Achievements.TenGames.Desc", "✚"),
        new AchievementDefinition(AchievementIds.HundredGames, "L.Achievements.HundredGames.Name", "L.Achievements.HundredGames.Desc", "♕")
    };
}
