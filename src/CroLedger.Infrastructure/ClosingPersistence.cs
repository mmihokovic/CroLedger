using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<AnnualCloseRecord> AnnualCloses => Set<AnnualCloseRecord>();
    internal DbSet<AnnualFilingRecord> AnnualFilings => Set<AnnualFilingRecord>();

    private static void ConfigureClosing(ModelBuilder builder)
    {
        builder.Entity<AnnualCloseRecord>(entity =>
        {
            entity.ToTable("company_annual_closes");
            entity.HasKey(row => row.Year);
            entity.Property(row => row.Year).ValueGeneratedNever();
            entity.Property(row => row.Report).HasColumnType("jsonb");
            entity.Property(row => row.Decisions).HasColumnType("jsonb");
            entity.HasMany(row => row.Filings).WithOne().HasForeignKey(row => row.Year).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<AnnualFilingRecord>(entity =>
        {
            entity.ToTable("company_annual_filings");
            entity.HasKey(row => new { row.Year, row.Purpose });
        });
    }
}

internal sealed class AnnualCloseRecord
{
    public int Year { get; init; }
    public required string Report { get; init; }
    public required string Decisions { get; init; }
    public Guid? TaxJournalId { get; init; }
    public Guid? ClosingJournalId { get; init; }
    public Guid? ReserveJournalId { get; set; }
    public required string ClosedBy { get; init; }
    public DateTimeOffset ClosedAt { get; init; }
    public List<AnnualFilingRecord> Filings { get; init; } = [];
}

internal sealed class AnnualFilingRecord
{
    public int Year { get; init; }
    public AnnualFilingPurpose Purpose { get; init; }
    public DateOnly AcceptedOn { get; init; }
    public required string Reference { get; init; }
    public required string FileName { get; init; }
    public required byte[] Original { get; init; }
    public required string RecordedBy { get; init; }
}
