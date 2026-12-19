using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class TradeLimitsTests
{
    [Theory]
    [InlineData(5399999, LimitStatus.Below)]
    [InlineData(5400000, LimitStatus.Near)]
    [InlineData(5999999, LimitStatus.Near)]
    [InlineData(6000000, LimitStatus.Reached)]
    [InlineData(6000001, LimitStatus.Exceeded)]
    public void UsesActualAmountsAndAnInclusiveBoundary(int cents, LimitStatus expected)
    {
        foreach (var year in new[] { 2025, 2026, 2027 })
        {
            DateOnly day = new(year, 10, 14);
            var view = TradeLimits.Measure(TradeLimits.ReceiptLimit(year), [(day, cents / 100m)]);
            Assert.Equal(expected, view.Status);
            Assert.Equal(Math.Max(60_000m - cents / 100m, 0), view.RemainingEur);
            Assert.Equal(Math.Max(cents / 100m - 60_000m, 0), view.ExcessEur);
            Assert.Equal(expected == LimitStatus.Exceeded ? day : (DateOnly?)null, view.ExceededOn);
        }
        Assert.Throws<RuleViolation>(() => TradeLimits.VatLimit(2028));
    }

    [Fact]
    public void GroupsByEffectiveDateAndRetainsAnEarlierVatCrossingAfterAnAdjustment()
    {
        DateOnly first = new(2026, 9, 6), crossing = new(2026, 10, 14);
        var reading = TradeLimits.Measure(TradeLimits.VatLimit(2026), [
            (crossing, 125m), (crossing.AddDays(1), -105m), (first, 59_800m), (crossing, 175m)]);
        Assert.Equal(crossing, reading.ExceededOn);
        Assert.Equal(59800m, reading.BeforeEur);
        Assert.Equal(300m, reading.DayEur);
        Assert.Equal(59995m, reading.TotalEur);
        Assert.Equal(new DateOnly(2026, 11, 1), TradeLimits.ProposedBooksFrom(crossing));
        DateOnly last = new(2026, 12, 18);
        Assert.Equal(last, TradeLimits.ProposedBooksFrom(last));
    }
}
