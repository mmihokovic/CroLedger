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
        return new(year, FlatRateContributionRules.FullMonthBasis(year),
            snapshots.Select(BusinessDirectory.FromJson<ContributionPeriod>).ToArray());
    }

    public async Task<ContributionEstimate> Preview(int year, ContributionCalculation input, CancellationToken ct)
    {
        await directory.RequireObrt(ct);
        return Estimate(year, input);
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
        var period = new ContributionPeriod(input.Id, latest + 1, facts, estimate, clock.Now, actor);
        db.ContributionPeriods.Add(new()
        {
            Id = period.Id, Year = year, Month = month, Version = period.Version, SnapshotJson = JsonSerializer.Serialize(period)
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return period;
    }

    private static ContributionEstimate Estimate(int year, ContributionCalculation input) =>
        FlatRateContributionRules.Estimate(year, input.Insurance, input.Month, input.Pension, input.BasisEur);
}
