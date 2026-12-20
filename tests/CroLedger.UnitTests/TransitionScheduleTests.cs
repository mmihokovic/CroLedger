using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class TransitionScheduleTests
{
    private static readonly DateOnly End = new(2026, 12, 31);

    [Fact]
    public void SeparatesReceiptTriggerFromVatRegistration()
    {
        DateOnly day = new(2026, 10, 14);
        var uk = TransitionSchedule.Propose(day, null, null, End, true);
        Assert.Equal(day.AddDays(8), uk.Rpo!.ProposedDue);
        Assert.Equal(new DateOnly(2026, 11, 1), uk.BooksFrom);
        Assert.Equal(new DateOnly(2026, 11, 30), uk.AssessmentBy);
        Assert.Null(uk.Ppdv);
        var domestic = TransitionSchedule.Propose(null, day, null, End, true);
        Assert.Equal(day.AddDays(1), domestic.VatFrom);
        Assert.Equal(day.AddDays(8), domestic.Ppdv!.EighthDay);
        Assert.Equal(day.AddDays(9), domestic.Rpo!.EighthDay);
        Assert.Equal(uk.BooksFrom, domestic.BooksFrom);
        var voluntary = TransitionSchedule.Propose(null, null, day, End, true);
        Assert.Null(voluntary.Ppdv);
        Assert.Equal(day, voluntary.LostOn);
        var mixed = TransitionSchedule.Propose(day.AddDays(-3), day, null, End, true);
        Assert.Equal(day.AddDays(-3), mixed.LostOn);
        Assert.Equal(day, mixed.Ppdv!.Trigger);
        Assert.Null(TransitionSchedule.Propose(null, day, null, End, false).Rpo);
    }

    [Fact]
    public void UsesFinalMonthAndRollsOnlyTheLastNotificationDay()
    {
        DateOnly day = new(2026, 12, 18);
        var december = TransitionSchedule.Propose(day, null, null, End, true);
        Assert.Equal(day, december.BooksFrom);
        Assert.Equal(new DateOnly(2027, 1, 1), december.AdvancesFrom);
        Assert.Equal(new DateOnly(2026, 12, 26), december.Rpo!.EighthDay);
        Assert.Equal(new DateOnly(2026, 12, 28), december.Rpo.ProposedDue);
        var earlier = TransitionSchedule.Propose(new(2026, 5, 5), null, null, new(2026, 5, 31), true);
        Assert.Equal(earlier.LostOn, earlier.BooksFrom);
        Assert.Equal(new DateOnly(2026, 6, 1), earlier.AdvancesFrom);
        Assert.Equal(new DateOnly(2027, 1, 4), NotificationDates.From(new(2026, 12, 24)).ProposedDue);
        Assert.Equal(new DateOnly(2026, 4, 7), NotificationDates.From(new(2026, 3, 29)).ProposedDue);
    }
}
