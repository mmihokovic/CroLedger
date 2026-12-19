using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<StandaloneReceipt> StandaloneReceipts => Set<StandaloneReceipt>();
    internal DbSet<ReceiptReversalRecord> ReceiptReversals => Set<ReceiptReversalRecord>();

    private static void ConfigureKpr(ModelBuilder builder)
    {
        builder.Entity<ReceiptReversalRecord>(entity =>
        {
            entity.ToTable("receipt_reversals");
            entity.Property(row => row.Id).ValueGeneratedNever();
        });
        builder.Entity<StandaloneReceipt>(entity =>
        {
            entity.ToTable("standalone_receipts");
            entity.HasOne<HistoricalInvoice>().WithMany().HasForeignKey(r => r.HistoricalInvoiceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<RevolutTransaction>().WithMany().HasForeignKey(r => r.RevolutTransactionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(r => r.RevolutTransactionId).IsUnique().HasFilter("\"ReversalId\" IS NULL");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.EuroPerUnit).HasPrecision(12, 8);
            entity.HasIndex(row => row.ReceivedOn);
            entity.HasIndex(row => new { row.Channel, row.Reference }).IsUnique().HasFilter("\"ReversalId\" IS NULL");
            entity.HasOne(row => row.Reversal).WithOne().HasForeignKey<StandaloneReceipt>(row => row.ReversalId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class StandaloneReceipt
{
    public Guid? HistoricalInvoiceId { get; init; }
    public Guid? RevolutTransactionId { get; init; }
    public Guid Id { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public ReceiptChannel Channel { get; set; }
    public required string Currency { get; set; }
    public decimal Amount { get; set; }
    public decimal EuroPerUnit { get; set; }
    public decimal EuroAmount { get; set; }
    public DateOnly? RateDate { get; set; }
    public string? RateEvidence { get; set; }
    public required string DocumentNumber { get; set; }
    public required string Description { get; set; }
    public required string Reference { get; set; }
    public ReceiptTreatment Treatment { get; set; }
    public string? ExclusionReason { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public required string RecordedBy { get; set; }
    public Guid? ReversalId { get; set; }
    public ReceiptReversalRecord? Reversal { get; set; }
}

internal sealed class ReceiptReversalRecord
{
    public Guid Id { get; set; }
    public required string Reference { get; set; }
    public required string Reason { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public required string RecordedBy { get; set; }
}
