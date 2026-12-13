namespace CroLedger.Domain;

public enum FlatRateRelief { None, Vukovar, AssistedArea, FirstGroupIsland }

public sealed record FlatRateAmounts(int ActiveMonths, int Bracket, decimal AnnualisedReceiptsEur, decimal TaxBaseEur,
    decimal GrossTaxEur, decimal ReliefEur, decimal TaxEur, decimal MonthlyTaxEur, decimal ToPayEur, decimal OverpaidEur);

public static class FlatRateTax
{
    public const int FirstYear = 2025;
    public const int LastYear = 2026;
    public const string Rules = "NN 1/2024, 16/2025 · 2025–2026";

    // Article 3 and the PO-SD annex. Each upper bound is inclusive.
    private static readonly (decimal Upper, decimal Base)[] Brackets =
        [(11_300m, 1_695m), (15_300m, 2_295m), (19_900m, 2_985m), (30_600m, 4_590m),
         (40_000m, 6_000m), (50_000m, 7_500m), (60_000m, 9_000m)];

    public static void ValidateYear(int year)
    {
        if (year is < FirstYear or > LastYear)
            throw new RuleViolation("flatRateYear");
    }

    public static FlatRateAmounts Calculate(int year, DateOnly from, DateOnly to, decimal cash, decimal nonCash,
        decimal paid, FlatRateRelief relief)
    {
        ValidateYear(year);
        if (from.Year != year || to.Year != year || from > to)
            throw new RuleViolation("flatRatePeriod");
        if (!IsAmount(cash) || !IsAmount(nonCash) || !IsAmount(paid))
            throw new RuleViolation("flatRateAmounts");
        if (!Enum.IsDefined(relief))
            throw new RuleViolation("flatRateRelief");

        // Count full calendar months and the final month even when it is partial.
        var months = to.Month - from.Month + (from.Day == 1 || from.Month == to.Month ? 1 : 0);
        var receipts = cash + nonCash;
        if (receipts > Brackets[^1].Upper)
            throw new RuleViolation("flatRateReceiptsLimit");

        // Compare without rounding the annualised receipt figure across a bracket boundary.
        var annualised = receipts * 12m / months;
        var index = Array.FindIndex(Brackets, band => receipts * 12m <= band.Upper * months);
        if (index < 0)
            throw new RuleViolation("flatRateAnnualisedLimit");

        var taxBase = Money.Round(Brackets[index].Base * months / 12m);
        var gross = Money.Round(taxBase * 0.12m);
        var reduction = relief == FlatRateRelief.None ? 0m : Money.Round(gross * 0.75m);
        var tax = gross - reduction;
        return new(months, index + 1, Money.Round(annualised), taxBase, gross, reduction, tax,
            Money.Round(tax / months), Math.Max(0m, tax - paid), Math.Max(0m, paid - tax));
    }

    private static bool IsAmount(decimal value) => value is >= 0m and <= 9_999_999_999_999.99m && Money.Round(value) == value;
}
