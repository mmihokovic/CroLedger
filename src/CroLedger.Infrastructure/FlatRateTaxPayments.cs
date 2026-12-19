using System.Data;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class FlatRateTaxPayments(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock)
{
    public async Task<PosdSettlementYear> GetAnnual(int year, CancellationToken ct)
    {
        FlatRateTax.ValidateYear(year);
        await directory.RequireObrt(ct);
        await using var tx = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct) : null;
        var filings = await FlatRateTaxReports.FiledForYear(db, year, ct);
        if (filings.Count == 0)
            return new(year, [], null, []);

        var reviews = filings.Count > 1 ? await FilingReviews(year).ToListAsync(ct) : [];
        var records = await db.TaxPayments.AsNoTracking().Where(row => row.Year == year && row.PosdReportId != null)
            .OrderByDescending(row => row.PaidOn).ThenByDescending(row => row.RecordedAt).ThenBy(row => row.Id).ToListAsync(ct);
        var byReport = records.ToLookup(row => row.PosdReportId);
        var confirmations = await db.PosdCreditConfirmations.AsNoTracking().Where(row => row.Year == year)
            .OrderByDescending(row => row.Version).ToListAsync(ct);
        var confirmationsByReport = confirmations.ToLookup(row => row.PosdReportId);
        var settlements = filings.Select(report =>
        {
            var postings = byReport[report.Id];
            var entries = postings.Where(row => row.CreditMovementKind is null).Select(View).ToArray();
            var paid = entries.Where(entry => entry.Correction is null).Sum(entry => entry.AmountEur);
            var due = report.Preview.Amounts.ToPayEur;
            decimal? outstanding = paid > 0m ? Math.Max(0m, due - paid) : null;
            var credit = CreditBalance(confirmationsByReport[report.Id], postings);
            return new PosdSettlement(report.Id, report.Filing!.FiledOn, report.Filing.Reference, due, paid, outstanding, entries,
                report.Preview.Amounts.OverpaidEur, credit);
        }).ToArray();
        if (tx is not null) await tx.CommitAsync(ct);
        var active = ActiveFilingReview(filings, reviews.FirstOrDefault());
        return new(year, settlements, active is null ? null : FilingReview(active), reviews.Select(FilingReview).ToArray());
    }

    public Task<FlatRateTaxPayment> RecordAnnual(int year, Guid reportId, FlatRateTaxPaymentInput input,
        string actor, CancellationToken ct)
    {
        FlatRateTax.ValidateYear(year);
        return Record(year, null, reportId, input, actor, ct);
    }

    public Task<FlatRateTaxPayment> CorrectAnnual(int year, Guid reportId, Guid paymentId,
        FlatRateTaxPaymentCorrectionInput input, string actor, CancellationToken ct)
    {
        FlatRateTax.ValidateYear(year);
        return Correct(year, null, reportId, paymentId, input, actor, ct);
    }

    internal async Task<FlatRateTaxPayment> Record(int year, int? quarter, Guid? reportId, FlatRateTaxPaymentInput input,
        string actor, CancellationToken ct)
    {
        if (input.Id == Guid.Empty)
            throw new RuleViolation("advancePayment");
        if (input.PaidOn == default || input.PaidOn > clock.Today)
            throw new RuleViolation("advancePaidOn");
        if (input.AmountEur <= 0m || !DoubleEntry.IsMoney(input.AmountEur))
            throw new RuleViolation("advanceAmount");
        var pkkReference = Validation.Require(input.PkkReference, 250, "advancePkkReference");
        var bankReference = Validation.Optional(input.BankReference, 250, "advanceBankReference");
        var referenceKey = pkkReference.ToUpperInvariant();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        if (quarter is { } q) await directory.RequireQuarter(year, q, ct);
        var existing = await db.TaxPayments.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Id, ct);
        if (existing is not null)
        {
            if (existing.Year != year || existing.Quarter != quarter || existing.PosdReportId != reportId ||
                existing.CreditMovementKind is not null || existing.PaidOn != input.PaidOn || existing.AmountEur != input.AmountEur ||
                existing.PkkReference != pkkReference || existing.BankReference != bankReference)
                throw new RuleViolation("advanceIdConflict", 409);
            return View(existing);
        }

        if (reportId is { } target)
        {
            var filed = await RequireApplicableFiling(year, target, "posdSettlementUnavailable", ct);
            if (filed.Preview.Amounts.ToPayEur <= 0m)
                throw new RuleViolation("posdSettlementUnavailable", 409);
        }
        await RequireUnusedReference(referenceKey, ct);

        var record = new FlatRateTaxPaymentRecord
        {
            Id = input.Id, Year = year, Quarter = quarter, PosdReportId = reportId, PaidOn = input.PaidOn,
            AmountEur = input.AmountEur, PkkReference = pkkReference, PkkReferenceKey = referenceKey,
            BankReference = bankReference, RecordedAt = clock.Now, RecordedBy = actor
        };
        db.TaxPayments.Add(record);
        await db.RequireOpenYear(year, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(record);
    }

    internal async Task<FlatRateTaxPayment> Correct(int year, int? quarter, Guid? reportId, Guid paymentId,
        FlatRateTaxPaymentCorrectionInput input, string actor, CancellationToken ct)
    {
        var missing = reportId is null ? "advancePaymentNotFound" : "posdSettlementPaymentNotFound";
        return View(await CorrectPosting(year, quarter, reportId, paymentId, creditMovement: false, missing, input, actor, ct));
    }

    private async Task<FlatRateTaxPaymentRecord> CorrectPosting(int year, int? quarter, Guid? reportId, Guid id,
        bool creditMovement, string missing, FlatRateTaxPaymentCorrectionInput input, string actor, CancellationToken ct)
    {
        if (input.Id == Guid.Empty)
            throw new RuleViolation("advancePayment");
        var reason = Validation.Require(input.Reason, 250, "advanceCorrectionReason");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        var record = await db.TaxPayments.SingleOrDefaultAsync(row =>
            row.Year == year && row.Quarter == quarter && row.PosdReportId == reportId && row.Id == id &&
            (row.CreditMovementKind != null) == creditMovement, ct)
            ?? throw new RuleViolation(missing, 404);
        if (record.CorrectionJson is not null)
        {
            var previous = BusinessDirectory.FromJson<FlatRateTaxPaymentCorrection>(record.CorrectionJson);
            if (previous.Id != input.Id || previous.Reason != reason)
                throw new RuleViolation("advanceAlreadyCorrected", 409);
            return record;
        }

        record.CorrectionJson = JsonSerializer.Serialize(new FlatRateTaxPaymentCorrection(input.Id, reason, clock.Now, actor));
        await db.RequireOpenYear(year, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return record;
    }

    private async Task RequireUnusedReference(string referenceKey, CancellationToken ct)
    {
        if (await db.TaxPayments.AnyAsync(row => row.PkkReferenceKey == referenceKey && row.CorrectionJson == null, ct))
            throw new RuleViolation("advanceDuplicatePkk", 409);
    }

    internal static FlatRateTaxPayment View(FlatRateTaxPaymentRecord row) =>
        new(row.Id, row.PaidOn, row.AmountEur, row.PkkReference, row.BankReference, row.RecordedAt, row.RecordedBy, Correction(row));

    private static FlatRateTaxPaymentCorrection? Correction(FlatRateTaxPaymentRecord row) =>
        row.CorrectionJson is null ? null : BusinessDirectory.FromJson<FlatRateTaxPaymentCorrection>(row.CorrectionJson);
}
