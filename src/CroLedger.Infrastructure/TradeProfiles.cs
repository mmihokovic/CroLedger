using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CroLedgerDb
{
    internal DbSet<TradeRevision> TradeRevisions => Set<TradeRevision>();
}

internal sealed class TradeRevision
{
    public Guid Id { get; init; }
    public int Version { get; init; }
    public required string Snapshot { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
}

public sealed record SaveTradeProfile(Guid Id, int ExpectedVersion, TradeTimeline Timeline, bool Reviewed);
public sealed record TradeHistory(int Version, TradeTimeline Timeline, string Actor, DateTimeOffset SavedAt);

public sealed partial class BusinessDirectory
{
    public async Task<IReadOnlyList<TradeHistory>> History(CancellationToken ct)
    {
        await RequireObrtProfile(ct);
        var rows = await db.TradeRevisions.AsNoTracking().OrderByDescending(r => r.Version).ToListAsync(ct);
        return rows.Select(r => new TradeHistory(r.Version, FromJson<TradeTimeline>(r.Snapshot), r.Actor, r.SavedAt)).ToList();
    }

    public async Task<int> SaveTrade(SaveTradeProfile input, string actor, BusinessClock clock, CancellationToken ct)
    {
        if (input.Id == Guid.Empty || !input.Reviewed || input.Timeline is null)
            throw new RuleViolation("tradeInvalid");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var taxpayer = await RequireObrtProfile(ct);
        input.Timeline.Validate(taxpayer.Oib);
        var json = JsonSerializer.Serialize(input.Timeline);
        var prior = await db.TradeRevisions.AsNoTracking().SingleOrDefaultAsync(r => r.Id == input.Id, ct);
        if (prior is not null)
        {
            if (prior.Version - 1 != input.ExpectedVersion || prior.Snapshot != json)
                throw new RuleViolation("tradeConflict", 409);
            return prior.Version;
        }
        var latest = await db.TradeRevisions.MaxAsync(r => (int?)r.Version, ct) ?? 0;
        if (latest != input.ExpectedVersion)
            throw new RuleViolation("tradeConflict", 409);
        foreach (var applied in await db.Conversions.AsNoTracking().ToListAsync(ct))
        {
            var current = await TradeFor(applied.Year, ct);
            if (!current.Periods.SequenceEqual(Clip(input.Timeline, applied.Year)))
                throw new RuleViolation("conversionProtected", 409);
        }
        foreach (var year in await db.YearRevisions.Select(r => r.Year).Distinct().ToListAsync(ct))
        {
            var current = await TradeFor(year, ct);
            if (!current.Periods.SequenceEqual(Clip(input.Timeline, year)) || current.DemoDefault)
                await db.RequireOpenYear(year, ct);
        }
        db.TradeRevisions.Add(new TradeRevision { Id = input.Id, Version = latest + 1, Snapshot = json,
            Actor = actor, SavedAt = clock.Now });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return latest + 1;
    }

    internal async Task<(TradeYear Year, PriorReturn? Prior)> TradePlan(int year, CancellationToken ct)
    {
        await RequireObrt(ct);
        var row = await db.TradeRevisions.AsNoTracking().OrderByDescending(r => r.Version).FirstOrDefaultAsync(ct);
        var timeline = row is null ? null : FromJson<TradeTimeline>(row.Snapshot);
        return (new(year, row?.Version ?? 0, mode.IsDemo && row is null, Clip(timeline, year)), timeline?.Prior2026);
    }

    private static TradePeriod[] Clip(TradeTimeline? timeline, int year)
    {
        var start = new DateOnly(year, 1, 1);
        var end = new DateOnly(year, 12, 31);
        return timeline?.Periods.Where(p => p.Intersects(start, end))
            .Select(p => p with { From = p.From < start ? start : p.From, To = p.To > end ? end : p.To }).ToArray() ?? [];
    }

    internal async Task<TradeYear> TradeFor(int year, CancellationToken ct) => (await TradePlan(year, ct)).Year;

    internal async Task<TradeYear> FlatAssessment(int year, CancellationToken ct)
    {
        var profile = await TradeFor(year, ct);
        var books = await db.Conversions.AsNoTracking().Where(c => c.Year == year)
            .Select(c => (DateOnly?)c.BooksFrom).SingleOrDefaultAsync(ct);
        return books.HasValue ? TradeConversion.Assessment(profile, books.Value) : profile;
    }

    private async Task<VatStatus> EffectiveVat(TradePeriod period, DateOnly on, CancellationToken ct) =>
        await db.Conversions.AsNoTracking().AnyAsync(c => c.Year == on.Year && c.VatFrom <= on && on < c.BooksFrom, ct)
            ? VatStatus.Registered : period.VatStatus;

    internal async Task RequireQuarter(int year, int quarter, CancellationToken ct)
    {
        if (!(await TradeFor(year, ct)).AllowsQuarter(quarter))
            throw new RuleViolation("tradeUnavailable", 409);
    }

    internal async Task<TaxpayerDetails> FiscalProfile(DateOnly? on, CancellationToken ct)
    {
        var profile = await GetTaxpayer(ct) ?? throw new RuleViolation("profileRequired", 409);
        if (profile.Form != TaxpayerForm.Obrt) return profile;
        if (on is { } date)
        {
            if (date.Year is < 2026 or > 2027) throw new RuleViolation("electronicInvoiceFields");
            var year = await TradeFor(date.Year, ct);
            if (!year.DemoDefault)
            {
                var period = year.Periods.SingleOrDefault(p => p.Intersects(date, date));
                if (period is not { Active: true, Regime: TradeRegime.FlatRate or TradeRegime.Income })
                    throw new RuleViolation("tradeUnavailable", 409);
                profile = profile with { VatStatus = await EffectiveVat(period, date, ct), VatIdentifier = period.VatIdentifier };
            }
        }
        // The ordinary demo's zero OIB fails UBL checksum validation. Use the existing synthetic fiscal identity.
        if (mode.IsDemo && profile.Oib == "00000000000")
            profile = profile with { Oib = DemoCompanyOib, VatIdentifier = "HR" + DemoCompanyOib,
                Iban = "HR1210010051863000160" };
        return profile;
    }

    internal async Task<TaxpayerDetails?> InvoiceSupplier(DateOnly on, CancellationToken ct)
    {
        var details = await GetTaxpayer(ct);
        if (details?.Form != TaxpayerForm.Obrt) return details;
        var year = await TradeFor(on.Year, ct);
        if (year.Version == 0) return details;
        var period = year.Periods.SingleOrDefault(p => p.Intersects(on, on));
        if (period is not { Active: true }) throw new RuleViolation("tradeUnavailable", 409);
        return details with { VatIdentifier = period.VatIdentifier, VatStatus = await EffectiveVat(period, on, ct) };
    }
}
