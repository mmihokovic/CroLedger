using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

internal sealed class TransitionEvent
{
    public Guid Id { get; init; }
    public required string Oib { get; init; }
    public int Year { get; init; }
    public int Version { get; init; }
    public required string Request { get; init; }
    public required string Snapshot { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
}

public sealed partial class CroLedgerDb
{
    internal DbSet<TransitionEvent> TransitionEvents => Set<TransitionEvent>();
    private static void ConfigureTransitionEvents(ModelBuilder builder)
    {
        builder.Entity<TransitionEvent>(entity =>
        {
            entity.ToTable("trade_transition_events");
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.HasIndex(e => new { e.Oib, e.Year, e.Version }).IsUnique();
        });
    }
}
