namespace CroLedger.Application;

public sealed record FlatRateTaxPaymentInput(Guid Id, DateOnly PaidOn, decimal AmountEur, string PkkReference,
    string? BankReference = null);

public sealed record FlatRateTaxPaymentCorrectionInput(Guid Id, string Reason);

public sealed record FlatRateTaxPaymentCorrection(Guid Id, string Reason, DateTimeOffset RecordedAt, string RecordedBy);

public sealed record FlatRateTaxPayment(Guid Id, DateOnly PaidOn, decimal AmountEur, string PkkReference,
    string? BankReference, DateTimeOffset RecordedAt, string RecordedBy, FlatRateTaxPaymentCorrection? Correction);

public sealed record PosdSettlement(Guid ReportId, DateOnly FiledOn, string FilingReference, decimal AmountDueEur,
    decimal PaidEur, decimal? OutstandingEur, IReadOnlyList<FlatRateTaxPayment> Payments, decimal OverpaidEur = 0m,
    PosdCreditBalance? Credit = null);

public sealed record ConfirmPosdFilingReview(Guid Id, int ExpectedVersion, Guid ReportId,
    IReadOnlyList<Guid> ReviewedReportIds, DateOnly ConfirmedOn, string Evidence, DateOnly? DueOn = null);

public sealed record PosdFilingReview(Guid Id, int Version, Guid ReportId, IReadOnlyList<Guid> ReviewedReportIds,
    DateOnly ConfirmedOn, string Evidence, DateOnly? DueOn, DateTimeOffset RecordedAt, string RecordedBy);

public sealed record PosdSettlementYear(int Year, IReadOnlyList<PosdSettlement> Filings,
    PosdFilingReview? ActiveReview, IReadOnlyList<PosdFilingReview> FilingReviews)
{
    public Guid? ApplicableReportId => Filings.Count == 1 ? Filings[0].ReportId : ActiveReview?.ReportId;
}
