using CroLedger.Domain;

namespace CroLedger.Application;

public sealed record FlatRateTaxFacts(DateOnly From, DateOnly To, decimal CashEur, decimal NonCashEur, decimal PaidTaxEur,
    FlatRateRelief Relief, string KprEvidence, string PaymentEvidence, bool Confirmed, string? ReliefEvidence = null,
    string? AdvancePaymentsVersion = null, decimal? HolderIncomeEur = null, string? DecisionEvidence = null);

public sealed record PosdFiler(string FirstName, string LastName, string Town, string Street, string HouseNumber,
    string ActivityName, string ActivityCode, string ActivityAddress);

public sealed record SavePosd(Guid Id, FlatRateTaxFacts Facts, PosdFiler Filer, Guid? CorrectsId = null);
public sealed record PosdFilingInput(DateOnly FiledOn, string Reference, AttachmentInput Acknowledgement);
public sealed record PosdFiling(DateOnly FiledOn, string Reference, string FileName, string Sha256);

public sealed record FlatRateTaxPreview(FlatRateTaxFacts Facts, decimal RecordedNonCashEur, IReadOnlyList<Guid> ReceiptIds,
    FlatRateAmounts Amounts, string Rules, bool CanSave, decimal RecordedCashEur = 0m,
    IReadOnlyList<Guid>? AdvancePaymentIds = null, int ProfileVersion = 0, ActivityRange[]? Periods = null,
    string? JointDigest = null);

public sealed record PosdReport(Guid Id, int Year, DateTimeOffset SavedAt, FlatRateTaxPreview Preview, PosdFiler Filer,
    string XmlSha256, PosdFiling? Filing, bool KprChanged = false, bool AdvancePaymentsChanged = false, Guid? CorrectsId = null);

public sealed record FlatRateTaxYear(int Year, decimal RecordedNonCashEur, IReadOnlyList<PosdReport> Reports, decimal RecordedCashEur,
    AdvancePaymentTotal? AdvancePayments, TradeYear Profile, TradePeriod? AnnualPeriod);
