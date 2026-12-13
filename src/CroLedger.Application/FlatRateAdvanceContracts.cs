namespace CroLedger.Application;

public sealed record AdvanceAssessmentInput(Guid Id, int ExpectedVersion, DateOnly DueOn, decimal AmountEur, string Evidence);

public sealed record AdvanceAssessment(Guid Id, int Version, DateOnly DueOn, decimal AmountEur,
    string Evidence, DateTimeOffset RecordedAt, string RecordedBy);

public sealed record FlatRateAdvanceQuarter(int Number, DateOnly QuarterEnd, IReadOnlyList<AdvanceAssessment> Assessments,
    IReadOnlyList<FlatRateTaxPayment> Payments, decimal PaidEur, decimal? BalanceEur, bool Overdue);

public sealed record FlatRateAdvanceYear(int Year, IReadOnlyList<FlatRateAdvanceQuarter> Quarters, decimal PaidEur);

public sealed record AdvancePaymentTotal(decimal AmountEur, string Version, IReadOnlyList<Guid> PaymentIds);
