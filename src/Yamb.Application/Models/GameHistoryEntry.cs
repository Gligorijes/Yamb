using Yamb.Application.DTOs;
using Yamb.Domain.Enums;

namespace Yamb.Application.Models;

public sealed record GameHistoryEntry(
    Guid GameId,
    GameMode Mode,
    int ColumnCount,
    int DiceCount,
    DateTime CompletedAt,
    IReadOnlyList<PlayerScoreDto> Players);
