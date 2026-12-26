using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record CoverageReport(string Account, string Currency, List<BalanceWindow> Windows,
    BalanceCheck Check, int OpeningCount, int Pending, int Unlinked, int Disputed);

public sealed partial class RevolutStatements
{
    public async Task<CoverageReport> Coverage(string account, string currency, CancellationToken ct)
    {
        account = Validation.Require(account, 86, "statementAccount").ToUpperInvariant();
        if (currency is not ("GBP" or "EUR" or "USD")) throw new RuleViolation("statementAccount");
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var owner = await directory.RequireObrtProfile(ct);
        var archives = db.Statements.Where(s => s.Oib == owner.Oib && s.Account == account);
        var windows = new List<BalanceWindow>();
        var disputed = 0;

        await foreach (var snapshot in archives.Select(s => s.Snapshot).AsAsyncEnumerable().WithCancellation(ct))
        {
            var view = BusinessDirectory.FromJson<StatementPreview>(snapshot);
            var balance = view.Balances.SingleOrDefault(b => b.Currency == currency);
            if (balance == null) continue;
            windows.Add(new(view.From, view.To, balance.Opening, balance.Closing, view.Digest));
            disputed += view.Rows.Count(r => r.Line.Currency == currency && r.Status == "overlap");

        }
        var openings = await db.OpeningBalances.Where(o => o.Currency == currency &&
            db.AppliedImports.Any(a => a.Id == o.ApplicationId)).Select(o => new { o.Account, o.On, o.Amount }).ToListAsync(ct);
        var entries = await db.StatementEntries.Where(e => e.Account == account && e.Currency == currency &&
            archives.Any(a => a.Id == e.ArchiveId)).Select(e => new { e.On, e.Net, e.Data, e.Format, e.Identity }).ToListAsync(ct);
        var linked = await db.RevolutTransactions.Where(t => t.AmountGbp > 0 &&
                db.Payments.Where(p => p.RevolutTransactionId == t.Id && p.ReversalId == null).Sum(p => p.Amount) +
                db.StandaloneReceipts.Where(r => r.RevolutTransactionId == t.Id && r.ReversalId == null).Sum(r => r.Amount) == t.AmountGbp)
            .Select(t => new { t.TransactionId, t.PdfIdentity }).ToListAsync(ct);
        var csv = linked.Select(t => t.TransactionId).ToHashSet();
        var pdf = linked.Select(t => t.PdfIdentity).ToHashSet();
        var unlinked = entries.Count(e => e.Net > 0 && (e.Format == "pdf" ? !pdf.Contains(e.Identity) :
            e.Format != "csv" || currency != "GBP" || !csv.Contains(BusinessDirectory.FromJson<StatementLine>(e.Data).BankId!)));
        var pending = await db.StatementEntries.CountAsync(e => e.Account == account && e.Currency == currency &&
            e.Format == "pdf" && e.Currency == "GBP" && e.Net > 0 && archives.Any(a => a.Id == e.ArchiveId) &&
            !db.RevolutTransactions.Any(t => t.PdfIdentity == e.Identity), ct);
        var matched = openings.Where(o => o.Account.Trim().Equals(account, StringComparison.OrdinalIgnoreCase))
            .Select(o => (o.On, o.Amount)).ToArray();
        var check = StatementContinuity.Check(windows, entries.Select(e => (e.On, e.Net)), matched, disputed > 0);
        return new(account, currency, windows.OrderBy(w => w.From).ThenBy(w => w.To).ThenBy(w => w.Source, StringComparer.Ordinal).ToList(),
            check, matched.Length, pending, unlinked, disputed);
    }
}
