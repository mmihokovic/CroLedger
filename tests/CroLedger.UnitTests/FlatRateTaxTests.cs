using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class FlatRateTaxTests
{
    [Theory]
    [InlineData(0, 1, 20340)]
    [InlineData(1130000, 1, 20340)]
    [InlineData(1130001, 2, 27540)]
    [InlineData(1530000, 2, 27540)]
    [InlineData(1530001, 3, 35820)]
    [InlineData(1990000, 3, 35820)]
    [InlineData(1990001, 4, 55080)]
    [InlineData(3060000, 4, 55080)]
    [InlineData(3060001, 5, 72000)]
    [InlineData(4000000, 5, 72000)]
    [InlineData(4000001, 6, 90000)]
    [InlineData(5000000, 6, 90000)]
    [InlineData(5000001, 7, 108000)]
    [InlineData(6000000, 7, 108000)]
    public void FullYearBracketsUseInclusiveUpperLimits(int receiptCents, int bracket, int taxCents)
    {
        var result = FlatRateTax.Calculate(2026, new(2026, 1, 1), new(2026, 12, 31), 0m,
            receiptCents / 100m, 0m, FlatRateRelief.None);
        Assert.Equal(bracket, result.Bracket);
        Assert.Equal(taxCents / 100m, result.ToPayEur);
        Assert.Equal(0m, result.OverpaidEur);
    }

    [Fact]
    public void PartialYearCountsLastMonthAndAnnualisesBeforeProratingTax()
    {
        var result = FlatRateTax.Calculate(2025, new(2025, 6, 15), new(2025, 12, 17), 100m, 11_900m, 80m,
            FlatRateRelief.Vukovar);
        Assert.Equal(6, result.ActiveMonths);
        Assert.Equal(24_000m, result.AnnualisedReceiptsEur);
        Assert.Equal(4, result.Bracket);
        Assert.Equal(2_295m, result.TaxBaseEur);
        Assert.Equal(275.40m, result.GrossTaxEur);
        Assert.Equal(206.55m, result.ReliefEur);
        Assert.Equal(68.85m, result.TaxEur);
        Assert.Equal(11.48m, result.MonthlyTaxEur);
        Assert.Equal(11.15m, result.OverpaidEur);
        Assert.Equal(0m, result.ToPayEur);
    }

    [Fact]
    public void PartialSingleMonthCountsOnceAndCapsUnsupportedReceipts()
    {
        Assert.Equal(1, FlatRateTax.Calculate(2026, new(2026, 2, 10), new(2026, 2, 20), 0m,
            5000m, 0m, FlatRateRelief.None).ActiveMonths);
        Check("flatRateAnnualisedLimit", () => FlatRateTax.Calculate(2026, new(2026, 2, 10), new(2026, 2, 20),
            0m, 5000.01m, 0m, FlatRateRelief.None));
        Check("flatRateReceiptsLimit", () => FlatRateTax.Calculate(2026, new(2026, 1, 1), new(2026, 12, 31),
            0m, 60_000.01m, 0m, FlatRateRelief.None));
        Check("flatRateYear", () => FlatRateTax.ValidateYear(2027));
        Check("flatRatePeriod", () => FlatRateTax.Calculate(2026, new(2025, 12, 31), new(2026, 12, 31),
            0m, 0m, 0m, FlatRateRelief.None));
        Check("flatRateAmounts", () => FlatRateTax.Calculate(2026, new(2026, 1, 1), new(2026, 12, 31),
            0m, 0m, -1m, FlatRateRelief.None));
    }

    [Fact]
    public void ContributionsUseInsuranceBasisAndPensionPillars()
    {
        Assert.Equal(719.20m, FlatRateContributionRules.FullMonthBasis(2025));
        Assert.Equal(797.20m, FlatRateContributionRules.FullMonthBasis(2026));
        Assert.Null(FlatRateContributionRules.FullMonthBasis(2027));

        var monthly = FlatRateContributionRules.Estimate(2026, ContributionInsurance.MainActivity, 12,
            PensionPillars.FirstAndSecond, 797.20m).Amounts;
        Assert.Equal(new ContributionAmounts(119.58m, 39.86m, 131.54m), monthly);
        var annual = FlatRateContributionRules.Estimate(2026, ContributionInsurance.OtherActivity, null,
            PensionPillars.FirstOnly, 1_695m).Amounts;
        Assert.Equal(new ContributionAmounts(169.50m, 0m, 127.13m), annual);
        var amended = FlatRateContributionRules.Estimate(2027, ContributionInsurance.MainActivity, 1,
            PensionPillars.FirstOnly, 900m);
        Assert.Contains("142/2026", amended.Rules);
        Assert.Equal(new ContributionAmounts(180m, 0m, 148.50m), amended.Amounts);
        Check("contributionPeriod", () => FlatRateContributionRules.Estimate(2026, ContributionInsurance.OtherActivity, 12,
            PensionPillars.FirstOnly, 1_695m));
        Check("contributionAmounts",
            () => FlatRateContributionRules.ValidateAmounts(new(100m, 0.01m, 0m), PensionPillars.FirstOnly));
    }

    private static void Check(string code, Action calculate) => Assert.Equal(code, Assert.Throws<RuleViolation>(calculate).Code);
}
