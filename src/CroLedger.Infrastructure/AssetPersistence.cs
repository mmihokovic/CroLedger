using CroLedger.Application;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<AssetRecord> Assets => Set<AssetRecord>();
    internal DbSet<DepreciationRecord> Depreciation => Set<DepreciationRecord>();
    internal DbSet<StockItemRecord> StockItems => Set<StockItemRecord>();
    internal DbSet<StockMovementRecord> StockMovements => Set<StockMovementRecord>();

    private static void ConfigureAssets(ModelBuilder builder)
    {
        builder.Entity<AssetRecord>(entity =>
        {
            entity.ToTable("company_assets");
            entity.HasIndex(row => row.Code).IsUnique();
            entity.Property(row => row.Snapshot).HasColumnType("jsonb");
            entity.HasOne<JournalEntry>().WithMany().HasForeignKey(row => row.AcquisitionEntryId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<JournalEntry>().WithMany().HasForeignKey(row => row.DisposalEntryId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DepreciationRecord>(entity =>
        {
            entity.ToTable("company_depreciation");
            entity.HasIndex(row => new { row.AssetId, row.Month }).IsUnique();
            entity.HasOne<AssetRecord>().WithMany().HasForeignKey(row => row.AssetId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<JournalEntry>().WithMany().HasForeignKey(row => row.JournalId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<StockItemRecord>(entity =>
        {
            entity.ToTable("company_stock_items");
            entity.HasIndex(row => row.Code).IsUnique();
            entity.Property(row => row.Quantity).HasPrecision(20, 4);
            entity.Property(row => row.Snapshot).HasColumnType("jsonb");
        });
        builder.Entity<StockMovementRecord>(entity =>
        {
            entity.ToTable("company_stock_movements");
            entity.HasIndex(row => new { row.ItemId, row.Date });
            entity.Property(row => row.Quantity).HasPrecision(20, 4);
            entity.Property(row => row.QuantityChange).HasPrecision(20, 4);
            entity.HasOne<StockItemRecord>().WithMany().HasForeignKey(row => row.ItemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<JournalEntry>().WithMany().HasForeignKey(row => row.JournalId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class AssetRecord
{
    public Guid Id { get; init; }
    public required string Code { get; init; }
    public required string Snapshot { get; init; }
    public Guid AcquisitionEntryId { get; init; }
    public required string AssetAccount { get; init; }
    public decimal Cost { get; init; }
    public decimal Accumulated { get; set; }
    public DateOnly? DepreciatedThrough { get; set; }
    public DateOnly? DisposedOn { get; set; }
    public Guid? DisposalEntryId { get; set; }
    public required string RecordedBy { get; init; }
}

internal sealed class DepreciationRecord
{
    public Guid Id { get; init; }
    public Guid AssetId { get; init; }
    public required string AssetCode { get; init; }
    public DateOnly Month { get; init; }
    public decimal Amount { get; init; }
    public Guid JournalId { get; init; }
}

internal sealed class StockItemRecord
{
    public Guid Id { get; init; }
    public required string Code { get; init; }
    public required string Snapshot { get; init; }
    public decimal Quantity { get; set; }
    public decimal Value { get; set; }
    public DateOnly? UpdatedOn { get; set; }
}

internal sealed class StockMovementRecord
{
    public Guid Id { get; init; }
    public Guid ItemId { get; init; }
    public StockAction Action { get; init; }
    public DateOnly Date { get; init; }
    public decimal Quantity { get; init; }
    public decimal QuantityChange { get; init; }
    public decimal ValueChange { get; init; }
    public required string Evidence { get; init; }
    public required string Signature { get; init; }
    public Guid? JournalId { get; init; }
    public required string RecordedBy { get; init; }
}
