namespace CroLedger.Domain;

public enum LimitStatus { Below, Near, Reached, Exceeded }

public sealed record LimitReading(decimal TotalEur, decimal LimitEur, decimal RemainingEur, decimal ExcessEur,
    LimitStatus Status, DateOnly? ExceededOn, decimal? BeforeEur, decimal? DayEur);

public static class TradeLimits
{
    // Article 82(1) refers to the registration threshold. Each test has its own basis.
    public static decimal VatLimit(int year) => year switch
    {
        2025 or 2026 or 2027 => 60_000m,
        _ => throw new RuleViolation("flatRateYear")
    };

    public static decimal ReceiptLimit(int year) => VatLimit(year);

    public static LimitReading Measure(decimal limit, IEnumerable<(DateOnly Date, decimal Amount)> entries)
    {
        decimal total = 0;
        DateOnly? crossed = null;
        decimal? before = null, change = null;
        foreach (var day in entries.GroupBy(e => e.Date).OrderBy(g => g.Key))
        {
            var amount = day.Sum(e => e.Amount);
            if (crossed is null && total + amount > limit)
            {
                crossed = day.Key;
                before = total;
                change = amount;
            }
            total += amount;
        }
        // A later adjustment does not establish that the earlier VAT event ceased to apply.
        var status = total > limit ? LimitStatus.Exceeded : total == limit ? LimitStatus.Reached :
            total >= limit * .9m ? LimitStatus.Near : LimitStatus.Below;
        return new(total, limit, Math.Max(0, limit - total), Math.Max(0, total - limit), status, crossed, before, change);
    }

    public static DateOnly? ProposedBooksFrom(DateOnly? lostOn) => lostOn is { Month: < 12 } day
        ? new DateOnly(day.Year, day.Month + 1, 1) : lostOn;
}
