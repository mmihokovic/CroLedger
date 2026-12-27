using CroLedger.Domain;

namespace CroLedger.Application;

public enum TaxCalendarKind { Advance, MonthlyContribution, AnnualContribution, PosdFiling, PosdDifference, PosdCredit }
public enum TaxCalendarDateBasis { QuarterEnd, Regulation, Law, Confirmed, DateOfFiling }
public enum TaxCalendarStatus
{
    Planned, Open, DueToday, Overdue, Settled, Filed, ToConfirm, ToReconcile, ReviewFilings, CreditAvailable, CreditCleared
}

public sealed record TaxCalendarEntry(
    TaxCalendarKind Kind, int? Period, DateOnly? DueOn, TaxCalendarDateBasis? DateBasis, TaxCalendarStatus Status,
    decimal? AssessedEur = null, decimal? OutstandingEur = null, string? Evidence = null,
    ContributionAmounts? OutstandingContributions = null, DateOnly? ReconciledOn = null,
    DateOnly? FiledOn = null, string? FilingReference = null, decimal? CreditRemainingEur = null, decimal? PaidEur = null);

public sealed record ConfirmPosdDeadline(Guid Id, int ExpectedVersion, DateOnly DueOn, string Evidence);

public sealed record PosdDeadlineConfirmation(Guid Id, int Version, DateOnly DueOn, string Evidence,
    DateTimeOffset RecordedAt, string RecordedBy);

public sealed record TaxCalendarYear(int Year, bool HasPosdWorkflow, IReadOnlyList<TaxCalendarEntry> Entries,
    IReadOnlyList<PosdDeadlineConfirmation> ConfirmedDeadlines);
