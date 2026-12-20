namespace CroLedger.Domain;

public enum ContributionInsurance { MainActivity, OtherActivity }
public enum PensionPillars { FirstOnly, FirstAndSecond }

public sealed record ContributionAmounts(decimal PensionFirst, decimal PensionSecond, decimal Health)
{
    public decimal Total => PensionFirst + PensionSecond + Health;

    public ContributionAmounts Less(ContributionAmounts paid) =>
        new(PensionFirst - paid.PensionFirst, PensionSecond - paid.PensionSecond, Health - paid.Health);
}

public sealed record ContributionEstimate(string Rules, ContributionAmounts Amounts);

public static class FlatRateContributionRules
{
    public static void ValidateYear(int year)
    {
        if (year is < 2025 or > 2027)
            throw new RuleViolation("contributionYear");
    }

    public static decimal? FullMonthBasis(int year) => year switch
    {
        2025 => 719.20m,
        2026 => 797.20m,
        _ => null
    };

    // NN 136/2026 (DZS), NN 142/2026 art. 5. Confirm against the annual order before assessment.
    public const decimal Average2026 = 2166m;

    public static decimal Coefficient2027(decimal receipts)
    {
        if (!DoubleEntry.IsMoney(receipts) || receipts is < 0m or > 60000m)
            throw new RuleViolation("tradePriorInvalid");
        return receipts <= 40000m ? 0.40m : receipts <= 50000m ? 0.45m : 0.50m;
    }

    public static decimal Prorate(decimal basis, int year, int month, int days)
    {
        int length = DateTime.DaysInMonth(year, month);
        if (days < 1 || days > length) throw new RuleViolation("contributionPeriod");
        return Money.Round(basis * days / length);
    }

    public static ContributionEstimate Estimate(int year, ContributionInsurance insurance, int? month,
        PensionPillars pension, decimal basisEur)
    {
        ValidateYear(year);
        if (!Enum.IsDefined(insurance) || !Enum.IsDefined(pension) ||
            (insurance == ContributionInsurance.MainActivity ? month is null or < 1 or > 12 : month is not null))
            throw new RuleViolation("contributionPeriod");
        if (basisEur < 0m || !DoubleEntry.IsMoney(basisEur))
            throw new RuleViolation("contributionAmounts");

        var split = pension == PensionPillars.FirstAndSecond;
        if (insurance == ContributionInsurance.OtherActivity)
            return new("Zakon o doprinosima, čl. 13., 14., 17. i 183.–187.",
                Calculate(basisEur, split ? 0.075m : 0.10m, split ? 0.025m : 0m, 0.075m));

        var rules = year == 2027
            ? "Zakon o doprinosima, čl. 68.–71. · NN 142/2026"
            : "Zakon o doprinosima, čl. 68.–71.";
        return new(rules, Calculate(basisEur, split ? 0.15m : 0.20m, split ? 0.05m : 0m, 0.165m));
    }

    public static void ValidateAmounts(ContributionAmounts amounts, PensionPillars pension)
    {
        if (!DoubleEntry.IsMoney(amounts.PensionFirst) || amounts.PensionFirst < 0m ||
            !DoubleEntry.IsMoney(amounts.PensionSecond) || amounts.PensionSecond < 0m ||
            !DoubleEntry.IsMoney(amounts.Health) || amounts.Health < 0m ||
            (pension == PensionPillars.FirstOnly && amounts.PensionSecond != 0m))
            throw new RuleViolation("contributionAmounts");
    }

    private static ContributionAmounts Calculate(decimal basisEur, decimal first, decimal second, decimal health) =>
        new(Money.Round(basisEur * first), Money.Round(basisEur * second), Money.Round(basisEur * health));
}
