using Yamb.Application.Exceptions;
using Yamb.Domain.Exceptions;
using Yamb.Presentation.Wpf.Lan;

namespace Yamb.Presentation.Wpf;

public static class ErrorText
{
    public static string From(Exception exception)
    {
        if (exception is DomainException domain)
            return FromDomain(domain);

        if (exception is GameException gameEx)
            return FromGame(gameEx);

        if (exception is LanException lan)
            return FromLan(lan);

        if (Localization.Language == AppLanguage.English) return exception.Message;

        return TranslateDynamic(exception.Message);
    }

    private static string FromLan(LanException ex)
    {
        if (Localization.Language == AppLanguage.English) return ex.Message;

        return ex.Code switch
        {
            LanErrorCode.BadPin => Localization.Text("L.New.LanBadPin"),
            LanErrorCode.HostRejected => Localization.Text("L.New.LanRejected"),
            LanErrorCode.HostBusy => Localization.Text("L.New.LanHostBusy"),
            LanErrorCode.IncompatibleClient => Localization.Text("L.New.LanIncompatible"),
            LanErrorCode.TooManyAttempts => Localization.Text("L.New.LanTooManyAttempts"),
            LanErrorCode.InvalidName => Localization.Text("L.New.LanInvalidName"),
            LanErrorCode.NameTaken => Localization.Text("L.New.LanNameTaken"),
            LanErrorCode.ServerError => Localization.Text("L.New.LanServerError"),
            LanErrorCode.NoGame => Localization.Text("L.New.LanNoGame"),
            LanErrorCode.NoResponse => Localization.Text("L.New.LanNoResponse"),
            LanErrorCode.InvalidMessage => Localization.Text("L.New.LanRequestFailed"),
            LanErrorCode.InvalidGame => Localization.Text("L.New.LanRequestFailed"),
            LanErrorCode.UnknownRequest => Localization.Text("L.New.LanRequestFailed"),
            LanErrorCode.ConnectionClosed => Localization.Text("L.Game.LanDisconnected"),
            LanErrorCode.MoveOutcomeUnknown => Localization.Text("L.Game.LanOutcomeUnknown"),
            _ => TranslateDynamic(ex.Message)
        };
    }

    private static string FromGame(GameException ex)
    {
        if (Localization.Language == AppLanguage.English) return ex.Message;

        return ex.Code switch
        {
            GameErrorCode.GameNotFound => Localization.Text("L.Error.GameNotFound"),
            GameErrorCode.InvalidRequest => TranslateDynamic(ex.Message),
            GameErrorCode.InvalidState => TranslateDynamic(ex.Message),
            _ => TranslateDynamic(ex.Message)
        };
    }

    private static string FromDomain(DomainException ex)
    {
        if (Localization.Language == AppLanguage.English) return ex.Message;

        return ex.Code switch
        {
            DomainErrorCode.RollFirst => Localization.Text("L.Error.RollFirst"),
            DomainErrorCode.MaxRolls => Localization.Text("L.Error.MaxRolls"),
            DomainErrorCode.HoldsAfterFinal => Localization.Text("L.Error.HoldsAfterFinal"),
            DomainErrorCode.HoldWouldBlockHand => Localization.Text("L.Error.HoldWouldBlockHand"),
            DomainErrorCode.AnnouncePhase => Localization.Text("L.Error.AnnouncePhase"),
            DomainErrorCode.AlreadyAnnounced => Localization.Text("L.Error.AlreadyAnnounced"),
            DomainErrorCode.AnnouncementFilled => Localization.Text("L.Error.AnnouncementFilled"),
            DomainErrorCode.AnnouncementRequired => Localization.Text("L.Error.WriteAnnouncement"),
            DomainErrorCode.CellNotAvailable => Localization.Text("L.Error.NotAvailable"),
            DomainErrorCode.ColumnNotInSheet => Localization.Text("L.Error.ColumnMissing"),
            DomainErrorCode.MaximumRequiresMax => Localization.Text("L.Error.MaximumColumn"),
            DomainErrorCode.GameOver => Localization.Text("L.Error.GameOver"),
            DomainErrorCode.NotYourTurn => TranslateDynamic(ex.Message),
            DomainErrorCode.InvalidPlayerIndex => Localization.Text("L.Error.InvalidPlayer"),
            DomainErrorCode.InvalidPlayerName => TranslateDynamic(ex.Message),
            _ => TranslateDynamic(ex.Message)
        };
    }

    private static string TranslateDynamic(string message)
    {
        if (message.StartsWith("It is ", StringComparison.Ordinal) &&
            message.EndsWith("'s turn.", StringComparison.Ordinal))
        {
            int start = "It is ".Length;
            int length = message.Length - start - "'s turn.".Length;
            return Localization.Format("L.Error.OtherTurn", message.Substring(start, length));
        }

        if (message.StartsWith("Invalid player index ", StringComparison.Ordinal))
            return Localization.Text("L.Error.InvalidPlayer");

        if (message.StartsWith("No saved game found with id ", StringComparison.Ordinal))
            return Localization.Text("L.Error.GameNotFound");

        if (message.StartsWith("You announced ", StringComparison.Ordinal))
            return Localization.Text("L.Error.WriteAnnouncement");

        if (message.StartsWith("Cannot write to [", StringComparison.Ordinal))
            return Localization.Text("L.Error.NotAvailable");

        if (message.StartsWith("Cell [", StringComparison.Ordinal) &&
            message.EndsWith(" is already filled.", StringComparison.Ordinal))
        {
            return Localization.Text("L.Error.CellFilled");
        }

        if (message.StartsWith("Maximum column requires ", StringComparison.Ordinal))
            return Localization.Text("L.Error.MaximumColumn");

        if (message.StartsWith("Cannot hold this die", StringComparison.Ordinal))
            return Localization.Text("L.Error.HoldWouldBlockHand");

        if (message.StartsWith("Maximum ", StringComparison.Ordinal) &&
            message.Contains("rolls per turn", StringComparison.Ordinal))
        {
            return Localization.Text("L.Error.MaxRolls");
        }

        if (message.StartsWith("Row ", StringComparison.Ordinal) &&
            message.Contains("Announcement column", StringComparison.Ordinal))
        {
            return Localization.Text("L.Error.AnnouncementFilled");
        }

        if (message.StartsWith("Column ", StringComparison.Ordinal) &&
            message.EndsWith(" is not part of this sheet.", StringComparison.Ordinal))
        {
            return Localization.Text("L.Error.ColumnMissing");
        }

        if (message.StartsWith("Cannot write to any cell", StringComparison.Ordinal))
            return Localization.Text("L.Error.NotAvailable");

        // Generic messages that may come from GameException/others
        return message switch
        {
            "At least one player name is required." => Localization.Text("L.Error.NameRequired"),
            "Player name cannot be empty." => Localization.Text("L.Error.NameEmpty"),
            "Player names cannot be empty." => Localization.Text("L.Error.NameEmpty"),
            "Player name can be at most 32 characters." => Localization.Text("L.Error.NameTooLong"),
            "Player name contains invalid characters." => Localization.Text("L.Error.NameInvalid"),
            "Player names must be unique." => Localization.Text("L.Error.NameUnique"),
            "At least one player is required." => Localization.Text("L.Error.PlayerRequired"),
            "Yamb supports at most 4 players." => Localization.Text("L.Error.TooManyPlayers"),
            "Yamb supports at most 2 players." => Localization.Text("L.Error.TooManyPlayers"),
            "This saved game is damaged and cannot be loaded." => Localization.Text("L.Error.GameDamaged"),
            "The game is already over." => Localization.Text("L.Error.GameOver"),
            "Single player mode requires exactly one player." => Localization.Text("L.Error.SinglePlayerCount"),
            "Two player mode requires exactly two players." => Localization.Text("L.Error.TwoPlayerCount"),
            "Local multiplayer requires between two and four players." => Localization.Text("L.Error.TwoPlayerCount"),
            "Invalid PIN." => Localization.Text("L.New.LanBadPin"),
            "Host rejected the connection." => Localization.Text("L.New.LanRejected"),
            "Host already has a guest." => Localization.Text("L.New.LanHostBusy"),
            "Incompatible client." => Localization.Text("L.New.LanIncompatible"),
            "Host did not respond." => Localization.Text("L.New.LanNoResponse"),
            "No response from host." => Localization.Text("L.New.LanNoResponse"),
            "LAN request failed." => Localization.Text("L.New.LanRequestFailed"),
            "LAN connection closed." => Localization.Text("L.Game.LanDisconnected"),
            "Roll the dice first." => Localization.Text("L.Error.RollFirst"),
            "Cannot change holds after the final roll." => Localization.Text("L.Error.HoldsAfterFinal"),
            "Announcement can only be made after the first roll." => Localization.Text("L.Error.AnnouncePhase"),
            "A row has already been announced this turn." => Localization.Text("L.Error.AlreadyAnnounced"),
            "You must roll at least once before writing a score." => Localization.Text("L.Error.WriteBeforeRoll"),
            _ => message
        };
    }
}
