using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class HistoricalImportTests
{
    [Fact]
    public void NumberingSeparatesExternalSeriesAndNeverRewinds()
    {
        var choices = HistoricalNumbering.Choices(2026, "A", 0, ["SYN-12", "23-1-1", "12-1-1", "2026-A-000003"], null);
        Assert.Equal("24-1-1", choices.Single(c => c.Suffix == "-1-1").Next);
        Assert.Equal("2026-A-000004", choices.Single(c => c.Suffix == "").Next);
        Assert.Equal("41-1-1", Assert.Single(HistoricalNumbering.Choices(2026, "A", 40, ["23-1-1", "2-1-2"], "-1-1")).Next);
        Assert.Empty(HistoricalNumbering.Choices(2026, "A", 0, ["999999-1-1"], null));
    }

    [Fact]
    public void PriorSettlementsKeepDifferencesOpenAndRespectCutover()
    {
        DateOnly issued = new(2025, 12, 22), start = new(2026, 2, 1);
        var payment = new HistoricalSettlement(new(2026, 1, 8), 3999, "Synthetic bank line");
        Assert.Equal(1, 4000 - HistoricalSettlement.Paid(issued, start, 4000, [payment]));
        Assert.Equal(0, HistoricalSettlement.Paid(issued, start, 4000, []));
        foreach (var bad in new[] { payment with { On = start }, payment with { On = issued.AddDays(-1) },
            payment with { Amount = 4001 }, payment with { Evidence = " " }, payment with { Amount = 1.001m } })
            Assert.Throws<RuleViolation>(() => HistoricalSettlement.Paid(issued, start, 4000, [bad]));
        var part = payment with { Amount = 10 };
        Assert.Throws<RuleViolation>(() => HistoricalSettlement.Paid(issued, start, 4000, [part, part]));
    }
}
