using Yamb.Application.Exceptions;
using Yamb.Domain.Exceptions;

namespace Yamb.Presentation.Wpf;

public static class ErrorText
{
    private static readonly IReadOnlyDictionary<string, string> CodeKeys =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ErrorCode.PlayerNameRequired] = "L.Error.NameRequired",
            [ErrorCode.PlayerNameEmpty] = "L.Error.NameEmpty",
            [ErrorCode.PlayerRequired] = "L.Error.PlayerRequired",
            [ErrorCode.TooManyPlayers] = "L.Error.TooManyPlayers",
            [ErrorCode.DamagedGame] = "L.Error.GameDamaged",
            [ErrorCode.GameOver] = "L.Error.GameOver",
            [ErrorCode.SinglePlayerCount] = "L.Error.SinglePlayerCount",
            [ErrorCode.TwoPlayerCount] = "L.Error.TwoPlayerCount",
            [ErrorCode.RollFirst] = "L.Error.RollFirst",
            [ErrorCode.HoldsAfterFinal] = "L.Error.HoldsAfterFinal",
            [ErrorCode.MaxRolls] = "L.Error.MaxRolls",
            [ErrorCode.AnnouncePhase] = "L.Error.AnnouncePhase",
            [ErrorCode.AlreadyAnnounced] = "L.Error.AlreadyAnnounced",
            [ErrorCode.WriteBeforeRoll] = "L.Error.WriteBeforeRoll",
            [ErrorCode.InvalidPlayerIndex] = "L.Error.InvalidPlayer",
            [ErrorCode.GameNotFound] = "L.Error.GameNotFound",
            [ErrorCode.AnnouncedRowMismatch] = "L.Error.WriteAnnouncement",
            [ErrorCode.MoveNotAvailable] = "L.Error.NotAvailable",
            [ErrorCode.MaximumColumn] = "L.Error.MaximumColumn",
            [ErrorCode.AnnouncementFilled] = "L.Error.AnnouncementFilled",
            [ErrorCode.ColumnNotInSheet] = "L.Error.ColumnMissing",
            [ErrorCode.CellAlreadyFilled] = "L.Error.NotAvailable",
            [ErrorCode.HandHoldBlocked] = "L.Error.HandHoldBlocked"
        };

    public static string From(Exception exception)
    {
        if (Localization.Language == AppLanguage.English) return exception.Message;

        string? code = exception switch
        {
            DomainException domain => domain.Code,
            GameException game => game.Code,
            _ => null
        };

        if (code is not null && CodeKeys.TryGetValue(code, out string? key))
            return Localization.Text(key);

        // Older exceptions and third-party failures have no code. Keep the
        // message fallback so they still get a useful (if English) message.
        return TranslateDynamic(exception.Message);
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

        if (message.StartsWith("You announced ", StringComparison.Ordinal))
            return Localization.Text("L.Error.WriteAnnouncement");

        if (message.StartsWith("Cannot write to [", StringComparison.Ordinal))
            return Localization.Text("L.Error.NotAvailable");

        if (message.StartsWith("Maximum column requires ", StringComparison.Ordinal))
            return Localization.Text("L.Error.MaximumColumn");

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

        return message;
    }
}
