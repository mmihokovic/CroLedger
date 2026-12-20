namespace CroLedger.Domain;

public static class TradeConversion
{
    // VAT for the interval preceding the switch is a dated fact on the confirmed
    // conversion. A normal profile edit still cannot invent a flat-rate VAT period.
    public static TradeTimeline Split(TradeTimeline original, DateOnly books, DateOnly? vat)
    {
        if (!original.Periods.Any(p => p.Flat && p.Intersects(books, books)) ||
            original.Periods.Any(p => p.Active && p.Intersects(new(books.Year, 1, 1), books) &&
                (!p.Flat || p.Joint)) || vat is { } start && start.Year != books.Year)
            throw new RuleViolation("conversionPeriod", 409);
        var periods = new List<TradePeriod>();
        foreach (var p in original.Periods)
        {
            if (p.From.Year > books.Year || p.To < books || p.Regime != TradeRegime.FlatRate || p.State == TradeState.Closed)
            {
                periods.Add(p);
                continue;
            }
            if (p.From < books) periods.Add(p with { To = books.AddDays(-1) });
            var income = p with { From = p.From < books ? books : p.From, Regime = TradeRegime.Income,
                Relief = FlatRateRelief.None };
            if (vat is { } from && from <= income.To)
            {
                if (from > income.From)
                {
                    periods.Add(income with { To = from.AddDays(-1) });
                    income = income with { From = from };
                }
                income = income with { VatStatus = VatStatus.Registered };
            }
            periods.Add(income);
        }
        // Do not infer activity, closure or suspension for uncovered dates.
        var last = new DateOnly(books.Year, 12, 31);
        var cursor = books;
        foreach (var p in periods.Where(p => p.Intersects(books, last)))
        {
            if (p.From != cursor || p.Active && (p.Regime != TradeRegime.Income || p.Joint))
                throw new RuleViolation("conversionPeriod", 409);
            if (p.To >= last) return original with { Periods = periods.ToArray() };
            cursor = p.To.AddDays(1);
        }
        throw new RuleViolation("conversionPeriod", 409);
    }

    public static TradeYear Assessment(TradeYear profile, DateOnly books) => profile with
    {
        Periods = profile.Periods.Where(p => p.From < books)
            .Select(p => p.To >= books ? p with { To = books.AddDays(-1) } : p).ToArray()
    };
}
