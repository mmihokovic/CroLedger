namespace CroLedger.Domain;

public enum FinancialGroup { Assets, Liabilities, Equity, Income, Expenses, OffBalance }
public enum AnnualFilingPurpose { Statistical, PublicDisclosure }

public sealed record ProfitTaxAmounts(decimal Revenue, decimal PretaxProfit, decimal Additions, decimal Deductions,
    decimal TaxableProfit, decimal Rate, decimal Tax, decimal Advances, decimal AmountToSettle);

public static class AnnualAccounts
{
    public static ProfitTaxAmounts ProfitTax(int year, decimal revenue, decimal profit, decimal additions, decimal deductions,
        decimal advances, decimal? verifiedBoundaryRate)
    {
        if (revenue < 0m || additions < 0m || deductions < 0m || advances < 0m ||
            !new[] { revenue, profit, additions, deductions, advances }.All(DoubleEntry.IsMoney))
            throw new RuleViolation("corporateTaxAmounts");
        var rate = revenue switch
        {
            < 1_000_000m => 10m,
            > 1_000_000m => 18m,
            // NN 142/2026, Articles 4 and 9 apply the inclusive 10% limit from tax year 2027.
            _ when year >= 2027 => 10m,
            _ when verifiedBoundaryRate is 10m or 18m => verifiedBoundaryRate.Value,
            _ => throw new RuleViolation("corporateTaxBoundary")
        };
        var baseAmount = Math.Max(0m, profit + additions - deductions);
        var tax = Money.Round(baseAmount * rate / 100m);
        return new(revenue, profit, additions, deductions, baseAmount, rate, tax, advances, tax - advances);
    }

    public static decimal Reserve(decimal profit, decimal precedingYearLoss)
    {
        if (precedingYearLoss < 0m || !DoubleEntry.IsMoney(precedingYearLoss) || !DoubleEntry.IsMoney(profit))
            throw new RuleViolation("corporateTaxAmounts");
        return Money.Round(Math.Max(0m, profit - precedingYearLoss) / 4m);
    }
}
