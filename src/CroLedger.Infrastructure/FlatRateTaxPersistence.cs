using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<FlatRateReportRecord> FlatRateReports => Set<FlatRateReportRecord>();
    internal DbSet<PosdFilingReviewRecord> PosdFilingReviews => Set<PosdFilingReviewRecord>();

    private static void ConfigureFlatRateTax(ModelBuilder builder)
    {
        builder.Entity<FlatRateReportRecord>(entity =>
        {
            entity.ToTable("flat_rate_reports");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasIndex(row => new { row.Year, row.SavedAt });
            entity.Property(row => row.SnapshotJson).HasColumnType("jsonb");
            entity.Property(row => row.FilingJson).HasColumnType("jsonb");
        });
        builder.Entity<PosdFilingReviewRecord>(entity =>
        {
            entity.ToTable("posd_filing_reviews");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasIndex(row => new { row.Year, row.Version }).IsUnique();
            entity.HasOne<FlatRateReportRecord>().WithMany().HasForeignKey(row => row.ReportId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class FlatRateReportRecord
{
    public Guid Id { get; set; }
    public int Year { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public required string SavedBy { get; set; }
    public required string SnapshotJson { get; set; }
    public required byte[] Xml { get; set; }
    public string? FilingJson { get; set; }
    public byte[]? FilingBytes { get; set; }
    public DateTimeOffset? FilingRecordedAt { get; set; }
    public string? FilingRecordedBy { get; set; }
}

internal sealed class PosdFilingReviewRecord
{
    public Guid Id { get; init; }
    public int Year { get; init; }
    public int Version { get; init; }
    public Guid ReportId { get; init; }
    public required Guid[] ReviewedReportIds { get; init; }
    public DateOnly ConfirmedOn { get; init; }
    public required string Evidence { get; init; }
    public DateOnly? DueOn { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public required string RecordedBy { get; init; }
}
