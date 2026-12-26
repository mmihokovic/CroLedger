using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record BankShare(Guid ReceiptId, decimal AmountGbp, decimal EuroAmount, decimal Rate, DateOnly? RateDate,
    string? Evidence, string Reference, string Document);
public sealed record SplitPart(Guid Target, decimal Amount, bool Existing);
public sealed record SplitCommand(Guid Id, decimal Remaining, SplitPart[] Parts, decimal EuroPerUnit, DateOnly RateDate,
    string RateEvidence, bool Confirmed);
public sealed record SplitResult(Guid[] Receipts, decimal Remaining);
public sealed record SplitOptions(decimal Remaining, BankShare[] Applied, BankShare[] Manual, IReadOnlyList<RevolutInvoice> Invoices);

public sealed partial class CroLedgerDb
{
    internal async Task<Dictionary<Guid, BankShare[]>> BankShares(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var native = await (from p in Payments.AsNoTracking()
                            join i in Invoices on p.InvoiceId equals i.Id
                            where p.RevolutTransactionId.HasValue && ids.Contains(p.RevolutTransactionId.Value) && p.ReversalId == null
                            select new { Bank = p.RevolutTransactionId!.Value, Share = new BankShare(p.Id, p.Amount, p.EuroAmount,
                                p.EuroPerUnit, p.RateDate, p.RateEvidence, p.BankReference, i.Number!) }).ToListAsync(ct);
        var other = await StandaloneReceipts.AsNoTracking().Where(p => p.RevolutTransactionId.HasValue &&
            ids.Contains(p.RevolutTransactionId.Value) && p.ReversalId == null)
            .Select(p => new { Bank = p.RevolutTransactionId!.Value, Share = new BankShare(p.Id, p.Amount, p.EuroAmount,
                p.EuroPerUnit, p.RateDate, p.RateEvidence, p.Reference, p.DocumentNumber) }).ToListAsync(ct);
        return native.Concat(other).GroupBy(p => p.Bank)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Share).OrderBy(x => x.ReceiptId).ToArray());
    }

    internal async Task AttachBankShares(BankLine[] bank, CancellationToken ct)
    {
        var shares = await BankShares(bank.Select(b => b.Id).ToArray(), ct);
        for (var index = 0; index < bank.Length; index++)
        {
            var b = bank[index];
            if (!shares.TryGetValue(b.Id, out var parts)) continue;
            var rest = b.AmountGbp - parts.Sum(p => p.AmountGbp);
            // Preserve the serialized closing source of existing one-to-one payments.
            if (parts.Length == 1 && rest == 0) continue;
            bank[index] = b with { ReceiptId = rest == 0 ? parts[0].ReceiptId : null, Shares = parts, RemainingGbp = rest };
        }
    }
}

public sealed partial class RevolutStatements
{
    public async Task<SplitOptions> AllocationOptions(Guid id, CancellationToken ct)
    {
        var bank = await RequireTransaction(id, ct);
        var applied = (await db.BankShares([id], ct)).GetValueOrDefault(id) ?? [];
        var remaining = bank.AmountGbp - applied.Sum(s => s.AmountGbp);
        var manual = await (from p in db.Payments.AsNoTracking()
                            join i in db.Invoices on p.InvoiceId equals i.Id
                            where p.ReceivedOn == bank.ReceivedOn && p.Amount <= remaining && i.Currency == "GBP" &&
                                p.ReversalId == null && p.RevolutTransactionId == null && p.Treatment == ReceiptTreatment.Turnover
                            select new BankShare(p.Id, p.Amount, p.EuroAmount, p.EuroPerUnit, p.RateDate,
                                p.RateEvidence, p.BankReference, i.Number!)).ToListAsync(ct);
        manual.AddRange(await db.StandaloneReceipts.AsNoTracking().Where(p => p.ReceivedOn == bank.ReceivedOn &&
                p.Amount <= remaining && p.Currency == "GBP" && p.Channel == ReceiptChannel.NonCash &&
                p.ReversalId == null && p.RevolutTransactionId == null && p.Treatment == ReceiptTreatment.Turnover &&
                !db.FiscalEvidence.Any(e => e.ReceiptId == p.Id && !e.Failed))
            .Select(p => new BankShare(p.Id, p.Amount, p.EuroAmount, p.EuroPerUnit, p.RateDate,
                p.RateEvidence, p.Reference, p.DocumentNumber)).ToListAsync(ct));
        return new(remaining, applied, manual.OrderByDescending(m => m.AmountGbp == remaining).ThenBy(m => m.ReceiptId).ToArray(),
            remaining > 0 ? await Invoices(id, ct, true) : []);
    }

    public async Task<SplitResult> Allocate(Guid id, SplitCommand input, string actor, CancellationToken ct)
    {
        static RuleViolation Invalid() => new("splitInvalid", 409);
        if (!input.Confirmed || input.Id == Guid.Empty || input.Parts is not { Length: > 0 and <= 100 } ||
            input.Parts.Any(p => p == null || p.Amount <= 0 || p.Amount > 100_000_000_000_000m || decimal.Round(p.Amount, 2) != p.Amount) ||
            input.Parts.DistinctBy(p => p.Target).Count() != input.Parts.Length) throw Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        var json = JsonSerializer.Serialize(input);
        var prior = await db.AllocationRequests.SingleOrDefaultAsync(r => r.Id == input.Id, ct);
        if (prior != null)
            return prior.BankId == id && prior.Command == json ? BusinessDirectory.FromJson<SplitResult>(prior.Result) : throw Invalid();
        var bank = await RequireTransaction(id, ct);
        await db.RequireOpenYear(bank.ReceivedOn.Year, ct);
        await db.CheckBankAllocation(id, ct, splitting: true);
        var options = await AllocationOptions(id, ct);
        var remaining = options.Remaining - input.Parts.Sum(p => p.Amount);
        if (options.Remaining != input.Remaining || remaining < 0) throw Invalid();
        var (rate, fullEur, evidence) = ReceiptService.ConvertReceipt("GBP", bank.ReceivedOn, bank.AmountGbp,
            input.EuroPerUnit, input.RateDate, input.RateEvidence);
        if (options.Applied.Any(a => a.Rate != rate || a.RateDate != input.RateDate)) throw Invalid();
        var ids = new List<Guid>();
        var allocated = bank.AmountGbp - options.Remaining;
        var euro = options.Applied.Sum(a => a.EuroAmount);
        foreach (var part in input.Parts.Where(p => p.Existing))
        {
            var item = options.Manual.SingleOrDefault(m => m.ReceiptId == part.Target) ?? throw Invalid();
            if (part.Amount != item.AmountGbp || item.Rate != rate || item.RateDate != input.RateDate) throw Invalid();
            var payment = await db.Payments.SingleOrDefaultAsync(p => p.Id == part.Target, ct);
            if (payment != null) payment.RevolutTransactionId = bank.Id;
            else (await db.StandaloneReceipts.SingleAsync(p => p.Id == part.Target, ct)).RevolutTransactionId = bank.Id;
            allocated += item.AmountGbp;
            euro += item.EuroAmount;
            ids.Add(part.Target);
        }
        var reference = bank.TransactionId;
        if (await db.Payments.AnyAsync(p => p.BankReference == reference && p.ReversalId == null &&
            p.RevolutTransactionId != id && !ids.Contains(p.Id), ct) ||
            await db.StandaloneReceipts.AnyAsync(p => p.Reference == reference && p.Channel == ReceiptChannel.NonCash &&
                p.ReversalId == null && p.RevolutTransactionId != id && !ids.Contains(p.Id), ct)) throw Invalid();

        foreach (var part in input.Parts.Where(p => !p.Existing).OrderBy(p => p.Target))
        {
            var target = options.Invoices.SingleOrDefault(t => t.Id == part.Target) ?? throw Invalid();
            if (target.OutstandingGbp < part.Amount) throw Invalid();
            allocated += part.Amount;
            var next = Money.ReceiptInEuro(allocated, rate);
            var eur = next - euro;
            if (eur <= 0 || Math.Abs(eur - Money.ReceiptInEuro(part.Amount, rate)) > 0.01m) throw Invalid();
            euro = next;
            var receipt = Guid.CreateVersion7();
            var partReference = $"SPLIT-{receipt:N}";
            if (target.Historical)
            {
                db.StandaloneReceipts.Add(new()
                {
                    Id = receipt, HistoricalInvoiceId = target.Id, RevolutTransactionId = id,
                    ReceivedOn = bank.ReceivedOn, Channel = ReceiptChannel.NonCash, Amount = part.Amount, Currency = "GBP",
                    EuroPerUnit = rate, EuroAmount = eur, RateDate = input.RateDate, RateEvidence = evidence,
                    DocumentNumber = Validation.Require(target.Number, 100, "kprDocument"),
                    Description = Validation.Require(target.Customer, 250, "kprDescription"), Reference = partReference,
                    Treatment = ReceiptTreatment.Turnover, RecordedAt = clock.Now, RecordedBy = actor
                });
            }
            else
            {
                var invoice = await db.LockInvoice(target.Id, ct) ?? throw Invalid();
                if (invoice.Status != InvoiceStatus.Issued || invoice.Currency != "GBP" ||
                    invoice.Total - invoice.Paid - invoice.Adjusted < part.Amount || invoice.IssueDate > bank.ReceivedOn) throw Invalid();
                ReceiptService.AddPayment(db, invoice, new()
                {
                    Id = receipt, InvoiceId = target.Id, RevolutTransactionId = id, ReceivedOn = bank.ReceivedOn,
                    Amount = part.Amount, EuroPerUnit = rate, EuroAmount = eur, RateDate = input.RateDate,
                    RateEvidence = evidence, Treatment = ReceiptTreatment.Turnover, BankReference = partReference, RecordedAt = clock.Now
                });
            }
            ids.Add(receipt);
        }
        if (remaining == 0 && euro != fullEur || remaining > 0 && (euro >= fullEur ||
            Math.Abs(fullEur - euro - Money.ReceiptInEuro(remaining, rate)) > 0.01m)) throw Invalid();
        var result = new SplitResult(ids.ToArray(), remaining);
        db.AllocationRequests.Add(new() { Id = input.Id, BankId = id, Actor = actor, SavedAt = clock.Now,
            Command = json, Result = JsonSerializer.Serialize(result) });
        await db.SaveChangesAsync(ct);
        await new TurnoverMonitor(db, directory, receipts, clock).Observe(bank.ReceivedOn.Year, actor, ct);
        await tx.CommitAsync(ct);
        return result;
    }
}
