using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<ContributionPeriodRecord> ContributionPeriods => Set<ContributionPeriodRecord>();

    private static void ConfigureContributions(ModelBuilder builder)
    {
        builder.Entity<ContributionPeriodRecord>(entity =>
        {
            entity.ToTable("flat_rate_contribution_periods");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.SnapshotJson).HasColumnType("jsonb");
            entity.HasIndex(row => new { row.Year, row.Month, row.Version }).IsUnique();
        });
    }
}

internal sealed class ContributionPeriodRecord
{
    public Guid Id { get; set; }
    public int Year { get; init; }
    public int Month { get; init; }
    public int Version { get; init; }
    public required string SnapshotJson { get; init; }
}
