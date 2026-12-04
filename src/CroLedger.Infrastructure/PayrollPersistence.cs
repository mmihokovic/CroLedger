using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<PayrollPersonRecord> PayrollPeople => Set<PayrollPersonRecord>();
    internal DbSet<PayrollRunRecord> PayrollRuns => Set<PayrollRunRecord>();

    private static void ConfigurePayroll(ModelBuilder builder)
    {
        builder.Entity<PayrollPersonRecord>(entity =>
        {
            entity.ToTable("company_payroll_people");
            entity.HasIndex(row => row.Oib).IsUnique();
            entity.Property(row => row.Profile).HasColumnType("jsonb");
        });
        builder.Entity<PayrollRunRecord>(entity =>
        {
            entity.ToTable("company_payroll_runs");
            entity.HasIndex(row => new { row.Year, row.Month }).IsUnique().HasFilter("\"ReversalId\" IS NULL");
            entity.Property(row => row.Document).HasColumnType("jsonb");
            entity.HasOne<JournalEntry>().WithMany().HasForeignKey(row => row.JournalId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<JournalEntry>().WithMany().HasForeignKey(row => row.ReversalId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class PayrollPersonRecord
{
    public Guid Id { get; init; }
    public required string Oib { get; init; }
    public required string Profile { get; set; }
    public required string UpdatedBy { get; set; }
}

internal sealed class PayrollRunRecord
{
    public Guid Id { get; init; }
    public int Year { get; init; }
    public int Month { get; init; }
    public Guid JournalId { get; init; }
    public Guid? ReversalId { get; set; }
    public required string Document { get; init; }
    public required string InputDigest { get; init; }
    public required string PostedBy { get; init; }
    public DateOnly? FiledOn { get; set; }
    public string? FilingReference { get; set; }
}
