using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record ApplyConversion(Guid Id, int ProfileVersion, int PackageVersion, string Source, DateOnly BooksFrom,
    DateOnly? VatFrom, string Evidence, bool Confirmed);
public sealed record ConversionSnapshot(TradeYear Before, TradeTimeline Original, TradeTimeline Proposed,
    DateOnly LostOn, DateOnly? AdvancesFrom, string PackageHash, string CaseSource, string OpeningSource, HandoverItem[] Opening);
public sealed record RecordMovement(Guid Id, string Source, string? Item, Guid? ReceiptId, DateOnly On, string Reference,
    string Currency, decimal Amount, decimal EuroPerUnit, string Evidence, Guid? Reverses = null);
public sealed record BookMovement(Guid Id, DateOnly On, string Side, string Reference, string Currency, decimal Amount,
    decimal EuroAmount, string? Item, bool Automatic, string Evidence, bool Reversed);
public sealed record TransferBalance(HandoverItem Document, decimal Settled, decimal Remaining);
public sealed record ConversionView(int Year, bool Applied, int ProfileVersion, int PackageVersion, string Source,
    DateOnly? BooksFrom, DateOnly? VatFrom, DateOnly? AdvancesFrom, TradePeriod[] Before, TradePeriod[] After,
    string[] Blockers, TransferBalance[] Balances, BookMovement[] Movements, decimal FlatEur, decimal IncomeEur,
    decimal ExpenseEur, string? Evidence, DateTimeOffset? AppliedAt, string? Actor, bool Changed);

public sealed class TradeConversions(CroLedgerDb db, BusinessDirectory directory, TradeHandovers handovers,
    ReceiptService receipts, BusinessClock clock)
{
    private static RuleViolation Conflict() => new("conversionConflict", 409);
    private static RuleViolation Invalid() => new("conversionInvalid");
    private static string Digest(object data) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data)));

    public async Task<ConversionView> Preview(int year, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        return (await Read(year, ct)).View;
    }

    private async Task<(ConversionView View, ConversionSnapshot? Plan)> Read(int year, CancellationToken ct)
    {
        var data = await handovers.Load(year, ct);
        var owner = data.Owner;
        var transition = data.Monitor.Transition;
        var schedule = transition.Facts.Schedule;
        var applied = await db.Conversions.AsNoTracking().SingleOrDefaultAsync(c => c.Oib == owner.Oib && c.Year == year, ct);
        var plan = applied == null ? null : BusinessDirectory.FromJson<ConversionSnapshot>(applied.Snapshot);
        var books = applied?.BooksFrom ?? schedule.BooksFrom;
        var vat = applied == null ? schedule.VatFrom : applied.VatFrom;
        var openingSource = Digest(new { data.View.Items, entries = data.Receipts.Where(r => r.ReceivedOn < books) });
        var profile = await directory.TradeFor(year, ct);
        var history = await directory.History(ct);
        var current = history.FirstOrDefault()?.Timeline;
        var package = await db.Handovers.AsNoTracking().Where(h => h.Oib == owner.Oib && h.Year == year)
            .OrderByDescending(h => h.Version).Select(h => new { h.Request, h.Version, h.Reviewed, h.Source, h.Digest }).FirstOrDefaultAsync(ct);
        var blockers = new List<string>();
        var opening = plan?.Opening ?? (package != null && package.Source == data.View.Source
            ? BusinessDirectory.FromJson<SaveHandover>(package.Request).Notes.Items : data.View.Items)
            .Where(i => i.Open > 0).ToArray();
        if (applied == null)
        {
            if (data.View.Locked) blockers.Add("caseLocked");
            if (package == null || !package.Reviewed || package.Source != data.View.Source || data.View.Blocked)
                blockers.Add("conversionPackage");
            if (!transition.Tasks.Any(t => t.Key == "rpo" && t.Stage == "decide") ||
                transition.Tasks.Any(t => t.Correction) || (vat != null && transition.Facts.Registration == null))
                blockers.Add("conversionDecision");
            if (current == null || books == null || books.Value.Year != year || schedule.LostOn == null)
                blockers.Add("conversionPeriod");
            else
            {
                try
                {
                    var proposed = TradeConversion.Split(current, books.Value, vat);
                    proposed.Validate(owner.Oib);
                    plan = new(profile, current, proposed, schedule.LostOn.Value, schedule.AdvancesFrom,
                        package?.Digest ?? "", transition.Source, openingSource, opening);
                    foreach (var locked in await db.YearRevisions.Select(r => r.Year).Distinct().ToListAsync(ct))
                        if (locked != year && !Slice(proposed, locked).SequenceEqual(Slice(current, locked)))
                            await db.RequireOpenYear(locked, ct);
                }
                catch (RuleViolation) { blockers.Add("conversionPeriod"); }
            }
        }
        var changes = await db.TransferMovements.AsNoTracking().Where(r => r.Year == year && r.Oib == owner.Oib)
            .OrderBy(r => r.On).ThenBy(r => r.Id).Select(r => r.Request).ToListAsync(ct);
        var saved = changes.Select(BusinessDirectory.FromJson<RecordMovement>).ToArray();
        var reversed = saved.Where(r => r.Reverses != null).Select(r => r.Reverses!.Value).ToHashSet();
        var links = saved.Where(r => r.ReceiptId != null && !reversed.Contains(r.Id)).ToDictionary(r => r.ReceiptId!.Value);
        var movements = new List<BookMovement>();
        var target = applied == null ? plan?.Proposed : current;
        var fiscal = await db.FiscalEvidence.AsNoTracking().Where(e => !e.Failed && e.ReceiptId != null)
            .Select(e => new { e.InvoiceId, e.ReceiptId }).ToArrayAsync(ct);
        var originals = opening.ToDictionary(i => i.Key);
        decimal flat = 0;
        for (var y = year; y <= Math.Min(FlatRateTax.LastYear, clock.Today.Year); y++)
        {
            var book = await receipts.AllReceipts(y, ct);
            if (y == year) flat = book.Entries.Where(r => r.Included && (books == null || r.ReceivedOn < books)).Sum(r => r.EuroAmount);
            if (books == null) continue;
            var periods = target == null ? [] : Slice(target, y);
            if (y == year && book.Entries.Any(r => r.Included && r.ReceivedOn < books &&
                !periods.Any(p => p.Flat && p.Intersects(r.ReceivedOn, r.ReceivedOn)))) blockers.Add("conversionPeriod");
            foreach (var r in book.Entries.Where(r => r.Included && r.ReceivedOn >= books))
            {
                var item = r.InvoiceId is { } id ? "invoice-" + id :
                    "ubl-" + fiscal.FirstOrDefault(e => e.ReceiptId == r.Id)?.InvoiceId;
                if (!originals.ContainsKey(item)) item = null;
                if (links.TryGetValue(r.Id, out var link))
                {
                    if (item != null && item != link.Item) blockers.Add("conversionReconcile");
                    item ??= link.Item;
                }
                if (!periods.Any(p => p.Active && p.Regime == TradeRegime.Income && p.Intersects(r.ReceivedOn, r.ReceivedOn)))
                {
                    if (y == year || item != null) blockers.Add("conversionPeriod");
                    else continue;
                }
                movements.Add(new(r.Id, r.ReceivedOn, "in", r.Reference, r.Currency, r.Amount, r.EuroAmount,
                    item, true, link?.Evidence ?? r.RateEvidence ?? r.DocumentNumber, false));
            }
        }
        foreach (var e in saved.Where(r => r.Reverses == null && r.ReceiptId == null))
            movements.Add(new(e.Id, e.On, "out", e.Reference, e.Currency, e.Amount, Money.Round(e.Amount * e.EuroPerUnit),
                e.Item, false, e.Evidence, reversed.Contains(e.Id)));
        var effective = movements.Where(r => !r.Reversed).ToArray();
        if (target != null && effective.Any(m => !target.Periods.Any(p => p.Active &&
            p.Regime == TradeRegime.Income && p.Intersects(m.On, m.On)))) blockers.Add("conversionPeriod");
        if (links.Keys.Any(id => !effective.Any(m => m.Automatic && m.Id == id))) blockers.Add("conversionReconcile");
        if (effective.Any(m => m.On < books || (m.Item != null && (!originals.TryGetValue(m.Item, out var row) ||
            row.Side != m.Side || row.Currency != m.Currency)))) blockers.Add("conversionReconcile");
        var balances = opening.Select(i =>
        {
            var settled = effective.Where(m => m.Item == i.Key).Sum(m => m.Amount);
            return new TransferBalance(i, settled, i.Open - settled);
        }).ToArray();
        if (balances.Any(b => b.Remaining < 0)) blockers.Add("conversionReconcile");
        var version = applied?.PackageVersion ?? package?.Version ?? 0;
        var source = Digest(new { owner.Oib, year, profileVersion = profile.Version, version, data.View.Source, applied = applied?.Id, saved, movements });
        var evidence = applied == null ? null : BusinessDirectory.FromJson<ApplyConversion>(applied.Request).Evidence;
        return (new(year, applied != null, profile.Version, version, source, books, vat,
            plan?.AdvancesFrom ?? schedule.AdvancesFrom, plan?.Original.Periods ?? current?.Periods ?? [], plan?.Proposed.Periods ?? [],
            blockers.Distinct().ToArray(), balances, movements.OrderBy(m => m.On).ThenBy(m => m.Id).ToArray(), flat,
            effective.Where(m => m.On.Year == year && m.Side == "in").Sum(m => m.EuroAmount), effective.Where(m => m.On.Year == year && m.Side == "out").Sum(m => m.EuroAmount),
            evidence, applied?.SavedAt, applied?.Actor, applied != null && (plan!.CaseSource != transition.Source || plan.OpeningSource != openingSource)), plan);
    }

    private static TradePeriod[] Slice(TradeTimeline timeline, int year)
    {
        DateOnly start = new(year, 1, 1), end = new(year, 12, 31);
        return timeline.Periods.Where(p => p.Intersects(start, end)).Select(p => p with
            { From = p.From < start ? start : p.From, To = p.To > end ? end : p.To }).ToArray();
    }

    public async Task<int> Apply(int year, ApplyConversion input, string actor, CancellationToken ct)
    {
        if (input.Id == Guid.Empty || !input.Confirmed) throw Invalid();
        Validation.Require(input.Evidence, 500, "conversionInvalid");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var owner = await directory.RequireObrtProfile(ct);
        var json = JsonSerializer.Serialize(input);
        var existing = await db.Conversions.AsNoTracking().FirstOrDefaultAsync(c => c.Id == input.Id ||
            (c.Year == year && c.Oib == owner.Oib), ct);
        if (existing != null)
            return existing.Year == year && existing.Oib == owner.Oib && existing.Request == json
                ? existing.ProfileVersion : throw Conflict();
        await db.RequireOpenYear(year, ct);
        var (view, plan) = await Read(year, ct);
        if (plan == null || view.Blockers.Length != 0 || view.ProfileVersion != input.ProfileVersion ||
            input.PackageVersion != view.PackageVersion || view.Source != input.Source ||
            view.BooksFrom != input.BooksFrom || view.VatFrom != input.VatFrom ||
            await db.TradeRevisions.AnyAsync(r => r.Id == input.Id, ct)) throw Conflict();
        var now = clock.Now;
        var version = view.ProfileVersion + 1;
        db.TradeRevisions.Add(new() { Id = input.Id, Version = version, Actor = actor, SavedAt = now,
            Snapshot = JsonSerializer.Serialize(plan.Proposed) });
        db.Conversions.Add(new() { Id = input.Id, Year = year, Oib = owner.Oib, Actor = actor,
            ProfileVersion = version, PackageVersion = view.PackageVersion, BooksFrom = input.BooksFrom,
            VatFrom = input.VatFrom, Request = json, Snapshot = JsonSerializer.Serialize(plan), SavedAt = now });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return version;
    }

    public async Task<Guid> Record(int year, RecordMovement input, string actor, CancellationToken ct)
    {
        if (input.Id == Guid.Empty || input.On > clock.Today || input.On.Year > FlatRateTax.LastYear) throw Invalid();
        Validation.Require(input.Evidence, 500, "conversionInvalid");
        var reference = Validation.Require(input.Reference, 100, "conversionInvalid").ToUpperInvariant();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var owner = await directory.RequireObrtProfile(ct);
        var json = JsonSerializer.Serialize(input);
        var prior = await db.TransferMovements.AsNoTracking().FirstOrDefaultAsync(r =>
            r.Id == input.Id || (r.Oib == owner.Oib && r.Reference == reference), ct);
        if (prior != null) return prior.Oib == owner.Oib && prior.Year == year && prior.Request == json ? prior.Id : throw Conflict();
        await db.RequireOpenYear(input.On.Year, ct);
        var (view, plan) = await Read(year, ct);
        if (view.Source != input.Source) throw Conflict();
        if (input.Reverses is { } undo)
        {
            var old = view.Movements.SingleOrDefault(r => r.Id == undo && !r.Reversed && !r.Automatic) ?? throw Invalid();
            if (old.On != input.On || input.ReceiptId != null || input.Item != old.Item ||
                input.Amount != old.Amount || input.Currency != old.Currency) throw Invalid();
        }
        else
        {
            if (view.BooksFrom == null || input.On < view.BooksFrom ||
                !DoubleEntry.IsMoney(input.Amount) || input.Amount <= 0 ||
                input.Currency is not ("EUR" or "GBP" or "USD") ||
                input.EuroPerUnit <= 0 || input.EuroPerUnit > 10000 || decimal.Round(input.EuroPerUnit, 8) != input.EuroPerUnit ||
                input.Currency == "EUR" && input.EuroPerUnit != 1) throw Invalid();
            if (input.Item != null)
            {
                var balance = view.Balances.SingleOrDefault(b => b.Document.Key == input.Item) ?? throw Invalid();
                if (balance.Document.Currency != input.Currency || balance.Remaining < input.Amount ||
                    balance.Document.Side != (input.ReceiptId == null ? "out" : "in")) throw Invalid();
            }
            if (input.ReceiptId is { } receipt)
            {
                if (input.Item == null || !view.Movements.Any(m => m.Automatic && m.Item == null && m.Id == receipt &&
                    m.On == input.On && m.Currency == input.Currency && m.Amount == input.Amount) ||
                    await db.TransferMovements.AnyAsync(m => m.ReceiptId == receipt, ct)) throw Conflict();
            }
            else if (plan != null && !(view.Applied ? (await directory.History(ct))[0].Timeline : plan.Proposed).Periods.Any(p => p.Active && p.Regime == TradeRegime.Income &&
                p.Intersects(input.On, input.On))) throw Invalid();
        }
        db.TransferMovements.Add(new() { Id = input.Id, Year = year, On = input.On, Actor = actor, Oib = owner.Oib,
            Request = json, SavedAt = clock.Now, Reference = reference, ReceiptId = input.ReceiptId });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return input.Id;
    }
}
