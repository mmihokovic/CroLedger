using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

internal sealed class StatementArchive
{
    public Guid Id { get; init; }
    public required string Oib { get; init; }
    public required string Digest { get; init; }
    public required string Account { get; init; }
    public required string Name { get; init; }
    public required byte[] Original { get; init; }
    public required string Snapshot { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
}

internal sealed class StatementEntry
{
    public required string Identity { get; init; }
    public required string Fingerprint { get; init; }
    public Guid ArchiveId { get; init; }
    public required string Account { get; init; }
    public required string Currency { get; init; }
    public required string Format { get; init; }
    public DateOnly On { get; init; }
    public decimal Net { get; init; }
    public decimal? Balance { get; init; }
    public required string Data { get; init; }
}

public sealed partial class CroLedgerDb
{
    internal DbSet<StatementArchive> Statements => Set<StatementArchive>();
    internal DbSet<StatementEntry> StatementEntries => Set<StatementEntry>();

    private static void ConfigureStatements(ModelBuilder builder)
    {
        var archive = builder.Entity<StatementArchive>();
        archive.ToTable("statement_archives").HasKey(a => a.Id);
        archive.HasIndex(a => new { a.Oib, a.Digest }).IsUnique();
        archive.Property(a => a.Id).ValueGeneratedNever();
        var entry = builder.Entity<StatementEntry>();
        entry.ToTable("statement_entries").HasKey(e => e.Identity);
        entry.HasIndex(e => new { e.Account, e.Currency, e.On });
        entry.HasOne<StatementArchive>().WithMany().HasForeignKey(e => e.ArchiveId).OnDelete(DeleteBehavior.Restrict);
    }
}
