using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed class FlatRateContributions(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock)
{
    public async Task<ContributionYear> GetYear(int year, CancellationToken ct)
    {
        FlatRateContributionRules.ValidateYear(year);
        await directory.RequireObrt(ct);
        var snapshots = await db.ContributionPeriods.AsNoTracking().Where(row => row.Year == year)
            .OrderBy(row => row.Month).ThenByDescending(row => row.Version).Select(row => row.SnapshotJson).ToListAsync(ct);
        var periods = snapshots.Select(BusinessDirectory.FromJson<ContributionPeriod>).ToArray();
        var (profile, prior) = await directory.TradePlan(year, ct);
        var basis = year == 2027 ? await Resolve2027(prior, ct) : new ContributionBasis("order");
        var monthly = year == 2027 ? basis.Coefficient * basis.AverageEur : FlatRateContributionRules.FullMonthBasis(year);
        var expected = new List<ExpectedContribution>();
        for (var month = 1; month <= 12; month++)
        {
            var days = profile.Days(month);
            if (days == 0) continue;
            var proposal = monthly is decimal full ? FlatRateContributionRules.Prorate(full, year, month, days) : (decimal?)null;
            expected.Add(new(month, days, proposal, periods.Any(p => p.Facts.Calculation.Month == month)));
        }
        if (profile.HasOther) expected.Add(new(null, null, null, periods.Any(p => p.Facts.Calculation.Month is null)));
        return new(year, monthly, periods, profile, basis, expected);
    }

    private async Task<ContributionBasis> Resolve2027(PriorReturn? prior, CancellationToken ct)
    {
        if (prior?.Source == PriorReturnSource.Assessment)
            return new("assessment", Evidence: prior.Evidence);
        var filings = await FlatRateTaxReports.FiledForYear(db, 2026, ct);
        if (filings.Count > 0)
        {
            var review = await db.PosdFilingReviews.AsNoTracking().Where(r => r.Year == 2026)
                .OrderByDescending(r => r.Version).FirstOrDefaultAsync(ct);
            var active = FlatRateTaxPayments.ActiveFilingReview(filings, review);
            if (filings.Count > 1 && active is null) return new("review");
            var report = filings.Count == 1 ? filings[0] : filings.Single(r => r.Id == active!.ReportId);
            if (report.Preview.JointDigest is not null) return new("unknown");
            var facts = report.Preview.Facts;
            return Basis("archive", facts.CashEur + facts.NonCashEur, report.Id, report.Filing!.Reference);
        }
        return prior?.Source switch
        {
            PriorReturnSource.NotRetrieved => Basis("notRetrieved", null, null, prior.Evidence),
            PriorReturnSource.External => Basis("external", prior.ReceiptsEur, null, prior.Evidence),
            _ => new("unknown")
        };

        static ContributionBasis Basis(string source, decimal? receipts, Guid? id, string? evidence) =>
            new(source, receipts, FlatRateContributionRules.Coefficient2027(receipts ?? 0m),
                FlatRateContributionRules.Average2026, id, evidence);
    }

    public async Task<ContributionEstimate> Preview(int year, ContributionCalculation input, CancellationToken ct)
    {
        await directory.RequireObrt(ct);
        var estimate = Estimate(year, input);
        (await directory.TradeFor(year, ct)).RequireInsurance(input.Month);
        return estimate;
    }

    public async Task<ContributionPeriod> Save(int year, SaveContributionPeriod input, string actor, CancellationToken ct)
    {
        if (input.Id == Guid.Empty || input.ExpectedVersion < 0 || input.Facts.DueOn == default)
            throw new RuleViolation("contributionAssessment");
        var calculation = input.Facts.Calculation;
        var estimate = Estimate(year, calculation);
        FlatRateContributionRules.ValidateAmounts(input.Facts.Assessed, calculation.Pension);
        var evidence = Validation.Require(input.Facts.Evidence, 250, "contributionEvidence");
        var settlement = input.Facts.Settlement;
        if (settlement is not null)
        {
            if (settlement.AsOf == default || settlement.AsOf > clock.Today)
                throw new RuleViolation("contributionPkkDate");
            FlatRateContributionRules.ValidateAmounts(settlement.Paid, calculation.Pension);
            settlement = settlement with { Reference = Validation.Require(settlement.Reference, 250, "contributionPkkReference") };
        }

        var facts = input.Facts with { Evidence = evidence, Settlement = settlement };
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        var existing = await db.ContributionPeriods.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Id, ct);
        if (existing is not null)
        {
            var saved = BusinessDirectory.FromJson<ContributionPeriod>(existing.SnapshotJson);
            if (existing.Year != year || saved.Version - 1 != input.ExpectedVersion || saved.Facts != facts)
                throw new RuleViolation("contributionIdConflict", 409);
            return saved;
        }

        var month = calculation.Month ?? 0;
        var latest = await db.ContributionPeriods.Where(row => row.Year == year && row.Month == month)
            .MaxAsync(row => (int?)row.Version, ct) ?? 0;
        if (latest != input.ExpectedVersion)
            throw new RuleViolation("contributionVersionChanged", 409);
        var (profile, prior) = await directory.TradePlan(year, ct);
        profile.RequireInsurance(calculation.Month);
        var basis = year == 2027 && month != 0 ? await Resolve2027(prior, ct) : null;
        var period = new ContributionPeriod(input.Id, latest + 1, facts, estimate, clock.Now, actor, basis, profile.Version);
        db.ContributionPeriods.Add(new()
        {
            Id = period.Id, Year = year, Month = month, Version = period.Version, SnapshotJson = JsonSerializer.Serialize(period)
        });
        await db.RequireOpenYear(year, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return period;
    }

    private static ContributionEstimate Estimate(int year, ContributionCalculation input) =>
        FlatRateContributionRules.Estimate(year, input.Insurance, input.Month, input.Pension, input.BasisEur);
}
