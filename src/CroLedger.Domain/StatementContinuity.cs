namespace CroLedger.Domain;

public sealed record BalanceWindow(DateOnly? From, DateOnly? To, decimal? Opening, decimal? Closing, string Source);
public sealed record BalanceIssue(string Code, DateOnly? From, DateOnly? To);
public sealed record BalanceCheck(decimal? Opening, decimal? Movement, decimal? Expected, decimal? Closing,
    decimal? Difference, List<BalanceIssue> Issues);

public static class StatementContinuity
{
    // One bank/account/currency. Entries are already unique by provider identity.
    public static BalanceCheck Check(IReadOnlyCollection<BalanceWindow> windows,
        IEnumerable<(DateOnly Day, decimal Net)> entries, IReadOnlyList<(DateOnly Day, decimal Amount)> openings,
        bool disputed)
    {
        var issues = new List<BalanceIssue>();
        var ordered = windows.OrderBy(w => w.From).ThenBy(w => w.To).ThenBy(w => w.Source, StringComparer.Ordinal).ToList();
        if (ordered.Count == 0 || ordered.Any(w => w.From == null || w.To == null))
            issues.Add(new("unknownPeriod", null, null));
        if (ordered.Any(w => w.Opening == null || w.Closing == null))
            issues.Add(new("unknownBalance", null, null));
        if (disputed) issues.Add(new("disputed", null, null));
        var first = ordered.FirstOrDefault()?.From;
        var last = ordered.Max(w => w.To);
        var closing = ordered.LastOrDefault(w => w.To == last)?.Closing;
        var opening = openings.Count == 1 ? openings[0].Amount : ordered.FirstOrDefault()?.Opening;
        if (openings.Count > 1 || openings.Count == 1 && openings[0].Day != first)
            issues.Add(new("openingDate", first, first));
        DateOnly? through = null;
        foreach (var w in ordered.Where(w => w.From != null && w.To != null))
        {
            if (w.From <= through) issues.Add(new("overlap", w.From, w.To < through ? w.To : through));
            else if (w.From > through?.AddDays(1)) issues.Add(new("gap", through?.AddDays(1), w.From?.AddDays(-1)));
            if (through == null || w.To > through) through = w.To;
        }
        if (disputed || first == null || last == null || issues.Any(i => i.Code == "openingDate"))
            return new(opening, null, null, closing, null, issues);

        var daily = entries.GroupBy(e => e.Day).OrderBy(g => g.Key)
            .Select(g => (Day: g.Key, Net: g.Sum(e => e.Net))).ToArray();
        decimal total = 0;
        var index = 0;
        var overlap = issues.Any(i => i.Code == "overlap");
        foreach (var w in ordered)
        {
            if (!overlap && opening + total != w.Opening && w.Opening.HasValue && opening.HasValue)
                issues.Add(new("openingMismatch", w.From, w.From));
            while (index < daily.Length && daily[index].Day <= w.To) total += daily[index++].Net;
            if (!overlap && opening + total != w.Closing && w.Closing.HasValue && opening.HasValue)
                issues.Add(new("closingMismatch", w.To, w.To));
        }
        var expected = opening + total;
        return new(opening, total, expected, closing, closing - expected, issues);
    }
}
