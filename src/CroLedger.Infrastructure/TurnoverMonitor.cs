using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record SupplyLine(string Source, string Number, DateOnly Date, decimal AmountEur, string Treatment, string Note);
public sealed record SupplyConfirmation(Guid Id, int ExpectedVersion, string Source, DateOnly Through,
    string Evidence, SupplyLine[] Lines, bool Reviewed);
public sealed record OpenCurrency(string Currency, decimal Amount, decimal? EstimateEur);
public sealed record LimitReceipt(Guid Id, Guid? InvoiceId, string Number, string Reference, DateOnly Date,
    string Currency, decimal Amount, decimal EuroAmount, decimal EuroPerUnit, DateOnly? RateDate, string? RateEvidence);
public sealed record TurnoverView(int Year, DateOnly AsOf, DateTime CheckedAt, bool Locked, string Scope,
    LimitReading Receipts, int ReceiptCount, DateOnly? LastReceipt, LimitReceipt[] CrossingDay,
    OpenCurrency[] Outstanding, decimal? ProjectedEur, LimitReading Vat, bool Complete, decimal? AnnualEstimate,
    int Version, string Source, DateOnly? Through, string? Evidence, SupplyLine[] Lines, DateTimeOffset? ReviewedAt,
    decimal ProvisionalEur, TransitionView Transition);

public sealed partial class TurnoverMonitor(CroLedgerDb db, BusinessDirectory directory, ReceiptService receipts, BusinessClock clock)
{
    internal static async Task<SupplyConfirmation?> Latest(CroLedgerDb db, int year, CancellationToken ct)
    {
        var saved = await db.SupplyReviews.Where(r => r.Year == year).OrderByDescending(r => r.Version)
            .Select(r => r.Snapshot).FirstOrDefaultAsync(ct);
        return saved == null ? null : BusinessDirectory.FromJson<SupplyConfirmation>(saved);
    }

    private static string Digest(object data) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data)));

    public async Task<TurnoverView> Read(int year, CancellationToken ct, bool includeForecast = true)
    {
        FlatRateTax.ValidateYear(year);
        await using var tx = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct) : null;
        var taxpayer = await directory.RequireObrtProfile(ct);
        var applied = await db.Conversions.AsNoTracking().SingleOrDefaultAsync(c => c.Year == year && c.Oib == taxpayer.Oib, ct);
        var original = applied == null ? null : BusinessDirectory.FromJson<ConversionSnapshot>(applied.Snapshot);
        var profile = original?.Before ?? await directory.TradeFor(year, ct);
        var today = clock.Today;
        if (year > today.Year) throw new RuleViolation("flatRateYear");
        var asOf = year < today.Year ? new DateOnly(year, 12, 31) : today;
        var book = await receipts.AllReceipts(year, ct);
        var active = book.Entries.Where(r => r.Included && r.ReceivedOn <= asOf &&
            (applied == null || r.ReceivedOn < applied.BooksFrom || r.ReceivedOn == original!.LostOn)).ToArray();
        var scope = profile.DemoDefault ? "demo" : profile.Periods.Length == 0 ? "unknown" :
            !profile.HasFlatRate ? "other" : "flat";
        if (!profile.DemoDefault && (active.Any(r => !profile.Periods.Any(p => p.Active && p.Intersects(r.ReceivedOn, r.ReceivedOn))) ||
            !profile.Periods.Any(p => p.Intersects(asOf, asOf)))) scope = "unknown";
        if (scope != "demo" && profile.Periods.Length != 0)
            active = active.Where(r => !profile.Periods.Any(p => p.Active && !p.Flat && p.Intersects(r.ReceivedOn, r.ReceivedOn))).ToArray();
        var reading = TradeLimits.Measure(TradeLimits.ReceiptLimit(year), active.Select(e => (e.ReceivedOn, e.EuroAmount)));
        var crossing = active.Where(e => e.ReceivedOn == reading.ExceededOn)
            .Select(e => new LimitReceipt(e.Id, e.InvoiceId, e.DocumentNumber, e.Reference, e.ReceivedOn, e.Currency,
                e.Amount, e.EuroAmount, e.EuroPerUnit, e.RateDate, e.RateEvidence)).ToArray();
        var showForecast = applied == null && includeForecast && year == today.Year && (profile.DemoDefault || profile.Periods.Any(p => p.Flat && p.Intersects(today, today)));
        OpenCurrency[] outstanding = showForecast ? await Forecast(ct) : [];
        decimal? projected = outstanding.Length == 0 || outstanding.Any(b => b.EstimateEur == null)
            ? null : reading.TotalEur + outstanding.Sum(b => b.EstimateEur!.Value);

        var closing = await db.YearRevisions.AsNoTracking().Where(r => r.Year == year).OrderByDescending(r => r.Version)
            .Select(r => new { r.Action, r.Review }).FirstOrDefaultAsync(ct);
        var annual = closing == null ? null : BusinessDirectory.FromJson<YearReview>(closing.Review).DomesticEur;
        var record = await db.SupplyReviews.AsNoTracking().Where(r => r.Year == year)
            .OrderByDescending(r => r.Version).FirstOrDefaultAsync(ct);
        var saved = record == null ? null : BusinessDirectory.FromJson<SupplyConfirmation>(record.Snapshot);
        var originals = await DomesticSources(year, ct);
        var source = Digest(new { taxpayer.Oib, year, originals });
        var lines = Merge(originals, saved);
        var complete = saved != null && saved.Through == asOf && saved.Source == source;
        var vat = TradeLimits.Measure(TradeLimits.VatLimit(year),
            lines.Where(l => l.Treatment is "include" or "adjustment").Select(l => (l.Date, l.AmountEur)));
        return new(year, asOf, clock.LocalNow, closing?.Action == "close", scope, reading, active.Length,
            active.Max(e => (DateOnly?)e.ReceivedOn), crossing, outstanding, projected, vat, complete, annual,
            record?.Version ?? 0, source, saved?.Through, saved?.Evidence, lines, record?.SavedAt,
            vat.TotalEur + lines.Where(l => l.Treatment == "pending" && l.AmountEur > 0).Sum(l => l.AmountEur),
            await Transition(taxpayer.Oib, profile, active, reading, crossing, vat, lines, saved, ct));
    }

    private async Task<OpenCurrency[]> Forecast(CancellationToken ct)
    {
        var open = await (from invoice in db.Invoices.AsNoTracking()
                          join doc in db.Documents on invoice.Id equals doc.InvoiceId
                          where invoice.Status == InvoiceStatus.Issued && invoice.Total > invoice.Paid + invoice.Adjusted
                          select new { invoice.Currency, Amount = invoice.Total - invoice.Paid - invoice.Adjusted, doc.SnapshotJson }).ToArrayAsync(ct);
        return open.GroupBy(r => r.Currency).OrderBy(g => g.Key).Select(group =>
        {
            decimal? estimated = 0m;
            foreach (var item in group)
            {
                var rate = group.Key == "EUR" ? 1m :
                    BusinessDirectory.FromJson<InvoiceDocument>(item.SnapshotJson).Draft.ExchangeRate?.EuroPerUnit;
                if (rate is null) { estimated = null; break; }
                estimated += Money.Round(item.Amount * rate.Value);
            }
            return new OpenCurrency(group.Key, group.Sum(i => i.Amount), estimated);
        }).ToArray();
    }

    // Domestic originals are candidates for classification. The ordinary foreign B2B route is separate.
    private async Task<SupplyLine[]> DomesticSources(int year, CancellationToken ct)
    {
        var issued = await db.ElectronicInvoices.AsNoTracking().Where(r => r.Direction == OpenItemKind.Receivable &&
            r.IssueYear >= year).Select(r => new { r.Id, r.Snapshot }).ToListAsync(ct);
        List<SupplyLine> rows = [];
        foreach (var item in issued)
        {
            var doc = BusinessDirectory.FromJson<ElectronicDocument>(item.Snapshot);
            var date = doc.Kind == ElectronicKind.Credit ? doc.IssueDate : doc.SupplyDate;
            if (date.Year != year) continue;
            rows.Add(new("ubl-" + item.Id, doc.Number, date, doc.Kind == ElectronicKind.Credit ? -doc.Net : doc.Net, "pending", ""));
        }
        var sales = await db.TradeSales.AsNoTracking().Where(r => r.Year == year).Select(r => r.Snapshot).ToArrayAsync(ct);
        foreach (var json in sales)
        {
            var sale = BusinessDirectory.FromJson<TradeSaleView>(json);
            rows.Add(new("sale-" + sale.Sale.Id, sale.Number, sale.Sale.IssuedOn, sale.Sale.Amount, "pending", ""));
        }
        return rows.OrderBy(r => r.Date).ThenBy(r => r.Source, StringComparer.Ordinal).ToArray();
    }

    private static SupplyLine[] Merge(SupplyLine[] originals, SupplyConfirmation? saved)
    {
        var rows = saved?.Lines.ToDictionary(x => x.Source) ?? [];
        // If a manual item is subsequently archived, ask for a fresh classification, never count both.
        var numbers = originals.Select(r => r.Number).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return originals.Select(o => rows.GetValueOrDefault(o.Source) ?? o)
            .Concat(rows.Values.Where(r => r.Source == "manual-" + r.Number && !numbers.Contains(r.Number)))
            .OrderBy(r => r.Date).ThenBy(r => r.Number, StringComparer.Ordinal).ToArray();
    }

    public async Task<int> Save(int year, SupplyConfirmation input, string actor, CancellationToken ct)
    {
        FlatRateTax.ValidateYear(year);
        if (!input.Reviewed || input.Id == Guid.Empty || input.Lines is null || input.Lines.Length > 10_000 ||
            input.Through.Year != year || input.Through > clock.Today)
            throw new RuleViolation("monitorInvalid");
        Validation.Require(input.Evidence, 500, "monitorInvalid");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        var snapshot = JsonSerializer.Serialize(input);
        var prior = await db.SupplyReviews.AsNoTracking().SingleOrDefaultAsync(r => r.Id == input.Id, ct);
        if (prior != null)
            return prior.Year == year && prior.Snapshot == snapshot ? prior.Version : throw new RuleViolation("monitorStale", 409);
        await db.RequireOpenYear(year, ct);
        var view = await Read(year, ct);
        if (input.ExpectedVersion != view.Version || input.Source != view.Source || input.Through != view.AsOf)
            throw new RuleViolation("monitorStale", 409);
        var originals = view.Lines.Where(l => !l.Source.StartsWith("manual-", StringComparison.Ordinal)).ToDictionary(l => l.Source);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in input.Lines)
        {
            if (row is null || row.Source is null || row.Number is null || row.Number != Validation.Require(row.Number, 100, "monitorInvalid") ||
                !seen.Add(row.Number) || row.Date.Year != year || row.Date > input.Through || !DoubleEntry.IsMoney(row.AmountEur) ||
                row.Treatment is not ("include" or "exclude" or "adjustment") ||
                row.Treatment == "include" && row.AmountEur <= 0m || row.Treatment == "adjustment" && row.AmountEur >= 0m)
                throw new RuleViolation("monitorInvalid");
            if (row.Source != "manual-" + row.Number &&
                (!originals.Remove(row.Source, out var original) || original.Number != row.Number))
                throw new RuleViolation("monitorInvalid");
            if (row.Treatment != "include") Validation.Require(row.Note, 250, "monitorInvalid");
            else Validation.Optional(row.Note, 250, "monitorInvalid");
        }
        if (originals.Count != 0) throw new RuleViolation("monitorInvalid");
        db.SupplyReviews.Add(new() { Id = input.Id, Year = year, Version = view.Version + 1,
            Snapshot = snapshot, Actor = actor, SavedAt = clock.Now });
        await db.SaveChangesAsync(ct);
        await Observe(year, actor, ct);
        await tx.CommitAsync(ct);
        return view.Version + 1;
    }
}
