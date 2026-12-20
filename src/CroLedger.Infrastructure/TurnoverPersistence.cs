using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

internal sealed class SupplyReviewRecord
{
    public Guid Id { get; init; }
    public int Year { get; init; }
    public int Version { get; init; }
    public required string Snapshot { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
}

public sealed partial class CroLedgerDb
{
    internal DbSet<SupplyReviewRecord> SupplyReviews => Set<SupplyReviewRecord>();

    private static void ConfigureSupplyReviews(ModelBuilder builder)
    {
        builder.Entity<SupplyReviewRecord>(entity =>
        {
            entity.ToTable("trade_supply_reviews");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasIndex(row => new { row.Year, row.Version }).IsUnique();
        });
    }
}
