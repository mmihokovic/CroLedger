using System.Globalization;
using System.Text.Json;
using CroLedger.Application;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record PriorReceipt(Guid Id, DateOnly On, decimal Amount, string Evidence, Guid[] Candidates);
public sealed record ClosingHistory(Guid Id, string Number, DateOnly Issued, string Customer, string Currency,
    decimal Total, decimal OpeningPaid, decimal Open, Guid[] Receipts, PriorReceipt[] Prior);
public sealed record ReportComparison(Guid Id, decimal CashDelta, decimal NonCashDelta, decimal AdvancesDelta,
    Guid[] OnlyBook, Guid[] OnlyReport);
public sealed record Reconciliation(decimal LinkedEur, decimal OtherNonCashEur, ReportComparison[] Reports);

public sealed partial class TradeClosing
{
    // Review-only keys must be stable across reloads and overlapping files.
    private static Guid ReviewKey(string key) =>
        new(Convert.FromHexString(Fingerprint(key)[..32]));

    internal static async Task<BankLine[]> PendingPdf(CroLedgerDb db, string oib, DateOnly start, DateOnly until, CancellationToken ct)
    {
        var entries = await (from e in db.StatementEntries.AsNoTracking()
                             join a in db.Statements on e.ArchiveId equals a.Id
                             where e.Format == "pdf" && e.Currency == "GBP" && e.Net > 0 &&
                                 e.On >= start && e.On < until && a.Oib == oib &&
                                 !db.RevolutTransactions.Any(t => t.PdfIdentity == e.Identity)
                             orderby e.On, e.Identity
                             select new { e.Identity, e.Data, e.Account, e.On, e.Net, a.Digest }).ToListAsync(ct);
        var rows = new List<BankLine>();
        foreach (var e in entries)
        {
            var line = JsonSerializer.Deserialize<StatementLine>(e.Data)!;
            if (line.Type is not ("MOA" or "MOR")) continue;
            rows.Add(new(ReviewKey(e.Identity), "PDF-UTC-" + e.Identity, e.On, line.Description,
                $"{e.Account} · PDF {line.Page} · {line.Type}", e.Net, 0, e.Digest, null));
        }
        return rows.ToArray();
    }

    private async Task<ClosingHistory[]?> Imported(string oib, KprYear book, DateOnly until, CancellationToken ct)
    {
        var apps = await db.AppliedImports.Where(a => a.Oib == oib && a.Cutover < until)
            .Select(a => new { a.Id, a.Request }).ToListAsync(ct);
        if (apps.Count == 0) return null;
        var adjustments = apps.ToDictionary(a => a.Id, a => BusinessDirectory.FromJson<ApplyImport>(a.Request)
            .Adjustments.ToDictionary(r => r.Identity));
        var ids = adjustments.Keys.ToArray();
        var invoices = await db.HistoricalInvoices.AsNoTracking().Where(h => ids.Contains(h.ApplicationId) &&
            h.Issued < until).OrderBy(h => h.Issued).ThenBy(h => h.Id).ToListAsync(ct);
        var payments = (await db.StandaloneReceipts.Where(r => r.HistoricalInvoiceId != null &&
                r.ReversalId == null && r.ReceivedOn < until)
            .OrderBy(r => r.ReceivedOn).ThenBy(r => r.Id)
            .Select(r => new { r.Id, r.HistoricalInvoiceId, r.ReceivedOn, r.Amount }).ToListAsync(ct))
            .ToLookup(r => r.HistoricalInvoiceId!.Value);
        var allocated = payments.SelectMany(group => group).Select(r => r.Id).ToHashSet();
        var available = book.Entries.Where(r => r.Included && r.InvoiceId == null && !allocated.Contains(r.Id))
            .ToLookup(r => (r.DocumentNumber, r.Currency, r.ReceivedOn, r.Amount));
        var result = new List<ClosingHistory>();
        foreach (var h in invoices)
        {
            using var json = JsonDocument.Parse(h.Data);
            var currency = json.RootElement.GetProperty("currency").GetString()!;
            var total = decimal.Parse(json.RootElement.GetProperty("total").GetString()!, CultureInfo.InvariantCulture);
            var prior = adjustments[h.ApplicationId][h.Identity].Settlements.Where(p => p.On.Year == book.Year)
                .Select((p, index) => new PriorReceipt(ReviewKey($"{h.Id}/{index}"), p.On, p.Amount, p.Evidence,
                    available[(h.Number, currency, p.On, p.Amount)].Select(r => r.Id).Order().ToArray())).ToArray();
            var open = total - h.Paid - payments[h.Id].Sum(r => r.Amount);
            var current = payments[h.Id].Where(r => r.ReceivedOn.Year == book.Year).Select(r => r.Id).ToArray();
            if (h.Issued.Year == book.Year || open != 0 || current.Length > 0 || prior.Length > 0)
                result.Add(new(h.Id, h.Number, h.Issued, h.Customer, currency, total, h.Paid, open, current, prior));
        }
        return result.Count == 0 ? null : result.ToArray();
    }

    private static Reconciliation Compare(ClosingSources data)
    {
        var book = data.Book;
        var active = book.Entries.Where(e => e.Included).ToDictionary(e => e.Id);
        var linked = data.Bank.SelectMany(b => b.Shares?.Select(s => s.ReceiptId) ??
            (b.ReceiptId.HasValue ? new[] { b.ReceiptId.Value } : Array.Empty<Guid>())).ToHashSet();
        var bankEur = active.Values.Where(e => linked.Contains(e.Id) && e.Channel == ReceiptChannel.NonCash)
            .Sum(e => e.EuroAmount);
        return new(bankEur, book.NonCashEur - bankEur, data.Tax.Reports.Select(r =>
        {
            var facts = r.Preview.Facts;
            return new ReportComparison(r.Id, facts.CashEur - book.CashEur, facts.NonCashEur - book.NonCashEur,
                facts.PaidTaxEur - data.Advances.PaidEur, active.Keys.Except(r.Preview.ReceiptIds).Order().ToArray(),
                r.Preview.ReceiptIds.Except(active.Keys).Order().ToArray());
        }).ToArray());
    }
}
