using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class ConversionTests
{
    private static readonly TradePeriod Flat = new(new(2026, 1, 1), new(2026, 12, 31), TradeRegime.FlatRate,
        TradeState.Active, TradeInsurance.MainActivity, false, VatStatus.OutsideRegister, null, FlatRateRelief.None,
        "Software", "Office", "Zagreb", "Synthetic");

    [Fact]
    public void DecemberBoundaryAndLaterVatLeaveOriginalAndNextProfileIntact()
    {
        var next = Flat with { From = new(2027, 1, 1), To = new(2027, 12, 31) };
        var original = new TradeTimeline([Flat, next], null);
        var books = new DateOnly(2026, 12, 14);
        var result = TradeConversion.Split(original, books, books.AddDays(1));
        result.Validate("12345678901");
        Assert.Equal(2, original.Periods.Length);
        Assert.Equal(books.AddDays(-1), result.Periods[0].To);
        Assert.Equal(TradeRegime.Income, result.Periods[1].Regime);
        Assert.Equal(books, result.Periods[1].To);
        Assert.Equal(VatStatus.OutsideRegister, result.Periods[1].VatStatus);
        Assert.Equal(VatStatus.Registered, result.Periods[2].VatStatus);
        Assert.Equal(next, result.Periods[3]);
        Assert.Equal(result.Periods[0], Assert.Single(TradeConversion.Assessment(new(2026, 2, false, result.Periods), books).Periods));
    }

    [Fact]
    public void RejectsUncoveredDatesAndJointActivityButRetainsSuspension()
    {
        var books = new DateOnly(2026, 11, 1);
        var first = Flat with { To = new(2026, 11, 30) };
        Assert.Throws<RuleViolation>(() => TradeConversion.Split(new([first], null), books, null));
        Assert.Throws<RuleViolation>(() => TradeConversion.Split(new([Flat with { Joint = true }], null), books, null));
        var last = Flat with { From = new(2026, 12, 1), State = TradeState.Suspended };
        var result = TradeConversion.Split(new([first, last], null), books, null);
        Assert.Equal(TradeState.Suspended, result.Periods[^1].State);
        Assert.Equal(TradeRegime.Income, result.Periods[^1].Regime);
    }
}
