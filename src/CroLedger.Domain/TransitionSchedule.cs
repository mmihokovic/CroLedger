namespace CroLedger.Domain;

public sealed record NotificationDates(DateOnly Trigger, DateOnly EighthDay, DateOnly ProposedDue)
{
    // ZUP 80-81. Count calendar days starting tomorrow, move only the final day.
    public static NotificationDates From(DateOnly trigger)
    {
        var due = trigger.AddDays(8);
        while (Fiscalisation.OfficeClosed(due)) due = due.AddDays(1);
        return new(trigger, trigger.AddDays(8), due);
    }
}

public sealed record TransitionSchedule(DateOnly? VatFrom, DateOnly? LostOn, DateOnly? BooksFrom,
    DateOnly? AdvancesFrom, DateOnly? AssessmentBy, NotificationDates? Rpo, NotificationDates? Ppdv)
{
    public const string Rules = "HR-O03A.2/2026-12-18";

    public static TransitionSchedule Propose(DateOnly? collected, DateOnly? domestic, DateOnly? registered,
        DateOnly periodEnd, bool flat)
    {
        var vat = registered ?? domestic?.AddDays(1);
        var lost = flat ? new[] { collected, vat }.Min() : null;
        var request = domestic is { } day && (registered == null || registered > day)
            ? NotificationDates.From(day) : null;
        if (lost is not { } change)
            return new(vat, null, null, null, null, null, request);
        var next = new DateOnly(change.Year, change.Month, 1).AddMonths(1);
        var finalMonth = change.Year == periodEnd.Year && change.Month == periodEnd.Month;
        return new(vat, change, finalMonth ? change : next, finalMonth ? periodEnd.AddDays(1) : next,
            next.AddMonths(1).AddDays(-1), NotificationDates.From(change), request);
    }
}
