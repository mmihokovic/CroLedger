using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<FlatRateReportRecord> FlatRateReports => Set<FlatRateReportRecord>();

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
