namespace Yamb.Domain.Exceptions;

/// <summary>
/// Stable identifiers for errors that cross the domain/application boundary.
/// The UI localizes by code instead of matching English message text.
/// </summary>
public static class ErrorCode
{
    public const string PlayerRequired = "player_required";
    public const string TooManyPlayers = "too_many_players";
    public const string SinglePlayerCount = "single_player_count";
    public const string TwoPlayerCount = "two_player_count";
    public const string MaxRolls = "max_rolls";
    public const string RollFirst = "roll_first";
    public const string HoldsAfterFinal = "holds_after_final";
    public const string HandHoldBlocked = "hand_hold_blocked";
    public const string AnnouncePhase = "announce_phase";
    public const string AlreadyAnnounced = "already_announced";
    public const string AnnouncementFilled = "announcement_filled";
    public const string GameOver = "game_over";
    public const string WriteBeforeRoll = "write_before_roll";
    public const string AnnouncedRowMismatch = "announced_row_mismatch";
    public const string ColumnNotInSheet = "column_not_in_sheet";
    public const string MoveNotAvailable = "move_not_available";
    public const string MaximumColumn = "maximum_column";
    public const string DamagedGame = "damaged_game";
    public const string PlayerNameEmpty = "player_name_empty";
    public const string CellAlreadyFilled = "cell_already_filled";
    public const string PlayerNameRequired = "player_name_required";
    public const string InvalidPlayerIndex = "invalid_player_index";
    public const string GameNotFound = "game_not_found";
}
