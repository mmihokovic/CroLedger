using CroLedger.Domain;

namespace CroLedger.Application;

public sealed record ContributionCalculation(ContributionInsurance Insurance, int? Month, PensionPillars Pension, decimal BasisEur);

public sealed record ContributionSettlement(DateOnly AsOf, string Reference, ContributionAmounts Paid);

public sealed record ContributionFacts(ContributionCalculation Calculation, DateOnly DueOn, string Evidence,
    ContributionAmounts Assessed, ContributionSettlement? Settlement = null);

public sealed record SaveContributionPeriod(Guid Id, int ExpectedVersion, ContributionFacts Facts);

public sealed record ContributionPeriod(Guid Id, int Version, ContributionFacts Facts, ContributionEstimate Estimate,
    DateTimeOffset RecordedAt, string RecordedBy)
{
    public ContributionAmounts? Balance => Facts.Settlement is { } settlement ? Facts.Assessed.Less(settlement.Paid) : null;
}

public sealed record ContributionYear(int Year, decimal? FullMonthBasisEur, IReadOnlyList<ContributionPeriod> Periods);
