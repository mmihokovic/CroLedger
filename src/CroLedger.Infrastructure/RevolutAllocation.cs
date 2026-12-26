using System.Globalization;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record PdfCredit(string Identity, string Account, DateOnly Day, decimal Amount, decimal? Balance,
    string Description, int Page, bool Overlap);
public sealed record ConfirmPdfCredit(string Identity, DateOnly ReceivedOn, bool Confirmed);

public sealed partial class CroLedgerDb
{
    internal async Task<List<RevolutInvoice>> OpenGbpHistory(DateOnly day, CancellationToken ct)
    {
        var items = await (from h in HistoricalInvoices.AsNoTracking()
                           join a in AppliedImports on h.ApplicationId equals a.Id
                           where a.Cutover <= day && h.Issued <= day
                           select new { h.Id, h.Number, h.Customer, h.Issued, h.Data,
                               Paid = h.Paid + StandaloneReceipts.Where(r => r.HistoricalInvoiceId == h.Id &&
                                   r.ReversalId == null).Sum(r => r.Amount) }).ToListAsync(ct);
        var result = new List<RevolutInvoice>();
        foreach (var h in items)
        {
            using var json = JsonDocument.Parse(h.Data);
            if (!json.RootElement.GetProperty("currency").ValueEquals("GBP")) continue;
            var open = decimal.Parse(json.RootElement.GetProperty("total").GetString()!, CultureInfo.InvariantCulture) - h.Paid;
            if (open > 0) result.Add(new(h.Id, h.Number, h.Customer, h.Issued, open, false, true));
        }
        return result;
    }

    // Called under the installation lock after checking for an idempotent retry.
    internal async Task CheckBankAllocation(Guid id, CancellationToken ct, bool reviewing = false, bool splitting = false)
    {
        var bank = await RevolutTransactions.SingleAsync(t => t.Id == id, ct);
        if (!splitting && (await Payments.AnyAsync(p => p.RevolutTransactionId == id && p.ReversalId == null, ct) ||
            await StandaloneReceipts.AnyAsync(p => p.RevolutTransactionId == id && p.ReversalId == null, ct)))
            throw new RuleViolation("revolutAlreadyMatched", 409);
        if (!reviewing)
        {
            var kind = await CurrentDecisions.Where(d => d.Currency == "GBP" && d.BankId == bank.TransactionId)
                .Select(d => d.Kind).SingleOrDefaultAsync(ct);
            if (!RevolutStatements.CanMatch(bank, kind)) throw new RuleViolation("revolutReview", 409);
        }
        var start = new DateTimeOffset(bank.CompletedAt.UtcDateTime.Date);
        var end = start.AddDays(1);
        var others = RevolutTransactions.Where(t => t.CompletedAt >= start && t.CompletedAt < end &&
            (t.AmountGbp == bank.AmountGbp || (t.TotalGbp ?? t.AmountGbp - Math.Abs(t.FeeGbp)) == bank.AmountGbp ||
                t.AmountGbp == (bank.TotalGbp ?? bank.AmountGbp - Math.Abs(bank.FeeGbp))) && t.Id != id);
        if (bank.PdfIdentity != null)
        {
            if (await others.AnyAsync(t => t.PdfIdentity == null, ct)) throw new RuleViolation("pdfOverlap", 409);
        }
        else if (await others.AnyAsync(t => t.PdfIdentity != null &&
            (Payments.Any(p => p.RevolutTransactionId == t.Id && p.ReversalId == null) ||
             StandaloneReceipts.Any(p => p.RevolutTransactionId == t.Id && p.ReversalId == null)), ct))
            throw new RuleViolation("pdfOverlap", 409);
    }
}

public sealed partial class RevolutStatements
{
    public async Task<List<PdfCredit>> Credits(int year, CancellationToken ct)
    {
        if (year is < 2000 or > 2099) throw new RuleViolation("receiptYear");
        var owner = await directory.RequireObrtProfile(ct);
        var pending = await (from e in db.StatementEntries.AsNoTracking()
                             join a in db.Statements on e.ArchiveId equals a.Id
                             where e.Format == "pdf" && e.Currency == "GBP" && e.On.Year == year && e.Net > 0 &&
                                 a.Oib == owner.Oib && !db.RevolutTransactions.Any(t => t.PdfIdentity == e.Identity)
                             orderby e.On descending, e.Identity
                             select e).ToListAsync(ct);
        var start = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var imported = await db.RevolutTransactions.Where(t => t.PdfIdentity == null &&
            t.CompletedAt >= start && t.CompletedAt < start.AddYears(1))
            .Select(t => new { t.CompletedAt, t.AmountGbp, t.TotalGbp, t.FeeGbp }).ToListAsync(ct);
        var keys = imported.SelectMany(t => new[] { t.AmountGbp, t.TotalGbp ?? t.AmountGbp - Math.Abs(t.FeeGbp) }
            .Select(amount => (DateOnly.FromDateTime(t.CompletedAt.UtcDateTime), amount))).ToHashSet();
        var result = new List<PdfCredit>();
        foreach (var e in pending)
        {
            var line = JsonSerializer.Deserialize<StatementLine>(e.Data)!;
            if (line.Type is "MOA" or "MOR")
                result.Add(new(e.Identity, e.Account, e.On, e.Net, e.Balance, line.Description, line.Page,
                    keys.Contains((e.On, e.Net))));
        }
        return result;
    }

    public async Task<Guid> Promote(ConfirmPdfCredit input, string actor, CancellationToken ct)
    {
        if (!input.Confirmed) throw new RuleViolation("revolutConfirm");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var owner = await directory.RequireObrtProfile(ct);
        var item = await (from e in db.StatementEntries
                          join a in db.Statements on e.ArchiveId equals a.Id
                          where e.Identity == input.Identity && a.Oib == owner.Oib && e.Format == "pdf" &&
                              e.Currency == "GBP" && e.Net > 0
                          select new { e.On, e.Net, e.Data, a.Digest, e.Account }).SingleOrDefaultAsync(ct)
            ?? throw new RuleViolation("revolutReview", 409);
        var line = JsonSerializer.Deserialize<StatementLine>(item.Data)!;
        if (line.Type is not ("MOA" or "MOR")) throw new RuleViolation("revolutReview", 409);
        if (input.ReceivedOn < item.On || input.ReceivedOn > item.On.AddDays(1) || input.ReceivedOn > clock.Today)
            throw new RuleViolation("receivedOn");
        var existing = await db.RevolutTransactions.SingleOrDefaultAsync(t => t.PdfIdentity == input.Identity, ct);
        if (existing != null) return existing.ReceivedOn == input.ReceivedOn ? existing.Id : throw Conflict();
        await db.RequireOpenYear(input.ReceivedOn.Year, ct);
        // PDF provides only a UTC day. Midnight is a grouping key, not an observed completion time.
        var start = new DateTimeOffset(item.On.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var end = start.AddDays(1);
        if (await db.RevolutTransactions.AnyAsync(t => t.CompletedAt >= start && t.CompletedAt < end &&
            (t.AmountGbp == item.Net || (t.TotalGbp ?? t.AmountGbp - Math.Abs(t.FeeGbp)) == item.Net) &&
            (t.PdfIdentity == null ||
                db.StatementEntries.Any(e => e.Identity == t.PdfIdentity && e.Account != item.Account)), ct))
            throw new RuleViolation("pdfOverlap", 409);
        var id = Guid.CreateVersion7();
        db.RevolutTransactions.Add(new()
        {
            Id = id, PdfIdentity = input.Identity, TransactionId = "PDF-" + input.Identity,
            CompletedAt = start, ReceivedOn = input.ReceivedOn, Type = "TRANSFER",
            AmountGbp = item.Net, TotalGbp = item.Net, Description = line.Description,
            StatementSha256 = item.Digest, ImportedAt = clock.Now, ImportedBy = actor
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return id;
    }
}
