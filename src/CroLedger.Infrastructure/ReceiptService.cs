using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed class ReceiptService(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock)
{
    public async Task<PaymentView> Record(Guid invoiceId, PaymentInput input, CancellationToken ct)
    {
        if (input.Id == Guid.Empty)
            throw new RuleViolation("paymentId");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        if ((await directory.GetTaxpayer(ct))?.Form == TaxpayerForm.Jdoo)
            throw new RuleViolation("companyBankMatch", 409);
        var invoice = await db.LockInvoice(invoiceId, ct) ?? throw new RuleViolation("invoiceNotFound", 404);
        if (invoice.Status != InvoiceStatus.Issued)
            throw new RuleViolation("paymentUnavailable", 409);
        if (input.ReceivedOn < invoice.IssueDate || input.ReceivedOn > clock.Today)
            throw new RuleViolation("receivedOn");

        var reference = Validation.Require(input.BankReference, 100, "bankReference");
        var evidence = Validation.Optional(input.RateEvidence, 250, "rateEvidence");
        var exclusion = input.Treatment == ReceiptTreatment.Excluded
            ? Validation.Require(input.ExclusionReason, 250, "exclusionReason") : null;
        var foreign = invoice.Currency != "EUR";
        if (foreign && (input.EuroPerUnit is null || input.RateDate is null || evidence is null))
            throw new RuleViolation("rateRequired");
        if (foreign && (input.RateDate > input.ReceivedOn || input.RateDate < new DateOnly(2000, 1, 1)))
            throw new RuleViolation("rateDate");
        if (!foreign && (input.EuroPerUnit is not (null or 1m) || input.RateDate is not null || evidence is not null))
            throw new RuleViolation("euroRate");

        var rate = foreign ? input.EuroPerUnit!.Value : 1m;
        var euroAmount = Money.ReceiptInEuro(input.Amount, rate);
        var existing = await db.Payments.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Id, ct);
        if (existing is not null)
        {
            if (existing.InvoiceId != invoiceId || existing.BankReference != reference ||
                existing.ReceivedOn != input.ReceivedOn || existing.Amount != input.Amount ||
                existing.EuroPerUnit != rate || existing.RateDate != input.RateDate || existing.RateEvidence != evidence ||
                existing.Treatment != input.Treatment || existing.ExclusionReason != exclusion)
                throw new RuleViolation("paymentIdConflict", 409);
            await tx.CommitAsync(ct);
            return await Views(db, db.Payments.Where(row => row.Id == input.Id)).SingleAsync(ct);
        }

        if (await db.Payments.AnyAsync(row => row.InvoiceId == invoiceId && row.BankReference == reference, ct))
            throw new RuleViolation("duplicateReference", 409);
        if (input.Amount > invoice.Total - invoice.Paid)
            throw new RuleViolation("overpayment");

        AddPayment(db, invoice, new()
        {
            Id = input.Id, InvoiceId = invoiceId, BankReference = reference, ReceivedOn = input.ReceivedOn,
            Amount = input.Amount, EuroPerUnit = rate, EuroAmount = euroAmount, RateDate = input.RateDate,
            RateEvidence = evidence, Treatment = input.Treatment, ExclusionReason = exclusion, RecordedAt = clock.Now
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await Views(db, db.Payments.Where(row => row.Id == input.Id)).SingleAsync(ct);
    }

    public async Task<AnnualReceipts> Annual(int year, CancellationToken ct)
    {
        await directory.RequireObrt(ct);
        ValidateYear(year);
        var start = new DateOnly(year, 1, 1);
        var end = start.AddYears(1);
        var rows = await Views(db, db.Payments.Where(row => row.ReceivedOn >= start && row.ReceivedOn < end))
            .ToListAsync(ct);
        var threshold = await db.Thresholds.Where(row => row.Year == year)
            .Select(row => (decimal?)row.ThresholdEur).SingleOrDefaultAsync(ct);
        return new(year, rows.Where(row => row.Treatment == ReceiptTreatment.Turnover).Sum(row => row.EuroAmount), threshold, rows);
    }

    public async Task SetThreshold(int year, ThresholdInput input, CancellationToken ct)
    {
        ValidateYear(year);
        if (input.ThresholdEur <= 0 || input.ThresholdEur > 1_000_000_000m || Money.Round(input.ThresholdEur) != input.ThresholdEur)
            throw new RuleViolation("thresholdAmount");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrt(ct);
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
            .Where(invoice => invoice.Status == InvoiceStatus.Issued && invoice.Total > invoice.Paid)
            .GroupBy(invoice => invoice.Currency)
            .OrderBy(group => group.Key)
            .Select(group => new CurrencyBalance(group.Key, group.Sum(invoice => invoice.Total - invoice.Paid)))
            .ToListAsync(ct);
        var payments = await Views(db, db.Payments, newestFirst: true).Take(5).ToListAsync(ct);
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
                row.payment.RateEvidence, row.payment.Treatment, row.payment.ExclusionReason, row.payment.BankReference, row.payment.RecordedAt));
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

    private static void ValidateYear(int year)
    {
        if (year is < 2000 or > 2099)
            throw new RuleViolation("receiptYear");
    }
}
