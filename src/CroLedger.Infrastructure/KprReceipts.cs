using System.Data;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class ReceiptService
{
    public async Task<KprYear> Kpr(int year, CancellationToken ct)
    {
        await using var snapshot = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct)
            : null;
        var book = await AllReceipts(year, ct);
        var cutoff = await db.Conversions.AsNoTracking().Where(c => c.Year == year)
            .Select(c => (DateOnly?)c.BooksFrom).SingleOrDefaultAsync(ct);
        if (cutoff == null && await db.Conversions.AnyAsync(c => c.Year < year, ct))
        {
            var profile = await directory.TradeFor(year, ct);
            if (profile.Periods.Any(p => p.Active && p.Regime == TradeRegime.Income) &&
                !profile.Periods.Any(p => p.Flat)) cutoff = new DateOnly(year, 1, 1);
        }
        if (cutoff == null) return book;
        var days = book.Days.Where(d => d.Date < cutoff).ToArray();
        return new(year, days.Sum(d => d.CashEur), days.Sum(d => d.NonCashEur), book.ThresholdEur,
            days, book.Entries.Where(r => r.ReceivedOn < cutoff).ToArray());
    }

    internal async Task<KprYear> AllReceipts(int year, CancellationToken ct) => (await ReadBook(year, ct)).Book;

    public Task<KprEntry> RecordStandalone(StandaloneReceiptInput input, string actor, CancellationToken ct) =>
        RecordStandalone(input, actor, null, null, ct);

    internal async Task<KprEntry> RecordStandalone(StandaloneReceiptInput input, string actor,
        Guid? historicalId, Guid? transactionId, CancellationToken ct)
    {
        if (input.Id == Guid.Empty)
            throw new RuleViolation("paymentId");
        if (input.ReceivedOn < new DateOnly(2000, 1, 1) || input.ReceivedOn > clock.Today)
            throw new RuleViolation("receivedOn");
        if (!Enum.IsDefined(input.Channel))
            throw new RuleViolation("kprChannel");

        var currency = Validation.Currency(input.Currency);
        var document = Validation.Require(input.DocumentNumber, 100, "kprDocument");
        var description = Validation.Require(input.Description, 250, "kprDescription");
        var reference = Validation.Require(input.Reference, 100, "kprReference");
        var exclusion = Exclusion(input.Treatment, input.ExclusionReason);
        var (rate, euroAmount, evidence) = ConvertReceipt(currency, input.ReceivedOn, input.Amount,
            input.EuroPerUnit, input.RateDate, input.RateEvidence);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await RequireKprTaxpayer(ct);
        if (transactionId is { } source)
        {
            var linked = await db.StandaloneReceipts.AsNoTracking()
                .FirstOrDefaultAsync(r => r.RevolutTransactionId == source && r.ReversalId == null, ct);
            if (linked != null)
            {
                if (linked.Amount != input.Amount || linked.HistoricalInvoiceId != historicalId || linked.EuroPerUnit != rate ||
                    linked.RateDate != input.RateDate || linked.RateEvidence != evidence)
                    throw new RuleViolation("revolutAlreadyMatched", 409);
                return await StandaloneViews(db.StandaloneReceipts.Where(r => r.Id == linked.Id)).SingleAsync(ct);
            }
            await db.CheckBankAllocation(source, ct);
            var open = await db.OpenGbpHistory(input.ReceivedOn, ct);
            if (!open.Any(h => h.Id == historicalId && h.OutstandingGbp >= input.Amount))
                throw new RuleViolation("revolutInvoice", 409);
        }
        var existing = await StandaloneViews(db.StandaloneReceipts.Where(row => row.Id == input.Id)).SingleOrDefaultAsync(ct);
        if (existing is not null)
        {
            if (existing.ReceivedOn != input.ReceivedOn || existing.Channel != input.Channel ||
                existing.Currency != currency || existing.Amount != input.Amount || existing.EuroPerUnit != rate ||
                existing.RateDate != input.RateDate || existing.RateEvidence != evidence ||
                existing.DocumentNumber != document || existing.Description != description || existing.Reference != reference ||
                existing.Treatment != input.Treatment || existing.ExclusionReason != exclusion)
                throw new RuleViolation("paymentIdConflict", 409);
            return existing;
        }

        if (await db.Payments.AnyAsync(row => row.Id == input.Id, ct))
            throw new RuleViolation("paymentIdConflict", 409);
        if (await db.StandaloneReceipts.AnyAsync(row => row.Channel == input.Channel && row.Reference == reference &&
                row.ReversalId == null, ct) ||
            (input.Channel == ReceiptChannel.NonCash &&
                await db.Payments.AnyAsync(row => row.BankReference == reference && row.ReversalId == null, ct)))
            throw new RuleViolation("kprDuplicateReference", 409);

        await db.RequireOpenYear(input.ReceivedOn.Year, ct);
        db.StandaloneReceipts.Add(new()
        {
            HistoricalInvoiceId = historicalId, RevolutTransactionId = transactionId,
            Id = input.Id, ReceivedOn = input.ReceivedOn, Channel = input.Channel, Currency = currency, Amount = input.Amount,
            EuroPerUnit = rate, EuroAmount = euroAmount, RateDate = input.RateDate, RateEvidence = evidence,
            DocumentNumber = document, Description = description, Reference = reference, Treatment = input.Treatment,
            ExclusionReason = exclusion, RecordedAt = clock.Now, RecordedBy = actor
        });
        await db.SaveChangesAsync(ct);
        await new TurnoverMonitor(db, directory, this, clock).Observe(input.ReceivedOn.Year, actor, ct);
        await tx.CommitAsync(ct);
        return await StandaloneViews(db.StandaloneReceipts.Where(row => row.Id == input.Id)).SingleAsync(ct);
    }

    public async Task Reverse(Guid? invoiceId, Guid receiptId, ReceiptReversalInput input, string actor, CancellationToken ct)
    {
        if (input.Id == Guid.Empty)
            throw new RuleViolation("paymentId");
        var reference = Validation.Require(input.Reference, 100, "kprCorrectionReference");
        var reason = Validation.Require(input.Reason, 250, "kprCorrectionReason");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await RequireKprTaxpayer(ct);
        int affectedYear;
        if (invoiceId is { } source)
        {
            var invoice = await db.LockInvoice(source, ct) ?? throw new RuleViolation("invoiceNotFound", 404);
            var payment = await db.Payments.Include(row => row.Reversal)
                .SingleOrDefaultAsync(row => row.InvoiceId == source && row.Id == receiptId, ct)
                ?? throw new RuleViolation("kprReceiptNotFound", 404);
            var reversal = await CreateReversal(payment.Reversal, input.Id, reference, reason, actor, ct);
            if (reversal is null)
                return;
            if (invoice.Status != InvoiceStatus.Issued || invoice.Paid < payment.Amount)
                throw new RuleViolation("paymentUnavailable", 409);

            await db.RequireOpenYear(payment.ReceivedOn.Year, ct);
            affectedYear = payment.ReceivedOn.Year;
            if (await db.ActiveAdjustments.AnyAsync(a => a.InvoiceId == source && a.Kind == "refund", ct))
                throw new RuleViolation("adjustmentLinked", 409);
            payment.Reversal = reversal;
            invoice.Paid -= payment.Amount;
            invoice.Version++;
            db.InvoiceEvents.Add(new()
            {
                InvoiceId = source, Action = "paymentReversed", Version = invoice.Version,
                OccurredAt = reversal.RecordedAt, RelatedId = reversal.Id
            });
        }
        else
        {
            var receipt = await db.StandaloneReceipts.Include(row => row.Reversal).SingleOrDefaultAsync(row => row.Id == receiptId, ct)
                ?? throw new RuleViolation("kprReceiptNotFound", 404);
            var reversal = await CreateReversal(receipt.Reversal, input.Id, reference, reason, actor, ct);
            if (reversal is null)
                return;
            if (await db.ActiveAdjustments.AnyAsync(a => a.ReceiptId == receiptId, ct))
                throw new RuleViolation("adjustmentLinked", 409);
            if (await db.FiscalEvidence.AnyAsync(e => e.ReceiptId == receiptId && !e.Failed, ct))
                throw new RuleViolation("reportedReceipt", 409);
            await db.RequireOpenYear(receipt.ReceivedOn.Year, ct);
            affectedYear = receipt.ReceivedOn.Year;
            receipt.Reversal = reversal;
        }

        await db.SaveChangesAsync(ct);
        await new TurnoverMonitor(db, directory, this, clock).Observe(affectedYear, actor, ct);
        await tx.CommitAsync(ct);
    }

    private async Task<(KprYear Book, IReadOnlyList<PaymentView> Payments)> ReadBook(int year, CancellationToken ct)
    {
        ValidateYear(year);
        await using var snapshot = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct)
            : null;
        await directory.RequireObrt(ct);
        var start = new DateOnly(year, 1, 1);
        var end = start.AddYears(1);
        var payments = await Views(db, db.Payments.Where(row => row.ReceivedOn >= start && row.ReceivedOn < end))
            .ToListAsync(ct);
        var standalone = await StandaloneViews(db.StandaloneReceipts.Where(row => row.ReceivedOn >= start && row.ReceivedOn < end))
            .ToListAsync(ct);
        var threshold = await db.Thresholds.Where(row => row.Year == year)
            .Select(row => (decimal?)row.ThresholdEur).SingleOrDefaultAsync(ct);
        if (snapshot is not null)
            await snapshot.CommitAsync(ct);

        var entries = payments.Select(payment => new KprEntry(payment.Id, payment.InvoiceId, payment.ReceivedOn,
                ReceiptChannel.NonCash, payment.InvoiceNumber, payment.CustomerName, payment.BankReference, payment.Currency,
                payment.Amount, payment.EuroPerUnit, payment.EuroAmount, payment.RateDate, payment.RateEvidence,
                payment.Treatment, payment.ExclusionReason, payment.RecordedAt, payment.Reversal))
            .Concat(standalone).OrderBy(row => row.ReceivedOn).ThenBy(row => row.RecordedAt)
            .ThenBy(row => row.Id).ToArray();
        var days = entries.Where(row => row.Treatment == ReceiptTreatment.Turnover)
            .GroupBy(row => row.ReceivedOn)
            .Select(day => new KprDay(day.Key,
                day.Where(row => row.Included && row.Channel == ReceiptChannel.Cash).Sum(row => row.EuroAmount),
                day.Where(row => row.Included && row.Channel == ReceiptChannel.NonCash).Sum(row => row.EuroAmount)))
            .ToArray();
        return (new(year, days.Sum(day => day.CashEur), days.Sum(day => day.NonCashEur), threshold, days, entries), payments);
    }

    private static IQueryable<KprEntry> StandaloneViews(IQueryable<StandaloneReceipt> rows) =>
        rows.Select(row => new KprEntry(row.Id, null, row.ReceivedOn, row.Channel, row.DocumentNumber,
            row.Description, row.Reference, row.Currency, row.Amount, row.EuroPerUnit, row.EuroAmount,
            row.RateDate, row.RateEvidence, row.Treatment, row.ExclusionReason, row.RecordedAt,
            row.Reversal == null ? null : new ReceiptReversal(row.Reversal.Id, row.Reversal.Reference, row.Reversal.Reason,
                row.Reversal.RecordedAt, row.Reversal.RecordedBy), row.RecordedBy));

    private async Task<ReceiptReversalRecord?> CreateReversal(ReceiptReversalRecord? prior, Guid id, string reference,
        string reason, string actor, CancellationToken ct)
    {
        if (prior is not null)
        {
            if (prior.Id == id && prior.Reference == reference && prior.Reason == reason)
                return null;
            throw new RuleViolation("kprAlreadyCorrected", 409);
        }
        if (await db.ReceiptReversals.AnyAsync(row => row.Id == id, ct))
            throw new RuleViolation("paymentIdConflict", 409);

        return new() { Id = id, Reference = reference, Reason = reason, RecordedAt = clock.Now, RecordedBy = actor };
    }

    private async Task RequireKprTaxpayer(CancellationToken ct)
    {
        var taxpayer = await directory.GetTaxpayer(ct) ?? throw new RuleViolation("profileRequired", 409);
        if (taxpayer.Form != TaxpayerForm.Obrt)
            throw new RuleViolation("obrtOnly", 409);
    }
}
