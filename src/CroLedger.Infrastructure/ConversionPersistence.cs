using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

internal sealed class ConversionRecord
{
    public Guid Id { get; init; }
    public required string Oib { get; init; }
    public int Year { get; init; }
    public DateOnly BooksFrom { get; init; }
    public DateOnly? VatFrom { get; init; }
    public int ProfileVersion { get; init; }
    public int PackageVersion { get; init; }
    public required string Request { get; init; }
    public required string Snapshot { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
}

internal sealed class TransferMovement
{
    public Guid Id { get; init; }
    public required string Oib { get; init; }
    public int Year { get; init; }
    public DateOnly On { get; init; }
    public required string Reference { get; init; }
    public Guid? ReceiptId { get; init; }
    public required string Request { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
}

public sealed partial class CroLedgerDb
{
    internal DbSet<ConversionRecord> Conversions => Set<ConversionRecord>();
    internal DbSet<TransferMovement> TransferMovements => Set<TransferMovement>();

    private static void ConfigureConversions(ModelBuilder builder)
    {
        builder.Entity<ConversionRecord>(e =>
        {
            e.ToTable("trade_conversions");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.Oib, x.Year }).IsUnique();
        });
        builder.Entity<TransferMovement>(e =>
        {
            e.ToTable("trade_transfer_movements");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.Oib, x.Reference }).IsUnique();
            e.HasIndex(x => x.ReceiptId).IsUnique();
        });
    }
}
