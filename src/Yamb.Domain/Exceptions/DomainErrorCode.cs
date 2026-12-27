namespace Yamb.Domain.Exceptions;

public enum DomainErrorCode
{
    Unknown = 0,
    InvalidMove,
    NotYourTurn,
    InvalidPlayerIndex,
    RollFirst,
    MaxRolls,
    HoldsAfterFinal,
    HoldWouldBlockHand,
    AnnouncePhase,
    AlreadyAnnounced,
    AnnouncementFilled,
    AnnouncementRequired,
    CellFilled,
    CellNotAvailable,
    ColumnNotInSheet,
    MaximumRequiresMax,
    GameOver,
    InvalidState,
    InvalidPlayerName
}
