using Yamb.Domain.Enums;

namespace Yamb.Application.Models;

public sealed record LeaderboardFilter(int? ColumnCount = null, int? DiceCount = null, GameMode? Mode = null);

public sealed record LeaderboardEntry(
    Guid Id,
    int ColumnCount,
    string Participants,
    int Score,
    DateTime AchievedAt,
    int DiceCount = 6,
    GameMode Mode = GameMode.SinglePlayer);
