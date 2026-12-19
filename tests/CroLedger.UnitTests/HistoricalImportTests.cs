using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class HistoricalImportTests
{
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
