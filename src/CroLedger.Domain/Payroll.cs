namespace CroLedger.Domain;

public enum InsuranceBasis { Employee, EmployedDirector, DirectorInsuredElsewhere, DirectorWithoutInsurance, ForeignInsuredDirector }

public sealed record WageFacts(int Year, decimal Gross, decimal WorkFraction, bool Director, bool SoleWorkerDirector, bool SecondPillar,
    decimal PersonalAllowance, decimal LowerRate, decimal UpperRate, decimal TotalMonthlyGross, decimal? ReviewedDirectorBase);

public sealed record WageAmounts(decimal Gross, decimal ContributionBase, decimal MinimumWage, decimal PensionReduction,
    decimal PensionOne, decimal PensionTwo, decimal Health, decimal TaxableIncome, decimal IncomeTax, decimal Net, decimal Cost);

public static class Payroll
{
    public static WageAmounts Calculate(WageFacts facts)
    {
        var fullMinimum = facts.Year switch { 2026 => 1050m, 2027 => 1130m, _ => throw new RuleViolation("payrollYear") };
        if (facts.Gross <= 0m || !DoubleEntry.IsMoney(facts.Gross) ||
            facts.WorkFraction is <= 0m or > 1m || decimal.Round(facts.WorkFraction, 4) != facts.WorkFraction ||
            facts.PersonalAllowance < 0m || !DoubleEntry.IsMoney(facts.PersonalAllowance) ||
            facts.TotalMonthlyGross < facts.Gross || !DoubleEntry.IsMoney(facts.TotalMonthlyGross) ||
            facts.LowerRate is <= 0m or >= 100m || facts.UpperRate < facts.LowerRate || facts.UpperRate >= 100m)
            throw new RuleViolation("payrollInputs");
        var minimum = facts.SoleWorkerDirector ? 0m : Money.Round(fullMinimum * facts.WorkFraction);
        if (facts.Gross < minimum)
            throw new RuleViolation("minimumWage");

        var directorBase = facts.Director ? DirectorBase(facts) : 0m;
        var contributionBase = Math.Max(facts.Gross, Money.Round(directorBase * facts.WorkFraction));
        // The payroll model covers ordinary salaries below the monthly pension-base ceiling.
        if (contributionBase > 11_958m)
            throw new RuleViolation("payrollSpecialBasis");
        var reduction = Math.Min(contributionBase, Money.Round(BaseReduction(facts.TotalMonthlyGross) * facts.Gross / facts.TotalMonthlyGross));
        var pensionOne = Money.Round((contributionBase - reduction) * (facts.SecondPillar ? 0.15m : 0.20m));
        var pensionTwo = facts.SecondPillar ? Money.Round(contributionBase * 0.05m) : 0m;
        var health = Money.Round(contributionBase * 0.165m);
        var taxable = Math.Max(0m, facts.Gross - pensionOne - pensionTwo - facts.PersonalAllowance);
        const decimal monthlyBand = 5_000m;
        var tax = Money.Round(Math.Min(taxable, monthlyBand) * facts.LowerRate / 100m +
            Math.Max(0m, taxable - monthlyBand) * facts.UpperRate / 100m);
        var net = facts.Gross - pensionOne - pensionTwo - tax;
        if (net < 0m)
            throw new RuleViolation("payrollInputs");
        return new(facts.Gross, contributionBase, minimum, reduction, pensionOne, pensionTwo, health, taxable, tax, net, facts.Gross + health);
    }

    private static decimal DirectorBase(WageFacts facts) => facts.Year == 2026 ? 1_295.45m :
        facts.ReviewedDirectorBase is { } reviewed && reviewed > 0m && DoubleEntry.IsMoney(reviewed) ? reviewed :
        throw new RuleViolation("directorBaseRequired");

    private static decimal BaseReduction(decimal total) => total <= 700m ? 300m :
        total < 1_300m ? (1_300m - total) / 2m : 0m;
}
