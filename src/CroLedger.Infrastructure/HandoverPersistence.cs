using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

internal sealed class HandoverRecord
{
    public Guid Id { get; init; }
    public required string Oib { get; init; }
    public int Year { get; init; }
    public int Version { get; init; }
    public required string Request { get; init; }
    public required string Source { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
    public bool Reviewed { get; init; }
    public required string Digest { get; init; }
    public required byte[] Archive { get; init; }
}

public sealed partial class CroLedgerDb
{
    internal DbSet<HandoverRecord> Handovers => Set<HandoverRecord>();
    private static void ConfigureHandovers(ModelBuilder builder)
    {
        builder.Entity<HandoverRecord>(e =>
        {
            e.ToTable("trade_handovers");
            e.Property(r => r.Id).ValueGeneratedNever();
            e.HasIndex(r => new { r.Oib, r.Year, r.Version }).IsUnique();
        });
    }
}
