using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class ReceiptService(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock)
{
    public Task<PaymentView> Record(Guid invoiceId, PaymentInput input, CancellationToken ct) =>
        Record(invoiceId, input, null, ct);

    internal Task<PaymentView> RecordRevolut(Guid invoiceId, Guid transactionId, PaymentInput input, CancellationToken ct) =>
        Record(invoiceId, input, transactionId, ct);

    private async Task<PaymentView> Record(Guid invoiceId, PaymentInput input, Guid? revolutTransactionId, CancellationToken ct)
    {
        if (input.Id == Guid.Empty)
            throw new RuleViolation("paymentId");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        if ((await directory.GetTaxpayer(ct))?.Form == TaxpayerForm.Jdoo)
            throw new RuleViolation("companyBankMatch", 409);
        var invoice = await db.LockInvoice(invoiceId, ct) ?? throw new RuleViolation("invoiceNotFound", 404);
        if (revolutTransactionId is not null && invoice.Currency != "GBP")
            throw new RuleViolation("revolutInvoice", 409);
        var reference = Validation.Require(input.BankReference, 100, "bankReference");
        var exclusion = Exclusion(input.Treatment, input.ExclusionReason);
        var (rate, euroAmount, evidence) = ConvertReceipt(invoice.Currency, input.ReceivedOn, input.Amount,
            input.EuroPerUnit, input.RateDate, input.RateEvidence);
        var existing = revolutTransactionId is { } source
            ? await db.Payments.AsNoTracking().FirstOrDefaultAsync(row => row.RevolutTransactionId == source && row.ReversalId == null, ct)
            : await db.Payments.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Id, ct);
        if (existing is not null)
        {
            if (existing.InvoiceId != invoiceId || existing.BankReference != reference ||
                existing.RevolutTransactionId != revolutTransactionId ||
                existing.ReceivedOn != input.ReceivedOn || existing.Amount != input.Amount ||
                existing.EuroPerUnit != rate || existing.RateDate != input.RateDate || existing.RateEvidence != evidence ||
                existing.Treatment != input.Treatment || existing.ExclusionReason != exclusion)
                throw new RuleViolation(revolutTransactionId is null ? "paymentIdConflict" : "revolutAlreadyMatched", 409);
            await tx.CommitAsync(ct);
            return await Views(db, db.Payments.Where(row => row.Id == existing.Id)).SingleAsync(ct);
        }

        if (revolutTransactionId is { } bankId) await db.CheckBankAllocation(bankId, ct);
        if (invoice.Status != InvoiceStatus.Issued)
            throw new RuleViolation("paymentUnavailable", 409);
        await db.RequireOpenYear(input.ReceivedOn.Year, ct);
        if (input.ReceivedOn < invoice.IssueDate || input.ReceivedOn > clock.Today)
            throw new RuleViolation("receivedOn");
        if (await db.Payments.AnyAsync(row => row.BankReference == reference && row.ReversalId == null &&
                (row.InvoiceId == invoiceId || revolutTransactionId != null || row.RevolutTransactionId != null), ct))
            throw new RuleViolation("duplicateReference", 409);
        if (await db.StandaloneReceipts.AnyAsync(row => row.Id == input.Id, ct))
            throw new RuleViolation("paymentIdConflict", 409);
        if (await db.StandaloneReceipts.AnyAsync(row => row.Channel == ReceiptChannel.NonCash &&
                row.Reference == reference && row.ReversalId == null, ct))
            throw new RuleViolation("kprDuplicateReference", 409);
        if (input.Amount > invoice.Total - invoice.Paid - invoice.Adjusted)
            throw new RuleViolation("overpayment");

        AddPayment(db, invoice, new()
        {
            Id = input.Id, InvoiceId = invoiceId, BankReference = reference, ReceivedOn = input.ReceivedOn,
            Amount = input.Amount, EuroPerUnit = rate, EuroAmount = euroAmount, RateDate = input.RateDate,
            RateEvidence = evidence, Treatment = input.Treatment, ExclusionReason = exclusion, RecordedAt = clock.Now,
            RevolutTransactionId = revolutTransactionId
        });
        await db.SaveChangesAsync(ct);
        await new TurnoverMonitor(db, directory, this, clock).Observe(input.ReceivedOn.Year, "system", ct);
        await tx.CommitAsync(ct);
        return await Views(db, db.Payments.Where(row => row.Id == input.Id)).SingleAsync(ct);
    }

    public async Task<AnnualReceipts> Annual(int year, CancellationToken ct)
    {
        var (book, payments) = await ReadBook(year, ct);
        return new(year, book.TotalEur, book.ThresholdEur, payments);
    }

    public async Task SetThreshold(int year, ThresholdInput input, CancellationToken ct)
    {
        ValidateYear(year);
        if (input.ThresholdEur <= 0 || input.ThresholdEur > 1_000_000_000m || Money.Round(input.ThresholdEur) != input.ThresholdEur)
            throw new RuleViolation("thresholdAmount");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrt(ct);
        await db.RequireOpenYear(year, ct);
        var threshold = await db.Thresholds.SingleOrDefaultAsync(row => row.Year == year, ct);
        if (threshold is null)
            db.Thresholds.Add(new() { Year = year, ThresholdEur = input.ThresholdEur });
        else
            threshold.ThresholdEur = input.ThresholdEur;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<Dashboard> Dashboard(CancellationToken ct)
    {
        var balances = await db.Invoices
            .Where(invoice => invoice.Status == InvoiceStatus.Issued && invoice.Total > invoice.Paid + invoice.Adjusted)
            .GroupBy(invoice => invoice.Currency)
            .OrderBy(group => group.Key)
            .Select(group => new CurrencyBalance(group.Key, group.Sum(invoice => invoice.Total - invoice.Paid - invoice.Adjusted)))
            .ToListAsync(ct);
        var payments = await Views(db, db.Payments.Where(row => row.ReversalId == null), newestFirst: true).Take(5).ToListAsync(ct);
        return new(balances, payments);
    }

    internal static IQueryable<PaymentView> Views(CroLedgerDb db, IQueryable<PaymentRecord> payments, bool newestFirst = false)
    {
        var entries = from payment in payments
                      join invoice in db.Invoices on payment.InvoiceId equals invoice.Id
                      select new { payment, invoice };
        var ordered = newestFirst
            ? entries.OrderByDescending(row => row.payment.ReceivedOn).ThenByDescending(row => row.payment.RecordedAt)
            : entries.OrderBy(row => row.payment.ReceivedOn).ThenBy(row => row.payment.RecordedAt);
        return ordered.ThenBy(row => row.payment.Id).Select(row =>
            new PaymentView(row.payment.Id, row.invoice.Id, row.invoice.Number!, row.invoice.CustomerName, row.invoice.Currency,
                row.payment.Amount, row.payment.ReceivedOn, row.payment.EuroPerUnit, row.payment.EuroAmount, row.payment.RateDate,
                row.payment.RateEvidence, row.payment.Treatment, row.payment.ExclusionReason, row.payment.BankReference, row.payment.RecordedAt,
                row.payment.Reversal == null ? null : new ReceiptReversal(row.payment.Reversal.Id, row.payment.Reversal.Reference,
                    row.payment.Reversal.Reason, row.payment.Reversal.RecordedAt, row.payment.Reversal.RecordedBy)));
    }

    internal static void AddPayment(CroLedgerDb db, InvoiceRecord invoice, PaymentRecord payment)
    {
        db.Payments.Add(payment);
        invoice.Paid += payment.Amount;
        invoice.Version++;
        db.InvoiceEvents.Add(new()
        {
            InvoiceId = invoice.Id, Action = "paymentRecorded", Version = invoice.Version,
            OccurredAt = payment.RecordedAt, RelatedId = payment.Id
        });
    }

    internal static (decimal Rate, decimal EuroAmount, string? Evidence) ConvertReceipt(string currency, DateOnly receivedOn,
        decimal amount, decimal? euroPerUnit, DateOnly? rateDate, string? rateEvidence)
    {
        var evidence = Validation.Optional(rateEvidence, 250, "rateEvidence");
        var foreign = currency != "EUR";
        if (foreign && (euroPerUnit is null || rateDate is null || evidence is null))
            throw new RuleViolation("rateRequired");
        if (foreign && (rateDate > receivedOn || rateDate < new DateOnly(2000, 1, 1)))
            throw new RuleViolation("rateDate");
        if (!foreign && (euroPerUnit is not (null or 1m) || rateDate is not null || evidence is not null))
            throw new RuleViolation("euroRate");

        var rate = foreign ? euroPerUnit!.Value : 1m;
        return (rate, Money.ReceiptInEuro(amount, rate), evidence);
    }

    private static string? Exclusion(ReceiptTreatment treatment, string? reason) =>
        treatment == ReceiptTreatment.Excluded ? Validation.Require(reason, 250, "exclusionReason") : null;

    private static void ValidateYear(int year)
    {
        if (year is < 2000 or > 2099)
            throw new RuleViolation("receiptYear");
    }
}
