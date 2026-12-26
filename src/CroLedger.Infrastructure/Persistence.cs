using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb(DbContextOptions<CroLedgerDb> options) : DbContext(options)
{
    internal DbSet<Installation> Installations => Set<Installation>();
    internal DbSet<TaxpayerRecord> Taxpayers => Set<TaxpayerRecord>();
    internal DbSet<CustomerRecord> Customers => Set<CustomerRecord>();
    internal DbSet<InvoiceRecord> Invoices => Set<InvoiceRecord>();
    internal DbSet<InvoiceSequence> InvoiceSequences => Set<InvoiceSequence>();
    internal DbSet<IssuedDocument> Documents => Set<IssuedDocument>();
    internal DbSet<PaymentRecord> Payments => Set<PaymentRecord>();
    internal DbSet<AnnualThreshold> Thresholds => Set<AnnualThreshold>();
    internal DbSet<InvoiceEvent> InvoiceEvents => Set<InvoiceEvent>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(20, 2);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Installation>(entity =>
        {
            entity.ToTable("installations", table => table.HasCheckConstraint("installation_singleton", "\"Id\" = 1"));
            entity.Property(row => row.Id).ValueGeneratedNever();
        });
        builder.Entity<TaxpayerRecord>(entity =>
        {
            entity.ToTable("taxpayers", table => table.HasCheckConstraint("taxpayer_singleton", "\"Id\" = 1"));
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.DetailsJson).HasColumnType("jsonb");
        });
        builder.Entity<CustomerRecord>(entity =>
        {
            entity.ToTable("customers");
            entity.Property(row => row.DetailsJson).HasColumnType("jsonb");
        });
        builder.Entity<InvoiceRecord>(entity =>
        {
            entity.ToTable("invoices");
            entity.HasIndex(row => row.Number).IsUnique();
            entity.HasIndex(row => row.CreatedAt);
            entity.HasIndex(row => row.OriginalInvoiceId).IsUnique();
            entity.HasOne<CustomerRecord>().WithMany().HasForeignKey(row => row.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<InvoiceRecord>().WithMany().HasForeignKey(row => row.OriginalInvoiceId).OnDelete(DeleteBehavior.Restrict);
            entity.Property(row => row.DraftJson).HasColumnType("jsonb");
        });
        builder.Entity<InvoiceSequence>(entity =>
        {
            entity.ToTable("invoice_sequences");
            entity.HasKey(row => new { row.Year, row.Series });
        });
        builder.Entity<IssuedDocument>(entity =>
        {
            entity.ToTable("issued_documents");
            entity.HasKey(row => row.InvoiceId);
            entity.HasOne<InvoiceRecord>().WithOne().HasForeignKey<IssuedDocument>(row => row.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(row => row.SnapshotJson).HasColumnType("jsonb");
        });
        builder.Entity<PaymentRecord>(entity =>
        {
            entity.ToTable("payments");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasOne<InvoiceRecord>().WithMany().HasForeignKey(row => row.InvoiceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(row => new { row.InvoiceId, row.BankReference }).IsUnique().HasFilter("\"ReversalId\" IS NULL");
            entity.HasIndex(row => row.ReceivedOn);
            entity.HasOne(row => row.Reversal).WithOne().HasForeignKey<PaymentRecord>(row => row.ReversalId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<RevolutTransaction>().WithMany().HasForeignKey(row => row.RevolutTransactionId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(row => row.RevolutTransactionId)
                .HasFilter("\"RevolutTransactionId\" IS NOT NULL AND \"ReversalId\" IS NULL");
            entity.Property(row => row.EuroPerUnit).HasPrecision(12, 8);
        });
        builder.Entity<AnnualThreshold>(entity =>
        {
            entity.ToTable("annual_thresholds");
            entity.HasKey(row => row.Year);
            entity.Property(row => row.Year).ValueGeneratedNever();
        });
        builder.Entity<InvoiceEvent>(entity =>
        {
            entity.ToTable("invoice_events");
            entity.HasOne<InvoiceRecord>().WithMany().HasForeignKey(row => row.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        });
        ConfigureSupplyReviews(builder);
        ConfigureTransitionEvents(builder);
        ConfigureHandovers(builder);
        ConfigureConversions(builder);
        ConfigureImports(builder);
        ConfigureHistory(builder);
        ConfigureCompany(builder);
        ConfigureFiscalisation(builder);
        ConfigurePayroll(builder);
        ConfigureAssets(builder);
        ConfigureClosing(builder);
        builder.Entity<YearRevision>(entity =>
        {
            entity.ToTable("trade_year_revisions");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasIndex(row => new { row.Year, row.Version }).IsUnique();
        });
        builder.Entity<TradeRevision>(entity =>
        {
            entity.ToTable("trade_profile_revisions");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasIndex(row => row.Version).IsUnique();
        });
        ConfigureFlatRateTax(builder);
        ConfigureFlatRateAdvances(builder);
        ConfigureContributions(builder);
        ConfigureTaxCalendar(builder);
        ConfigureKpr(builder);
        ConfigureRevolut(builder);
        ConfigureStatements(builder);
        ConfigureAdjustments(builder);
    }

    internal Task<Installation> LockInstallation(CancellationToken ct) =>
        Installations.FromSql($"""SELECT * FROM installations WHERE "Id" = {1} FOR UPDATE""").SingleAsync(ct);

    internal Task<InvoiceRecord?> LockInvoice(Guid id, CancellationToken ct) =>
        Invoices.FromSql($"""SELECT * FROM invoices WHERE "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(ct);
}

internal sealed class Installation
{
    public int Id { get; set; }
    public bool IsDemo { get; init; }
    public string? AdminHash { get; set; }
}

internal sealed class TaxpayerRecord
{
    public int Id { get; set; }
    public required string DetailsJson { get; set; }
}

internal sealed class CustomerRecord
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string SearchText { get; set; }
    public required string DetailsJson { get; set; }
}

internal sealed class InvoiceRecord
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public required string CustomerName { get; set; }
    public required string DraftJson { get; set; }
    public required string Currency { get; set; }
    public int Version { get; set; }
    public Domain.InvoiceStatus Status { get; set; }
    public string? Number { get; set; }
    public Guid? OriginalInvoiceId { get; set; }
    public decimal Total { get; set; }
    public decimal Paid { get; set; }
    public decimal Adjusted { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? IssuedAt { get; set; }
    public DateOnly? IssueDate { get; set; }
    public DateOnly? DueDate { get; set; }
}

internal sealed class InvoiceSequence
{
    public int Year { get; set; }
    public required string Series { get; set; }
    public int LastNumber { get; set; }
    public string? ManualSuffix { get; set; }
    public string? ManualPrevious { get; set; }
    public DateTimeOffset? ManualConfirmedAt { get; set; }
}

internal sealed class IssuedDocument
{
    public Guid InvoiceId { get; set; }
    public required string SnapshotJson { get; set; }
    public required string Sha256 { get; set; }
    public required byte[] Pdf { get; set; }
}

internal sealed class PaymentRecord
{
    public Guid Id { get; set; }
    public Guid InvoiceId { get; set; }
    public required string BankReference { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public decimal Amount { get; set; }
    public decimal EuroPerUnit { get; set; }
    public decimal EuroAmount { get; set; }
    public DateOnly? RateDate { get; set; }
    public string? RateEvidence { get; set; }
    public Domain.ReceiptTreatment Treatment { get; set; }
    public string? ExclusionReason { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public Guid? ReversalId { get; set; }
    public ReceiptReversalRecord? Reversal { get; set; }
    public Guid? RevolutTransactionId { get; set; }
}

internal sealed class AnnualThreshold
{
    public int Year { get; set; }
    public decimal ThresholdEur { get; set; }
}

internal sealed class InvoiceEvent
{
    public long Id { get; set; }
    public Guid InvoiceId { get; set; }
    public int Version { get; set; }
    public required string Action { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public Guid? RelatedId { get; set; }
}
