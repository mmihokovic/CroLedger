using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed class FlatRateTaxCalendar(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock,
    FlatRateAdvances advances, FlatRateContributions contributions, FlatRateTaxPayments payments)
{
    public async Task<TaxCalendarYear> GetYear(int year, CancellationToken ct)
    {
        ValidateYear(year);
        var today = clock.Today;
        var advanceYear = await advances.GetYear(year, ct);
        var contributionYear = await contributions.GetYear(year, ct);
        var deadlines = await db.PosdDeadlines.AsNoTracking().Where(row => row.Year == year)
            .OrderByDescending(row => row.Version)
            .Select(row => new PosdDeadlineConfirmation(row.Id, row.Version, row.DueOn, row.Evidence, row.RecordedAt, row.RecordedBy))
            .ToListAsync(ct);
        var hasPosdWorkflow = year is >= FlatRateTax.FirstYear and <= FlatRateTax.LastExportYear;
        var annual = hasPosdWorkflow ? await payments.GetAnnual(year, ct) : null;
        var filings = annual?.Filings ?? [];
        var filed = filings.SingleOrDefault(report => report.ReportId == annual?.ApplicableReportId);

        var profile = contributionYear.Profile;
        var entries = advanceYear.Quarters
            .Select(row => Advance(row, today)).ToList();
        foreach (var plan in contributionYear.Expected.Where(p => !p.Recorded))
        {
            entries.Add(new(plan.Month is null ? TaxCalendarKind.AnnualContribution : TaxCalendarKind.MonthlyContribution,
                plan.Month, null, null, TaxCalendarStatus.ToConfirm));
        }
        entries.AddRange(contributionYear.Periods.DistinctBy(row => row.Facts.Calculation.Month)
            .Select(row => Contribution(row, today)));
        if (profile.HasFlatRate || filings.Count > 0 || deadlines.Count > 0) entries.Add(Posd(year, deadlines.FirstOrDefault(), filed ?? filings.FirstOrDefault(), today));

        if (filings.Count > 1 && filed is null)
            entries.Add(new(TaxCalendarKind.PosdDifference, null, null, null, TaxCalendarStatus.ReviewFilings));
        if (filed is not null)
        {
            if (filed.AmountDueEur > 0m)
                entries.Add(Difference(filed, annual?.ActiveReview, today));
            if (filed.OverpaidEur > 0m || filed.PaidEur > filed.AmountDueEur || filed.Credit is not null)
                entries.Add(Credit(filed));
        }

        return new(year, hasPosdWorkflow, entries.OrderBy(row => row.DueOn is null).ThenBy(row => row.DueOn)
            .ThenBy(row => row.Kind).ThenBy(row => row.Period).ToArray(), deadlines);
    }

    private static TaxCalendarEntry Difference(PosdSettlement filed, PosdFilingReview? review, DateOnly today)
    {
        var dueOn = review is null ? filed.FiledOn : review.DueOn;
        var basis = review is null ? TaxCalendarDateBasis.DateOfFiling :
            dueOn.HasValue ? TaxCalendarDateBasis.Confirmed : (TaxCalendarDateBasis?)null;
        var status = (filed.OutstandingEur, dueOn) switch
        {
            (null, _) => TaxCalendarStatus.ToReconcile,
            (0m, _) => TaxCalendarStatus.Settled,
            (_, { } due) => DueStatus(due, today),
            _ => TaxCalendarStatus.ToConfirm
        };
        return new(TaxCalendarKind.PosdDifference, null, dueOn, basis, status, filed.AmountDueEur,
            filed.OutstandingEur, review?.Evidence ?? filed.FilingReference);
    }

    public async Task<PosdDeadlineConfirmation> ConfirmDeadline(int year, ConfirmPosdDeadline input,
        string actor, CancellationToken ct)
    {
        ValidateYear(year);
        if (input.Id == Guid.Empty || input.ExpectedVersion < 0 || input.DueOn == default)
            throw new RuleViolation("calendarDeadlineDate");
        var evidence = Validation.Require(input.Evidence, 250, "calendarDeadlineEvidence");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        if (!(await directory.TradeFor(year, ct)).HasFlatRate) throw new RuleViolation("tradeUnavailable", 409);
        var existing = await db.PosdDeadlines.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Id, ct);
        if (existing is not null)
        {
            if (existing.Year != year || existing.Version - 1 != input.ExpectedVersion ||
                existing.DueOn != input.DueOn || existing.Evidence != evidence)
                throw new RuleViolation("calendarDeadlineConflict", 409);
            return View(existing);
        }

        var latest = await db.PosdDeadlines.Where(row => row.Year == year).MaxAsync(row => (int?)row.Version, ct) ?? 0;
        if (latest != input.ExpectedVersion)
            throw new RuleViolation("calendarDeadlineChanged", 409);
        var record = new PosdDeadlineRecord
        {
            Id = input.Id, Year = year, Version = latest + 1, DueOn = input.DueOn,
            Evidence = evidence, RecordedAt = clock.Now, RecordedBy = actor
        };
        db.PosdDeadlines.Add(record);
        await db.RequireOpenYear(year, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(record);
    }

    private static TaxCalendarEntry Advance(FlatRateAdvanceQuarter quarter, DateOnly today)
    {
        var assessment = quarter.Assessments.FirstOrDefault();
        if (assessment is null)
            return new(TaxCalendarKind.Advance, quarter.Number, quarter.QuarterEnd, TaxCalendarDateBasis.QuarterEnd,
                TaxCalendarStatus.Planned);
        var outstanding = Math.Max(0m, assessment.AmountEur - quarter.PaidEur);
        return new(TaxCalendarKind.Advance, quarter.Number, assessment.DueOn, TaxCalendarDateBasis.Confirmed,
            PaymentStatus(outstanding, assessment.DueOn, today), assessment.AmountEur, outstanding, assessment.Evidence, PaidEur: quarter.PaidEur);
    }

    private static TaxCalendarEntry Contribution(ContributionPeriod period, DateOnly today)
    {
        var facts = period.Facts;
        var month = facts.Calculation.Month;
        var kind = month is null ? TaxCalendarKind.AnnualContribution : TaxCalendarKind.MonthlyContribution;
        var balance = period.Balance;
        var amounts = balance is null ? null : new ContributionAmounts(
            Math.Max(0m, balance.PensionFirst), Math.Max(0m, balance.PensionSecond), Math.Max(0m, balance.Health));
        var outstanding = amounts?.Total ?? (facts.Assessed.Total == 0m ? 0m : (decimal?)null);
        var status = outstanding is { } amount ? PaymentStatus(amount, facts.DueOn, today) : TaxCalendarStatus.ToReconcile;
        return new(kind, month, facts.DueOn, TaxCalendarDateBasis.Confirmed, status, facts.Assessed.Total,
            outstanding, facts.Evidence, amounts, facts.Settlement?.AsOf, PaidEur: facts.Settlement?.Paid.Total);
    }

    private static TaxCalendarEntry Posd(int year, PosdDeadlineConfirmation? confirmed, PosdSettlement? filing, DateOnly today)
    {
        (DateOnly? DueOn, TaxCalendarDateBasis? Basis, string? Evidence) deadline = (year, confirmed) switch
        {
            (_, { } saved) => (saved.DueOn, TaxCalendarDateBasis.Confirmed, saved.Evidence),
            (2025, _) => (new DateOnly(2026, 1, 15), TaxCalendarDateBasis.Regulation, "Pravilnik, čl. 7."),
            (2027, _) => (new DateOnly(2028, 1, 31), TaxCalendarDateBasis.Law, "NN 142/2026, čl. 13."),
            _ => (null, null, null)
        };
        var status = filing is not null ? TaxCalendarStatus.Filed :
            deadline.DueOn is { } due ? DueStatus(due, today) : TaxCalendarStatus.ToConfirm;
        return new(TaxCalendarKind.PosdFiling, null, deadline.DueOn, deadline.Basis, status, Evidence: deadline.Evidence,
            FiledOn: filing?.FiledOn, FilingReference: filing?.FilingReference);
    }

    private static TaxCalendarEntry Credit(PosdSettlement filed)
    {
        var remaining = filed.Credit?.RemainingEur;
        var status = remaining switch
        {
            null => TaxCalendarStatus.ToReconcile,
            0m => TaxCalendarStatus.CreditCleared,
            _ => TaxCalendarStatus.CreditAvailable
        };
        return new(TaxCalendarKind.PosdCredit, null, null, null, status,
            AssessedEur: filed.OverpaidEur > 0m ? filed.OverpaidEur : null,
            Evidence: filed.Credit?.Confirmations[0].Evidence, CreditRemainingEur: remaining);
    }

    private static TaxCalendarStatus PaymentStatus(decimal outstanding, DateOnly dueOn, DateOnly today) =>
        outstanding == 0m ? TaxCalendarStatus.Settled : DueStatus(dueOn, today);

    private static TaxCalendarStatus DueStatus(DateOnly dueOn, DateOnly today) =>
        dueOn < today ? TaxCalendarStatus.Overdue : dueOn == today ? TaxCalendarStatus.DueToday : TaxCalendarStatus.Open;

    private static PosdDeadlineConfirmation View(PosdDeadlineRecord record) =>
        new(record.Id, record.Version, record.DueOn, record.Evidence, record.RecordedAt, record.RecordedBy);

    private static void ValidateYear(int year)
    {
        if (year is < 2025 or > 2027)
            throw new RuleViolation("calendarYear");
    }
}
