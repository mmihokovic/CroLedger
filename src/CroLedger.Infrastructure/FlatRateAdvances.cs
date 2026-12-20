using System.Security.Cryptography;
using System.Text;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed class FlatRateAdvances(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock, FlatRateTaxPayments payments)
{
    public async Task<FlatRateAdvanceYear> GetYear(int year, CancellationToken ct)
    {
        ValidateYear(year);
        await directory.RequireObrt(ct);
        var assessments = await db.AdvanceAssessments.AsNoTracking().Where(row => row.Year == year)
            .OrderByDescending(row => row.Version).ToListAsync(ct);
        var records = await db.TaxPayments.AsNoTracking().Where(row => row.Year == year && row.Quarter != null)
            .OrderByDescending(row => row.PaidOn).ThenByDescending(row => row.RecordedAt).ThenBy(row => row.Id).ToListAsync(ct);
        var assessmentsByQuarter = assessments.ToLookup(row => row.Quarter);
        var paymentsByQuarter = records.ToLookup(row => row.Quarter);
        var today = clock.Today;
        var quarters = Enumerable.Range(1, 4).Select(quarter =>
        {
            var versions = assessmentsByQuarter[quarter].Select(Assessment).ToArray();
            var entries = paymentsByQuarter[quarter].Select(FlatRateTaxPayments.View).ToArray();
            var current = versions.FirstOrDefault();
            var paid = entries.Where(row => row.Correction is null).Sum(row => row.AmountEur);
            var balance = current?.AmountEur - paid;
            var quarterEnd = new DateOnly(year, quarter * 3, DateTime.DaysInMonth(year, quarter * 3));
            return new FlatRateAdvanceQuarter(quarter, quarterEnd, versions, entries, paid, balance,
                current is not null && balance > 0m && current.DueOn < today);
        }).ToArray();
        var profile = await directory.TradeFor(year, ct);
        return new(year, quarters.Where(q => profile.AllowsQuarter(q.Number) || q.Assessments.Count > 0 ||
            q.Payments.Count > 0).ToArray(), quarters.Sum(row => row.PaidEur));
    }

    public async Task<AdvanceAssessment> RecordAssessment(int year, int quarter, AdvanceAssessmentInput input,
        string actor, CancellationToken ct)
    {
        ValidateQuarter(year, quarter);
        if (input.Id == Guid.Empty || input.ExpectedVersion < 0 || input.DueOn == default)
            throw new RuleViolation("advanceAssessment");
        if (input.AmountEur < 0m || !DoubleEntry.IsMoney(input.AmountEur))
            throw new RuleViolation("advanceAmount");
        var evidence = Validation.Require(input.Evidence, 250, "advanceAssessmentEvidence");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        await directory.RequireQuarter(year, quarter, ct);
        var existing = await db.AdvanceAssessments.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Id, ct);
        if (existing is not null)
        {
            if (existing.Year != year || existing.Quarter != quarter || existing.Version - 1 != input.ExpectedVersion ||
                existing.DueOn != input.DueOn || existing.AmountEur != input.AmountEur || existing.Evidence != evidence)
                throw new RuleViolation("advanceIdConflict", 409);
            return Assessment(existing);
        }

        var latest = await db.AdvanceAssessments.Where(row => row.Year == year && row.Quarter == quarter)
            .MaxAsync(row => (int?)row.Version, ct) ?? 0;
        if (latest != input.ExpectedVersion)
            throw new RuleViolation("advanceAssessmentChanged", 409);

        var record = new AdvanceAssessmentRecord
        {
            Id = input.Id, Year = year, Quarter = quarter, Version = latest + 1, DueOn = input.DueOn,
            AmountEur = input.AmountEur, Evidence = evidence, RecordedAt = clock.Now, RecordedBy = actor
        };
        db.AdvanceAssessments.Add(record);
        await db.RequireOpenYear(year, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Assessment(record);
    }

    public Task<FlatRateTaxPayment> RecordPayment(int year, int quarter, FlatRateTaxPaymentInput input,
        string actor, CancellationToken ct)
    {
        ValidateQuarter(year, quarter);
        return payments.Record(year, quarter, null, input, actor, ct);
    }

    public Task<FlatRateTaxPayment> CorrectPayment(int year, int quarter, Guid paymentId,
        FlatRateTaxPaymentCorrectionInput input, string actor, CancellationToken ct)
    {
        ValidateQuarter(year, quarter);
        return payments.Correct(year, quarter, null, paymentId, input, actor, ct);
    }

    internal async Task<AdvancePaymentTotal?> Paid(int year, CancellationToken ct)
    {
        var entries = await db.TaxPayments.AsNoTracking()
            .Where(row => row.Year == year && row.Quarter != null && row.CorrectionJson == null)
            .Select(row => new { row.Id, row.AmountEur }).ToListAsync(ct);
        if (entries.Count == 0)
            return null;
        var ids = entries.Select(row => row.Id).Order().ToArray();
        var version = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", ids))));
        return new(entries.Sum(row => row.AmountEur), version, ids);
    }

    private static void ValidateYear(int year)
    {
        if (year is < FlatRateTax.FirstYear or > 2027)
            throw new RuleViolation("advanceYear");
    }

    private static void ValidateQuarter(int year, int quarter)
    {
        ValidateYear(year);
        if (quarter is < 1 or > 4)
            throw new RuleViolation("advanceQuarterInvalid");
    }

    private static AdvanceAssessment Assessment(AdvanceAssessmentRecord row) =>
        new(row.Id, row.Version, row.DueOn, row.AmountEur, row.Evidence, row.RecordedAt, row.RecordedBy);
}
