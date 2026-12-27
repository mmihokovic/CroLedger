namespace CroLedger.Domain;

public enum TradeRegime { Unconfirmed, FlatRate, Income, Profit }
public enum TradeState { Active, Seasonal, Suspended, Closed }
public enum TradeInsurance { Unconfirmed, MainActivity, OtherActivity, None }
public enum PriorReturnSource { Archive, NotRetrieved, External, Assessment }

public sealed record TradePeriod(DateOnly From, DateOnly To, TradeRegime Regime, TradeState State,
    TradeInsurance Insurance, bool Joint, VatStatus VatStatus, string? VatIdentifier, FlatRateRelief Relief,
    string Activities, string Units, string Residence, string Evidence)
{
    public bool Active => State is TradeState.Active or TradeState.Seasonal;
    public bool Flat => Active && Regime == TradeRegime.FlatRate && VatStatus == VatStatus.OutsideRegister;
    public bool Intersects(DateOnly from, DateOnly to) => From <= to && To >= from;
}

public sealed record PriorReturn(PriorReturnSource Source, decimal? ReceiptsEur, string? Evidence);

public sealed record TradeTimeline(TradePeriod[] Periods, PriorReturn? Prior2026)
{
    public void Validate(string oib)
    {
        if (Periods is not { Length: > 0 and <= 200 })
            throw new RuleViolation("tradeInvalid");
        DateOnly? previous = null;
        foreach (var p in Periods)
        {
            if (p is null || p.From.Year < 1900 || p.To < p.From || !Enum.IsDefined(p.Regime) ||
                p.Regime == TradeRegime.Unconfirmed || !Enum.IsDefined(p.State) || !Enum.IsDefined(p.Insurance) ||
                p.Insurance == TradeInsurance.Unconfirmed || !Enum.IsDefined(p.Relief) ||
                !Enum.IsDefined(p.VatStatus) || p.VatStatus == VatStatus.Unknown ||
                (p.Regime == TradeRegime.FlatRate && p.VatStatus == VatStatus.Registered) ||
                (p.State == TradeState.Closed && (p.Insurance != TradeInsurance.None || p.To == DateOnly.MaxValue)) ||
                (p.VatIdentifier is not null && p.VatIdentifier != "HR" + oib) ||
                new[] { p.Activities, p.Units, p.Residence, p.Evidence }.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 500))
                throw new RuleViolation("tradeInvalid");
            if (p.From <= previous)
                throw new RuleViolation("tradeOverlap", 409);
            previous = p.To;
        }

        if (Prior2026 is { } prior && (!Enum.IsDefined(prior.Source) ||
            (prior.Source != PriorReturnSource.Archive && (string.IsNullOrWhiteSpace(prior.Evidence) || prior.Evidence.Length > 250)) ||
            (prior.Source == PriorReturnSource.External
                ? prior.ReceiptsEur is not decimal amount || !DoubleEntry.IsMoney(amount) || amount is < 0m or > 60000m
                : prior.ReceiptsEur is not null)))
            throw new RuleViolation("tradePriorInvalid");
    }
}

public sealed record ActivityRange(DateOnly From, DateOnly To);

public sealed record TradeYear(int Year, int Version, bool DemoDefault, TradePeriod[] Periods)
{
    public bool AllowsQuarter(int quarter)
    {
        var from = new DateOnly(Year, quarter * 3 - 2, 1);
        return DemoDefault || Periods.Any(p => p.Flat && p.Intersects(from, from.AddMonths(3).AddDays(-1)));
    }

    public bool HasFlatRate => DemoDefault || Periods.Any(p => p.Flat);
    public TradePeriod? AnnualPeriod()
    {
        var active = Periods.Where(p => p.Active).ToArray();
        if (active.Length == 0 || active.Any(p => !p.Flat || p.Joint != active[0].Joint || (p.Joint && Year != 2026) || p.Relief != active[0].Relief))
            return null;
        // A gap alone is not evidence that a suspension was reported.
        if (ActivityRanges().Length == 0) return null;
        return active[0] with { To = active[^1].To };
    }

    public ActivityRange[] ActivityRanges()
    {
        var ranges = new List<ActivityRange>();
        DateOnly? previous = null;
        foreach (var p in Periods)
        {
            if (previous is { } end && end.AddDays(1) != p.From) return [];
            previous = p.To;
            if (p.State == TradeState.Closed && Periods.Any(later => later.Active && later.From > p.To)) return [];
            if (p.State == TradeState.Suspended) continue;
            if (!p.Active) continue;
            if (ranges.Count > 0 && ranges[^1].To.AddDays(1) == p.From)
                ranges[^1] = ranges[^1] with { To = p.To };
            else ranges.Add(new(p.From, p.To));
        }
        return ranges.ToArray();
    }

    public void RequireAnnual(DateOnly from, DateOnly to, FlatRateRelief relief)
    {
        if (!DemoDefault && (AnnualPeriod() is not { } p || p.From != from || p.To != to || p.Relief != relief))
            throw new RuleViolation("tradeAnnual", 409);
    }

    public int Days(int month)
    {
        var start = new DateOnly(Year, month, 1);
        var end = start.AddMonths(1).AddDays(-1);
        return Periods.Where(p => p.Regime == TradeRegime.FlatRate && p.Insurance == TradeInsurance.MainActivity &&
                p.Intersects(start, end))
            .Sum(p => Math.Min(p.To.DayNumber, end.DayNumber) - Math.Max(p.From.DayNumber, start.DayNumber) + 1);
    }

    public bool HasOther => Periods.Any(p => p.Flat && p.Insurance == TradeInsurance.OtherActivity);

    public void RequireInsurance(int? month)
    {
        if (!DemoDefault && (month is null ? !HasOther : Days(month.Value) == 0))
            throw new RuleViolation("tradeInsurance", 409);
    }
}
