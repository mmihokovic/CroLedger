using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<TradeSaleRecord> TradeSales => Set<TradeSaleRecord>();
    internal DbSet<ElectronicInvoiceRecord> ElectronicInvoices => Set<ElectronicInvoiceRecord>();
    internal DbSet<FiscalEvidenceRecord> FiscalEvidence => Set<FiscalEvidenceRecord>();

    private static void ConfigureFiscalisation(ModelBuilder builder)
    {
        builder.Entity<TradeSaleRecord>(entity =>
        {
            entity.ToTable("trade_sales");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasIndex(row => new { row.Year, row.Number }).IsUnique();
            entity.HasIndex(row => row.Jir).IsUnique();
        });
        builder.Entity<ElectronicInvoiceRecord>(entity =>
        {
            entity.ToTable("company_electronic_invoices");
            entity.HasIndex(row => new { row.Direction, row.SupplierOib, row.IssueYear, row.Number }).IsUnique();
            entity.Property(row => row.Snapshot).HasColumnType("jsonb");
            entity.HasMany(row => row.Evidence).WithOne().HasForeignKey(row => row.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FiscalEvidenceRecord>(entity =>
        {
            entity.ToTable("company_fiscal_evidence");
            entity.HasIndex(row => new { row.InvoiceId, row.Action, row.BankLineId });
            entity.HasIndex(row => row.ReceiptId).IsUnique().HasFilter("\"Failed\" = FALSE");
            entity.HasOne<StandaloneReceipt>().WithMany().HasForeignKey(row => row.ReceiptId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CompanyBankLine>().WithMany().HasForeignKey(row => row.BankLineId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class ElectronicInvoiceRecord
{
    public Guid Id { get; init; }
    public OpenItemKind Direction { get; init; }
    public FiscalChannel Channel { get; init; }
    public FiscalRoute Route { get; init; }
    public DateOnly IssueDate { get; init; }
    public int IssueYear { get; init; }
    public required string Number { get; init; }
    public required string SupplierOib { get; init; }
    public DateOnly? ReceivedOn { get; init; }
    public required string Snapshot { get; init; }
    public required byte[] OriginalXml { get; init; }
    public required string Sha256 { get; init; }
    public required string RecordedBy { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public List<FiscalEvidenceRecord> Evidence { get; init; } = [];
}

internal sealed class FiscalEvidenceRecord
{
    public Guid Id { get; init; }
    public Guid InvoiceId { get; init; }
    public FiscalAction Action { get; init; }
    public DateOnly EventOn { get; init; }
    public DateOnly? DueOn { get; init; }
    public required string Reference { get; init; }
    public string? Reason { get; init; }
    public bool Failed { get; init; }
    public Guid? ReceiptId { get; init; }
    public Guid? BankLineId { get; init; }
    public required string RecordedBy { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}
