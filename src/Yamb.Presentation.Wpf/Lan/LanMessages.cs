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
    GetSession,
    RequestRematch,
    Ping,
    PreviewScore
}

public enum LanErrorCode
{
    None = 0,
    InvalidRequest,
    UnknownRequest,
    InvalidGame,
    NoGame,
    InvalidMove,
    GameNotFound,
    GameOver,
    InvalidState,
    ServerError,
    IncompatibleClient,
    BadPin,
    TooManyAttempts,
    HostBusy,
    HostRejected,
    InvalidName,
    NameTaken,
    InvalidMessage,
    ConnectionClosed,
    NoResponse,
    MoveOutcomeUnknown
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
    public LanErrorCode ErrorCode { get; set; }
    public string? Error { get; set; }
    public GameDto? Game { get; set; }
    public List<AvailableMoveDto>? Moves { get; set; }
    public int? PreviewScore { get; set; }
    public Guid? CurrentGameId { get; set; }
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
    public LanErrorCode ErrorCode { get; set; }
    public string? Error { get; set; }
    public Guid GameId { get; set; }
    public int PlayerIndex { get; set; }
    public string? HostName { get; set; }
    public string? GuestName { get; set; }
    public string? ReconnectToken { get; set; }
    public string? CertificateAuthTag { get; set; }
    public string? HostFingerprint { get; set; }
}

/// <summary>
/// Stable LAN failure with a machine-readable code. UI text is localized from
/// the code instead of matching English error strings.
/// </summary>
public class LanException : Exception
{
    public LanException(LanErrorCode code, string? message = null, Exception? innerException = null)
        : base(message ?? DefaultMessage(code), innerException)
    {
        Code = code;
    }

    public LanErrorCode Code { get; }

    public static string DefaultMessage(LanErrorCode code) => code switch
    {
        LanErrorCode.InvalidRequest => "Invalid request.",
        LanErrorCode.UnknownRequest => "Unknown request.",
        LanErrorCode.InvalidGame => "Invalid game.",
        LanErrorCode.NoGame => "No game.",
        LanErrorCode.InvalidMove => "Invalid move.",
        LanErrorCode.GameNotFound => "Game not found.",
        LanErrorCode.GameOver => "The game is already over.",
        LanErrorCode.InvalidState => "Invalid game state.",
        LanErrorCode.ServerError => "LAN server error.",
        LanErrorCode.IncompatibleClient => "Incompatible client.",
        LanErrorCode.BadPin => "Invalid PIN.",
        LanErrorCode.TooManyAttempts => "Too many PIN attempts. Try again later.",
        LanErrorCode.HostBusy => "Host already has a guest.",
        LanErrorCode.HostRejected => "Host rejected the connection.",
        LanErrorCode.InvalidName => "Invalid player name.",
        LanErrorCode.NameTaken => "Player name is already taken.",
        LanErrorCode.InvalidMessage => "Invalid LAN message.",
        LanErrorCode.ConnectionClosed => "LAN connection closed.",
        LanErrorCode.NoResponse => "Host did not respond.",
        LanErrorCode.MoveOutcomeUnknown => "LAN connection dropped while sending the move.",
        _ => "LAN request failed."
    };

    public static LanErrorCode FromLegacyMessage(string? message) => message switch
    {
        "Invalid PIN." => LanErrorCode.BadPin,
        "Host rejected the connection." => LanErrorCode.HostRejected,
        "Host already has a guest." => LanErrorCode.HostBusy,
        "Incompatible client." => LanErrorCode.IncompatibleClient,
        "No game." => LanErrorCode.NoGame,
        "Invalid game." => LanErrorCode.InvalidGame,
        "Unknown request." => LanErrorCode.UnknownRequest,
        "Host did not respond." => LanErrorCode.HostRejected,
        _ => LanErrorCode.None
    };
}

/// <summary>
/// Thrown when a mutating request lost its connection and was deliberately not
/// replayed. The host may or may not have applied it; callers must resync from
/// the host before showing the failure as final.
/// </summary>
public sealed class LanRequestOutcomeUnknownException : LanException
{
    public LanRequestOutcomeUnknownException(LanMethod method)
        : base(LanErrorCode.MoveOutcomeUnknown,
            $"LAN connection closed while sending {method}. The move may or may not have been applied.")
    {
        Method = method;
    }

    public LanMethod Method { get; }
}
