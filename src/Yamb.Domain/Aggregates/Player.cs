using Yamb.Domain.Enums;
using Yamb.Domain.Exceptions;
using Yamb.Domain.Rules;

namespace Yamb.Domain.Aggregates;

public sealed class Player
{
    public const int MaxNameLength = 32;

    public string Name { get; }

    public Scoresheet Scoresheet { get; }

    public Player(string name, GameRuleset? rules = null, IReadOnlyList<Column>? columns = null)
    {
        Name = NormalizeName(name);
        Scoresheet = new Scoresheet(rules, columns);
    }

    private Player(string name, Scoresheet scoresheet)
    {
        Name = name;
        Scoresheet = scoresheet;
    }

    public static Player Restore(string name, Scoresheet scoresheet) =>
        new(NormalizeName(name), scoresheet);

    /// <summary>
    /// Single name rule shared by local games, LAN handshakes and snapshot restore:
    /// trimmed, non-empty, at most 32 characters and free of control characters.
    /// </summary>
    public static string NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Player name cannot be empty.", DomainErrorCode.InvalidPlayerName);

        string trimmed = name.Trim();
        if (trimmed.Length > MaxNameLength)
            throw new DomainException(
                $"Player name can be at most {MaxNameLength} characters.",
                DomainErrorCode.InvalidPlayerName);
        if (trimmed.Any(char.IsControl))
            throw new DomainException("Player name contains invalid characters.", DomainErrorCode.InvalidPlayerName);

        return trimmed;
    }
}
