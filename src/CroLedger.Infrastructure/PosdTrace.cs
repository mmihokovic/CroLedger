using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record TraceBank(BankLine Line, Guid? ArchiveId, string? Classification);
public sealed record TraceHistory(Guid Receipt, Guid Batch);
internal sealed record SavedSources(string Oib, KprYear Book, TraceBank[] Bank, TraceHistory[] History);
public sealed record PosdTrace(Guid Id, int Year, DateTimeOffset SavedAt, Guid[] ReceiptIds, decimal CashEur,
    decimal NonCashEur, decimal CashDelta, decimal NonCashDelta, KprYear? Book, TraceBank[] Bank,
    TraceHistory[] History, KprEntry[] Current);

public sealed partial class FlatRateTaxReports
{
    private async Task<SavedSources> Capture(int year, string owner, CancellationToken ct)
    {
        var book = await receipts.Kpr(year, ct);
        var from = new DateOnly(year, 1, 1);
        var bank = await TradeClosing.BankSources(db, owner, from, from.AddYears(1), ct);
        var digests = bank.Select(b => b.StatementSha256).Distinct().ToArray();
        var archives = await db.Statements.Where(s => s.Oib == owner && digests.Contains(s.Digest))
            .ToDictionaryAsync(s => s.Digest, s => (Guid?)s.Id, ct);
        var decisions = bank.Where(b => b.DecisionId.HasValue).Select(b => b.DecisionId!.Value).ToArray();
        var kinds = await db.BankDecisions.Where(d => decisions.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Kind, ct);
        var ids = book.Entries.Select(e => e.Id).ToArray();
        var history = await (from r in db.StandaloneReceipts
                             join h in db.HistoricalInvoices on r.HistoricalInvoiceId equals h.Id
                             join a in db.AppliedImports on h.ApplicationId equals a.Id
                             where a.Oib == owner && ids.Contains(r.Id)
                             select new TraceHistory(r.Id, a.BatchId)).ToArrayAsync(ct);
        return new(owner, book, bank.Select(b => new TraceBank(b, archives.GetValueOrDefault(b.StatementSha256),
            b.DecisionId is Guid id ? kinds.GetValueOrDefault(id) : null)).ToArray(), history);
    }

    public async Task<PosdTrace> Trace(int year, Guid id, CancellationToken ct)
    {
        var owner = await directory.RequireObrtProfile(ct);
        var row = await RequireReport(year, id, ct);
        var report = Report(row.SnapshotJson, row.FilingJson);
        using var snapshot = JsonDocument.Parse(row.SnapshotJson);
        var saved = snapshot.RootElement.TryGetProperty("Evidence", out var value) ? value.Deserialize<SavedSources>() : null;
        var savedOwner = saved?.Oib ?? System.Xml.Linq.XDocument.Load(new MemoryStream(row.Xml))
            .Descendants().FirstOrDefault(n => n.Name.LocalName == "OIB")?.Value;
        if (savedOwner != owner.Oib) throw new RuleViolation("posdNotFound", 404);
        var preview = report.Preview;
        var current = await receipts.Kpr(year, ct);
        return new(id, year, report.SavedAt, preview.ReceiptIds.ToArray(), preview.Facts.CashEur, preview.Facts.NonCashEur,
            preview.Facts.CashEur - preview.RecordedCashEur, preview.Facts.NonCashEur - preview.RecordedNonCashEur,
            saved?.Book, saved?.Bank ?? [], saved?.History ?? [], current.Entries.ToArray());
    }
}
