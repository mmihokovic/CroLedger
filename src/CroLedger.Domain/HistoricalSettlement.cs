namespace CroLedger.Domain;

public sealed record HistoricalSettlement(DateOnly On, decimal Amount, string Evidence)
{
    public static decimal Paid(DateOnly issued, DateOnly cutover, decimal total, HistoricalSettlement[] entries)
    {
        if (issued >= cutover || entries is not { Length: <= 1000 }) throw new RuleViolation("transferInvalid");
        var seen = new HashSet<(DateOnly, decimal, string)>();
        decimal paid = 0;
        foreach (var e in entries)
        {
            if (e == null || e.On < issued || e.On >= cutover || e.Amount <= 0 || e.Amount > total - paid ||
                !DoubleEntry.IsMoney(e.Amount) || string.IsNullOrWhiteSpace(e.Evidence) || e.Evidence.Length > 500 ||
                !seen.Add((e.On, e.Amount, e.Evidence.Trim().ToUpperInvariant())))
                throw new RuleViolation("transferInvalid");
            paid += e.Amount;
        }
        return paid;
    }
}
