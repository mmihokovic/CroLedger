using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class StatementContinuityTests
{
    [Fact]
    public void AdjacentStatementsRequireEvidenceAndReconcileToTheCent()
    {
        var day = new DateOnly(2026, 1, 1);
        var first = new BalanceWindow(day, day.AddDays(9), 5000m, 5100m, "a");
        var second = new BalanceWindow(day.AddDays(10), day.AddDays(19), 5100m, 5050m, "b");
        BalanceCheck Check(params BalanceWindow[] windows) => StatementContinuity.Check(windows,
            [(day.AddDays(2), 100m), (day.AddDays(13), -50m)], [(day, 5000m)], false);
        var result = Check(first, second);
        Assert.Empty(result.Issues);
        Assert.Equal(50m, result.Movement);
        Assert.Equal(5050m, result.Expected);
        Assert.Equal(0m, Check(second, first).Difference);
        Assert.Equal(-0.01m, Check(first, second with { Closing = 5049.99m }).Difference);
        Assert.Contains(Check(first, second with { From = day.AddDays(11) }).Issues, i => i.Code == "gap");
        Assert.Contains(Check(first, second with { From = day.AddDays(8) }).Issues, i => i.Code == "overlap");
        Assert.Contains(Check(first with { From = null, To = null }).Issues, i => i.Code == "unknownPeriod");
        Assert.Contains(Check(first with { Closing = null }).Issues, i => i.Code == "unknownBalance");
        Assert.Null(StatementContinuity.Check([first], [], [], true).Expected);
        Assert.Null(StatementContinuity.Check([], [], [], false).Expected);
    }
}
