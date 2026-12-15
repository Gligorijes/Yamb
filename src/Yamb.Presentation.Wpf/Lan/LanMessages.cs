using Yamb.Application.DTOs;
using Yamb.Domain.Enums;

namespace Yamb.Presentation.Wpf.Lan;

public enum LanMethod
{
    GetGame,
    RollDice,
    ToggleHold,
    Announce,
    WriteScore,
    GetAvailableMoves,
    GetAnnouncementCandidates,
    Ping
}

public sealed class LanRequest
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public LanMethod Method { get; set; }
    public Guid GameId { get; set; }
    public int PlayerIndex { get; set; }
    public int DieIndex { get; set; }
    public Row Row { get; set; } = Row.Ones;
    public Column Column { get; set; } = Column.Downward;
}

public sealed class LanResponse
{
    public string Id { get; set; } = string.Empty;
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public GameDto? Game { get; set; }
    public List<AvailableMoveDto>? Moves { get; set; }
}

public sealed class LanHello
{
    public string Kind { get; set; } = LanProtocol.Kind;
    public int ProtocolVersion { get; set; } = LanProtocol.Version;
    public string? PlayerName { get; set; }
    public string? Pin { get; set; }
    public string? ReconnectToken { get; set; }
}

public sealed class LanWelcome
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public Guid GameId { get; set; }
    public int PlayerIndex { get; set; }
    public string? HostName { get; set; }
    public string? GuestName { get; set; }
    public string? ReconnectToken { get; set; }
    public string? CertificateAuthTag { get; set; }
    public string? HostFingerprint { get; set; }
}
