using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record HandoverItem(string Key, string Side, string Number, string Partner, DateOnly Issued,
    DateOnly? Due, string Currency, decimal Original, decimal Paid, decimal Credits, string Evidence, DateOnly? ReceivedOn = null)
{
    public decimal Open => Original - Paid - Credits;
}
public sealed record HandoverNotes(string Office, string Bank, string Pkk, string Assets, string Annual,
    string Coverage, bool Customers, bool Suppliers, bool Boundary, HandoverItem[] Items);
public sealed record SaveHandover(Guid Id, int ExpectedVersion, string Source, HandoverNotes Notes, bool Reviewed);
public sealed record HandoverFile(int Version, DateTimeOffset SavedAt, bool Reviewed, string Digest, string Source);
public sealed record HandoverView(int Year, DateOnly? Cutoff, bool Locked, bool Demo, string Source,
    HandoverItem[] Items, HandoverNotes? Previous, HandoverFile[] Versions, string[] Warnings,
    decimal Collected, decimal Boundary, decimal Advances, bool Vat, bool Projected, bool Blocked);
internal sealed record HandoverData(HandoverView View, TaxpayerDetails Owner, TurnoverView Monitor,
    KprEntry[] Receipts, FlatRateTaxPayment[] Payments, ContributionPeriod[] Contributions, BankLine[] Bank);

public sealed partial class TradeHandovers(CroLedgerDb db, BusinessDirectory directory, TurnoverMonitor monitor,
    ReceiptService receipts, FlatRateAdvances advances, FlatRateContributions contributions, BusinessClock clock,
    InstallationMode mode)
{
    private static RuleViolation Invalid() => new("handoverInvalid");
    private static RuleViolation Stale() => new("handoverStale", 409);
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public async Task<HandoverView> Preview(int year, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        return (await Load(year, ct)).View;
    }

    internal async Task<HandoverData> Load(int year, CancellationToken ct)
    {
        var owner = await directory.RequireObrtProfile(ct);
        var m = await monitor.Read(year, ct, false);
        var t = m.Transition;
        var schedule = t.Facts.Schedule;
        var cutoff = schedule.BooksFrom;
        var until = cutoff ?? new DateOnly(year, 1, 1);
        var end = new DateOnly(year + 1, 1, 1);
        var projected = until > clock.Today;
        var rows = new List<HandoverItem>();
        var warnings = new List<string>();
        if (cutoff != null) await Documents(until, rows, warnings, ct);
        var entries = (await receipts.AllReceipts(year, ct)).Entries.Where(e => e.ReceivedOn <= until).ToArray();
        decimal Total(bool boundary) => entries.Where(e => e.Included && (e.ReceivedOn == until) == boundary)
            .Sum(e => e.EuroAmount);
        var paid = (await advances.GetYear(year, ct)).Quarters.SelectMany(q => q.Payments)
            .Where(p => p.PaidOn < until).OrderBy(p => p.Id).ToArray();
        var periods = (await contributions.GetYear(year, ct)).Periods.OrderBy(p => p.Id).ToArray();
        var bank = await db.RevolutTransactions.AsNoTracking().Where(r => r.ReceivedOn.Year == year && r.ReceivedOn <= until)
            .OrderBy(r => r.ReceivedOn).ThenBy(r => r.Id).Select(r => new BankLine(r.Id, r.TransactionId, r.ReceivedOn,
                r.Description, r.Reference, r.AmountGbp, r.FeeGbp, r.StatementSha256,
                db.Payments.Where(p => p.RevolutTransactionId == r.Id && p.ReversalId == null)
                    .Select(p => (Guid?)p.Id).FirstOrDefault() ??
                db.StandaloneReceipts.Where(p => p.RevolutTransactionId == r.Id && p.ReversalId == null)
                    .Select(p => (Guid?)p.Id).FirstOrDefault(),
                db.CurrentDecisions.Where(d => d.BankId == r.TransactionId && d.Currency == "GBP")
                    .Select(d => (Guid?)d.Id).FirstOrDefault())).ToArrayAsync(ct);
        await db.AttachBankShares(bank, ct);
        var items = rows.OrderBy(r => r.Issued).ThenBy(r => r.Key, StringComparer.Ordinal).ToArray();
        var files = db.Handovers.AsNoTracking().Where(h => h.Year == year && h.Oib == owner.Oib).OrderByDescending(h => h.Version);
        var versions = await files.Select(h => new HandoverFile(h.Version, h.SavedAt, h.Reviewed, h.Digest, h.Source)).ToArrayAsync(ct);
        var last = await files.Select(h => h.Request).FirstOrDefaultAsync(ct);
        var previous = last == null ? null : BusinessDirectory.FromJson<SaveHandover>(last).Notes;
        var blocked = cutoff == null || projected || until >= end || m.Scope == "unknown" || !m.Complete ||
            t.Tasks.Any(task => task.Correction || task.Stage == "open");
        var source = Hash(JsonSerializer.SerializeToUtf8Bytes(new { owner.Oib, owner.Name, owner.Address,
            t.Source, t.Version, cutoff, items, warnings, entries, bank, paid, periods, supplyVersion = m.Version, originals = m.Source, m.Complete, projected, blocked }));
        return new(new(year, cutoff, m.Locked, mode.IsDemo, source, items, previous, versions, warnings.ToArray(),
            Total(false), Total(true), paid.Where(p => p.Correction == null).Sum(p => p.AmountEur),
            schedule.Ppdv != null, projected, blocked), owner, m, entries, paid, periods, bank);
    }

    private async Task Documents(DateOnly until, List<HandoverItem> rows, List<string> warnings, CancellationToken ct)
    {
        var imported = await (from h in db.HistoricalInvoices.AsNoTracking()
                              join a in db.AppliedImports on h.ApplicationId equals a.Id
                              where h.Issued < until && a.Cutover <= until
                              select new { h.Identity, h.Data, Paid = h.Paid + db.StandaloneReceipts
                                  .Where(r => r.HistoricalInvoiceId == h.Id && r.ReversalId == null && r.ReceivedOn < until)
                                  .Sum(r => r.Amount), h.Issued, h.Customer, h.Number, a.BatchId }).ToListAsync(ct);
        foreach (var h in imported)
        {
            var data = JsonSerializer.Deserialize<JsonElement>(h.Data);
            var total = decimal.Parse(data.GetProperty("total").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
            if (total == h.Paid) continue;
            rows.Add(new("history-" + h.Identity, "in", h.Number, h.Customer, h.Issued,
                data.TryGetProperty("dueDate", out var due) ? DateOnly.ParseExact(due.GetString()!, "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture) : null,
                data.GetProperty("currency").GetString()!, total, h.Paid, 0, $"CLIF {h.BatchId} / {h.Identity}"));
        }
        var invoices = await (from i in db.Invoices.AsNoTracking() join d in db.Documents on i.Id equals d.InvoiceId
            where i.IssueDate < until && i.Status != InvoiceStatus.Draft
            select new { i.Id, i.Number, i.CustomerName, i.IssueDate, i.Currency, i.Total, i.OriginalInvoiceId,
                d.Sha256, d.SnapshotJson, Paid = db.Payments.Where(p => p.InvoiceId == i.Id &&
                    p.ReversalId == null && p.ReceivedOn < until).Sum(p => p.Amount) }).ToArrayAsync(ct);
        var links = (await db.ActiveAdjustments.Where(a => a.Date < until).ToListAsync(ct)).ToLookup(a => a.InvoiceId);
        var credits = invoices.Where(i => i.OriginalInvoiceId != null).ToLookup(i => i.OriginalInvoiceId!.Value);
        foreach (var i in invoices.Where(i => i.OriginalInvoiceId == null))
        {
            var doc = BusinessDirectory.FromJson<InvoiceDocument>(i.SnapshotJson);
            var related = links[i.Id].ToArray();
            var credited = credits[i.Id].Sum(c => Math.Abs(c.Total)) + related.Where(a => a.Kind == "credit").Sum(a => a.Amount);
            var paid = i.Paid + related.Where(a => a.Kind == "advance").Sum(a => a.Amount);
            var due = credited + paid - i.Total - related.Where(a => a.Kind == "refund").Sum(a => a.Amount);
            if (due > 0) warnings.Add($"Povrat / Refund · {i.Number} · {due} {i.Currency}");
            var evidence = related.Length == 0 ? i.Sha256 : i.Sha256 + " · " +
                Hash(JsonSerializer.SerializeToUtf8Bytes(related.OrderBy(a => a.Id).Select(a => a.Id)));
            rows.Add(new("invoice-" + i.Id, "in", i.Number!, i.CustomerName, i.IssueDate!.Value, doc.DueDate,
                i.Currency, i.Total, Math.Min(paid, i.Total - credited), credited, evidence));
        }
        var originals = await db.ElectronicInvoices.AsNoTracking().Where(r => r.IssueDate < until &&
            (r.ReceivedOn == null || r.ReceivedOn < until)).OrderBy(r => r.Id)
            .Select(r => new { r.Id, r.Direction, r.Snapshot, r.Sha256, r.ReceivedOn }).ToArrayAsync(ct);
        var docs = originals.Select(r => (Row: r, Doc: BusinessDirectory.FromJson<ElectronicDocument>(r.Snapshot))).ToArray();
        var reported = await (from e in db.FiscalEvidence.AsNoTracking() join r in db.StandaloneReceipts on e.ReceiptId equals r.Id
            where !e.Failed && r.ReversalId == null && r.ReceivedOn < until
            select new { e.InvoiceId, r.Id, r.Amount }).Distinct().ToArrayAsync(ct);
        foreach (var (row, doc) in docs)
        {
            if (doc.Kind == ElectronicKind.Credit)
            {
                if (!docs.Any(c => c.Row.Direction == row.Direction && c.Doc.SupplierOib == doc.SupplierOib &&
                    c.Doc.Number == doc.OriginalNumber && c.Doc.IssueDate == doc.OriginalDate))
                    warnings.Add("UBL · " + doc.Number + " · " + doc.OriginalNumber + " · -" + Math.Abs(doc.Payable) + " EUR");
                continue;
            }
            if (doc.Kind == ElectronicKind.Advance) { warnings.Add("UBL · " + doc.Number + " · " + doc.Payable + " EUR"); continue; }
            var outgoing = row.Direction == OpenItemKind.Receivable;
            var credit = docs.Where(c => c.Row.Direction == row.Direction && c.Doc.Kind == ElectronicKind.Credit &&
                c.Doc.SupplierOib == doc.SupplierOib && c.Doc.OriginalNumber == doc.Number && c.Doc.OriginalDate == doc.IssueDate)
                .Sum(c => Math.Abs(c.Doc.Payable));
            rows.Add(new("ubl-" + row.Id, outgoing ? "in" : "out", doc.Number, outgoing ? doc.BuyerName : doc.SupplierName,
                doc.IssueDate, doc.DueDate, "EUR", doc.Net + doc.Tax,
                doc.Prepaid + reported.Where(r => r.InvoiceId == row.Id).Sum(r => r.Amount), credit, row.Sha256, outgoing ? null : row.ReceivedOn));
        }
        var sales = await db.TradeSales.AsNoTracking().Where(r => r.Year <= until.Year).OrderBy(r => r.Id)
            .Select(r => r.Snapshot).ToArrayAsync(ct);
        foreach (var sale in sales.Select(BusinessDirectory.FromJson<TradeSaleView>).Where(r => r.Sale.IssuedOn < until))
            warnings.Add("F1 · " + sale.Number + " · " + sale.Sale.Amount + " EUR");
    }

    private static void Validate(HandoverView view, SaveHandover cmd)
    {
        if (view.Cutoff == null || cmd.Id == Guid.Empty || cmd.Notes is not { Items: { Length: <= 5000 } } n)
            throw Invalid();
        foreach (var value in new[] { n.Office, n.Bank, n.Pkk, n.Assets, n.Annual, n.Coverage })
        {
            if (value == null || value.Length > 1000) throw Invalid();
            if (cmd.Reviewed) Validation.Require(value, 1000, "handoverInvalid");
        }
        if (cmd.Reviewed && (view.Blocked || !n.Customers || !n.Suppliers || !n.Boundary)) throw Invalid();
        var known = view.Items.ToDictionary(r => r.Key);
        var keys = new HashSet<string>();
        var numbers = new HashSet<(string, string, string, int)>();
        foreach (var r in n.Items)
        {
            if (r == null || r.Key == null || !keys.Add(r.Key) || r.Side is not ("in" or "out") ||
                r.Number == null || r.Partner == null || r.Issued.Year < 1900 || r.Issued >= view.Cutoff ||
                r.Due < r.Issued || r.Currency is not ("EUR" or "USD" or "GBP") ||
                !DoubleEntry.IsMoney(r.Original) || !DoubleEntry.IsMoney(r.Paid) || !DoubleEntry.IsMoney(r.Credits) ||
                r.Original <= 0 || r.Paid < 0 || r.Credits < 0 || r.Open < 0) throw Invalid();
            if (r.Side == "out")
            {
                if (r.ReceivedOn < r.Issued || r.ReceivedOn >= view.Cutoff || (cmd.Reviewed && r.ReceivedOn == null))
                    throw new RuleViolation("handoverReceived");
            }
            else if (r.ReceivedOn != null) throw Invalid();
            var partner = Validation.Require(r.Partner, 300, "handoverInvalid").ToUpperInvariant();
            var number = Validation.Require(r.Number, 150, "handoverInvalid").ToUpperInvariant();
            if (!numbers.Add((r.Side, number, r.Side == "out" ? partner : "", r.Issued.Year))) throw Invalid();
            Validation.Require(r.Evidence, 500, "handoverInvalid");
            if (known.Remove(r.Key, out var item))
            {
                if (r != (item with { Paid = r.Paid, Credits = r.Credits, Evidence = r.Evidence }) ||
                    r.Paid < item.Paid || r.Credits < item.Credits ||
                    ((r.Paid != item.Paid || r.Credits != item.Credits) && r.Evidence.Trim() == item.Evidence)) throw Invalid();
            }
            else if (!r.Key.StartsWith("manual-", StringComparison.Ordinal) ||
                !Guid.TryParse(r.Key[7..], out var id) || id == Guid.Empty) throw Invalid();
        }
        if (known.Count != 0) throw Invalid();
    }

    public async Task<int> Save(int year, SaveHandover cmd, string actor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var owner = await directory.RequireObrtProfile(ct);
        var request = JsonSerializer.Serialize(cmd);
        var existing = await db.Handovers.AsNoTracking().Where(h => h.Id == cmd.Id)
            .Select(h => new { h.Year, h.Oib, h.Request, h.Version }).SingleOrDefaultAsync(ct);
        if (existing != null)
            return existing.Year == year && existing.Oib == owner.Oib && request == existing.Request ? existing.Version : throw Stale();
        await db.RequireOpenYear(year, ct);
        var data = await Load(year, ct);
        if (cmd.Source != data.View.Source || cmd.ExpectedVersion != (data.View.Versions.FirstOrDefault()?.Version ?? 0)) throw Stale();
        Validate(data.View, cmd);
        var version = cmd.ExpectedVersion + 1;
        var now = clock.Now;
        var archive = Archive(data, cmd, version, actor, now);
        db.Handovers.Add(new() { Id = cmd.Id, Oib = owner.Oib, Year = year, Version = version, Actor = actor,
            Request = request, Source = cmd.Source, SavedAt = now, Reviewed = cmd.Reviewed, Digest = Hash(archive), Archive = archive });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return version;
    }

    public async Task<byte[]> Download(int year, int version, CancellationToken ct)
    {
        var owner = await directory.RequireObrtProfile(ct);
        var file = await db.Handovers.AsNoTracking().SingleOrDefaultAsync(h => h.Oib == owner.Oib &&
            h.Year == year && h.Version == version, ct) ?? throw new RuleViolation("handoverInvalid", 404);
        if (file.Digest != Hash(file.Archive)) throw Stale();
        return file.Archive;
    }
}
