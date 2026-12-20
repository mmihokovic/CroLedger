using CroLedger.Application;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<AdvanceAssessmentRecord> AdvanceAssessments => Set<AdvanceAssessmentRecord>();
    internal DbSet<FlatRateTaxPaymentRecord> TaxPayments => Set<FlatRateTaxPaymentRecord>();
    internal DbSet<PosdCreditConfirmationRecord> PosdCreditConfirmations => Set<PosdCreditConfirmationRecord>();

    private static void ConfigureFlatRateAdvances(ModelBuilder builder)
    {
        builder.Entity<AdvanceAssessmentRecord>(entity =>
        {
            entity.ToTable("flat_rate_advance_assessments");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasIndex(row => new { row.Year, row.Quarter, row.Version }).IsUnique();
        });
        builder.Entity<FlatRateTaxPaymentRecord>(entity =>
        {
            entity.ToTable("flat_rate_advance_payments", table =>
            {
                table.HasCheckConstraint("CK_flat_rate_tax_payment_allocation",
                    """
                    ("Quarter" IS NOT NULL AND "Quarter" BETWEEN 1 AND 4 AND "PosdReportId" IS NULL)
                    OR ("Quarter" IS NULL AND "PosdReportId" IS NOT NULL)
                    """);
                table.HasCheckConstraint("CK_flat_rate_tax_credit_movement",
                    """
                    ("CreditMovementKind" IS NULL AND "Destination" IS NULL)
                    OR ("CreditMovementKind" IS NOT NULL AND "PosdReportId" IS NOT NULL AND (
                        ("CreditMovementKind" = 1 AND "Destination" IS NULL)
                        OR ("CreditMovementKind" = 2 AND "Destination" IS NOT NULL AND "BankReference" IS NULL)
                    ))
                    """);
            });
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.CorrectionJson).HasColumnType("jsonb");
            entity.HasIndex(row => new { row.Year, row.Quarter });
            entity.HasIndex(row => row.PkkReferenceKey).IsUnique().HasFilter("\"CorrectionJson\" IS NULL");
            entity.HasOne<FlatRateReportRecord>().WithMany().HasForeignKey(row => row.PosdReportId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<PosdCreditConfirmationRecord>(entity =>
        {
            entity.ToTable("posd_credit_confirmations");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasIndex(row => new { row.PosdReportId, row.Version }).IsUnique();
            entity.HasOne<FlatRateReportRecord>().WithMany().HasForeignKey(row => row.PosdReportId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class AdvanceAssessmentRecord
{
    public Guid Id { get; set; }
    public int Year { get; init; }
    public int Quarter { get; init; }
    public int Version { get; init; }
    public DateOnly DueOn { get; init; }
    public decimal AmountEur { get; init; }
    public required string Evidence { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public required string RecordedBy { get; init; }
}

internal sealed class FlatRateTaxPaymentRecord
{
    public Guid Id { get; set; }
    public int Year { get; init; }
    public int? Quarter { get; init; }
    public Guid? PosdReportId { get; init; }
    public PosdCreditMovementKind? CreditMovementKind { get; init; }
    public DateOnly PaidOn { get; init; }
    public decimal AmountEur { get; init; }
    public required string PkkReference { get; init; }
    public required string PkkReferenceKey { get; init; }
    public string? BankReference { get; init; }
    public string? Destination { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public required string RecordedBy { get; init; }
    public string? CorrectionJson { get; set; }
}

internal sealed class PosdCreditConfirmationRecord
{
    public Guid Id { get; init; }
    public Guid PosdReportId { get; init; }
    public int Year { get; init; }
    public int Version { get; init; }
    public DateOnly AsOf { get; init; }
    public decimal AmountEur { get; init; }
    public required string Evidence { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public required string RecordedBy { get; init; }
}
