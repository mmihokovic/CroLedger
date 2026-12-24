namespace CroLedger.Domain;

public enum FlatRateRelief { None, Vukovar, AssistedArea, FirstGroupIsland }

public sealed record FlatRateAmounts(int ActiveMonths, int Bracket, decimal AnnualisedReceiptsEur, decimal TaxBaseEur,
    decimal GrossTaxEur, decimal ReliefEur, decimal TaxEur, decimal MonthlyTaxEur, decimal ToPayEur, decimal OverpaidEur);

public static class FlatRateTax
{
    public const int FirstYear = 2025;
    public const int LastYear = 2027;
    public const int LastExportYear = 2026;
    public static string RulesFor(int year) => year == 2027 ? "NN 142/2026 · čl. 82.a · 2027" : Rules;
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
        decimal paid, FlatRateRelief relief, ActivityRange[]? periods = null)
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
        if (periods is { Length: > 0 })
        {
            if (periods[0].From != from || periods[^1].To != to ||
                periods.Any(p => p.To < p.From || p.From < from || p.To > to) ||
                periods.Zip(periods.Skip(1)).Any(pair => pair.First.To >= pair.Second.From))
                throw new RuleViolation("flatRatePeriod");
            months = Enumerable.Range(from.Month, to.Month - from.Month + 1).Count(month =>
                month == to.Month || periods.Any(p => p.From <= new DateOnly(year, month, 1)
                    && p.To >= new DateOnly(year, month, DateTime.DaysInMonth(year, month))));
        }
        var receipts = cash + nonCash;
        if (receipts > TradeLimits.ReceiptLimit(year))
            throw new RuleViolation("flatRateReceiptsLimit");

        // Compare without rounding the annualised receipt figure across a bracket boundary.
        var annualised = receipts * 12m / months;
        var index = Array.FindIndex(Brackets, band => receipts * 12m <= band.Upper * months);
        if (index < 0)
            throw new RuleViolation("flatRateAnnualisedLimit");

        var annualBase = AnnualBase(year, index);
        var taxBase = Money.Round(annualBase * months / 12m);
        return Tax(months, index + 1, Money.Round(annualised), taxBase, paid, relief);
    }

    private static decimal AnnualBase(int year, int index) => (year, index) switch
    {
        (2027, 5) => 15_000m,
        (2027, 6) => 27_000m,
        _ => Brackets[index].Base
    };

    // The 2026 PO-SD monthly field sets the next year's advance. Preserve the assessed
    // year and use the exact bracket already determined before annualisation rounding.
    public static decimal PosdMonthly(int year, FlatRateAmounts assessment, FlatRateRelief relief, bool joint)
    {
        if (year != 2026 || joint || relief != FlatRateRelief.None || assessment.Bracket is not (6 or 7))
            return assessment.MonthlyTaxEur;
        return Money.Round(AnnualBase(2027, assessment.Bracket - 1) * 0.12m / 12m);
    }

    public static FlatRateAmounts HolderTax(FlatRateAmounts joint, decimal assessedIncome, decimal paid, FlatRateRelief relief)
    {
        if (!IsAmount(assessedIncome) || assessedIncome <= 0 || assessedIncome > joint.TaxBaseEur ||
            !IsAmount(paid) || !Enum.IsDefined(relief)) throw new RuleViolation("jointDecision");
        return Tax(joint.ActiveMonths, joint.Bracket, joint.AnnualisedReceiptsEur, assessedIncome, paid, relief);
    }

    private static FlatRateAmounts Tax(int months, int bracket, decimal annualised, decimal taxBase, decimal paid,
        FlatRateRelief relief)
    {
        var gross = Money.Round(taxBase * 0.12m);
        var reduction = relief == FlatRateRelief.None ? 0m : Money.Round(gross * 0.75m);
        var tax = gross - reduction;
        return new(months, bracket, annualised, taxBase, gross, reduction, tax,
            Money.Round(tax / months), Math.Max(0m, tax - paid), Math.Max(0m, paid - tax));
    }

    private static bool IsAmount(decimal value) => value is >= 0m and <= 9_999_999_999_999.99m && Money.Round(value) == value;
}
