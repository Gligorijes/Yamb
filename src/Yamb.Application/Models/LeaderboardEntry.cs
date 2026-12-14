namespace Yamb.Application.Models;

public sealed record LeaderboardEntry(
    Guid Id,
    int ColumnCount,
    string Participants,
    int Score,
    DateTime AchievedAt);
