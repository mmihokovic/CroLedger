using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<PosdDeadlineRecord> PosdDeadlines => Set<PosdDeadlineRecord>();

    private static void ConfigureTaxCalendar(ModelBuilder builder)
    {
        builder.Entity<PosdDeadlineRecord>(entity =>
        {
            entity.ToTable("posd_deadlines");
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.HasIndex(row => new { row.Year, row.Version }).IsUnique();
        });
    }
}

internal sealed class PosdDeadlineRecord
{
    public Guid Id { get; set; }
    public int Year { get; init; }
    public int Version { get; init; }
    public DateOnly DueOn { get; init; }
    public required string Evidence { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public required string RecordedBy { get; init; }
}
