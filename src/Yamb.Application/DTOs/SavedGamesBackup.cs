using Yamb.Domain.Snapshots;

namespace Yamb.Application.DTOs;

/// <summary>Portable JSON format for exporting and restoring saved games.</summary>
public sealed class SavedGamesBackup
{
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; set; } = CurrentFormatVersion;

    public DateTime ExportedAtUtc { get; set; } = DateTime.UtcNow;

    public List<GameSnapshot> Games { get; set; } = new();
}
