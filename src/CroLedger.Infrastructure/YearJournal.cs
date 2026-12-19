using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

internal sealed class YearRevision
{
    public Guid Id { get; init; }
    public int Year { get; init; }
    public int Version { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
    public required string Request { get; init; }
    public required string Review { get; init; }
    public required string Action { get; init; }
    public string? Reason { get; init; }
    public byte[]? Archive { get; init; }
    public string? Sha256 { get; init; }
}

public sealed partial class CroLedgerDb
{
    internal DbSet<YearRevision> YearRevisions => Set<YearRevision>();

    // Writers already hold the installation lock. Use the source date, including for reversals.
    internal async Task RequireOpenYear(int year, CancellationToken ct)
    {
        if (await YearRevisions.Where(r => r.Year == year).OrderByDescending(r => r.Version)
            .Select(r => r.Action).FirstOrDefaultAsync(ct) == "close")
            throw new RuleViolation("yearLocked", 409);
    }
}
