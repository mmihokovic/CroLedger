using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<RevolutTransaction> RevolutTransactions => Set<RevolutTransaction>();

    private static void ConfigureRevolut(ModelBuilder builder)
    {
        builder.Entity<RevolutTransaction>(entity =>
        {
            entity.ToTable("revolut_gbp_transactions");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasIndex(row => row.TransactionId).IsUnique();
            entity.HasIndex(row => row.ReceivedOn);
            entity.HasOne<StatementEntry>().WithMany().HasForeignKey(r => r.PdfIdentity).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(r => r.PdfIdentity).IsUnique();
        });
    }
}

internal sealed class RevolutTransaction
{
    public string? PdfIdentity { get; init; }
    public Guid Id { get; set; }
    public required string TransactionId { get; init; }
    public DateTimeOffset CompletedAt { get; init; }
    public DateOnly ReceivedOn { get; init; }
    public required string Type { get; init; }
    public string? Description { get; init; }
    public string? Reference { get; init; }
    public string? OriginalCurrency { get; init; }
    public decimal AmountGbp { get; init; }
    public decimal FeeGbp { get; init; }
    public decimal? TotalGbp { get; init; }
    public required string StatementSha256 { get; init; }
    public required string ImportedBy { get; init; }
    public DateTimeOffset ImportedAt { get; init; }
}
