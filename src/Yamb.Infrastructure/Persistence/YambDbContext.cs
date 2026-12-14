using Microsoft.EntityFrameworkCore;
using Yamb.Domain.Enums;

namespace Yamb.Infrastructure.Persistence;

public class LeaderboardEntryEntity
{
    public Guid Id { get; set; }
    public Guid? GameId { get; set; }
    public int ColumnCount { get; set; } = 7;
    public string Participants { get; set; } = string.Empty;
    public int Score { get; set; }
    public DateTime AchievedAt { get; set; }
}

public class SchemaMetadataEntity
{
    public int Id { get; set; }
    public int Version { get; set; }
}

public class SavedGameEntity
{
    public Guid Id { get; set; }
    public GameMode Mode { get; set; }
    public string SnapshotJson { get; set; } = string.Empty;
    public string PlayerNames { get; set; } = string.Empty;
    public DateTime SavedAt { get; set; }
}

public class YambDbContext : DbContext
{
    public DbSet<LeaderboardEntryEntity> LeaderboardEntries => Set<LeaderboardEntryEntity>();

    public DbSet<SavedGameEntity> SavedGames => Set<SavedGameEntity>();

    public DbSet<SchemaMetadataEntity> SchemaMetadata => Set<SchemaMetadataEntity>();

    public YambDbContext(DbContextOptions<YambDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LeaderboardEntryEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.GameId);
            entity.Property(e => e.ColumnCount).IsRequired();
            entity.Property(e => e.Participants).HasColumnName("PlayerName").HasMaxLength(50).IsRequired();
            entity.Property(e => e.Score).IsRequired();
            entity.Property(e => e.AchievedAt).IsRequired();
            entity.HasIndex(e => e.Score).IsDescending();
            entity.HasIndex(e => new { e.GameId, e.Participants });
            entity.HasIndex(e => new { e.ColumnCount, e.Score }).IsDescending(false, true);
        });

        modelBuilder.Entity<SavedGameEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Mode).IsRequired();
            entity.Property(e => e.SnapshotJson).IsRequired();
            entity.Property(e => e.PlayerNames).HasMaxLength(200).IsRequired();
            entity.Property(e => e.SavedAt).IsRequired();
        });

        modelBuilder.Entity<SchemaMetadataEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Version).IsRequired();
            entity.ToTable("SchemaMetadata");
        });
    }
}
