using CroLedger.Domain;

namespace CroLedger.Application;

public enum ReceiptChannel { Cash, NonCash }

public sealed record StandaloneReceiptInput(Guid Id, DateOnly ReceivedOn, ReceiptChannel Channel, string Currency,
    decimal Amount, string DocumentNumber, string Description, string Reference, ReceiptTreatment Treatment,
    string? ExclusionReason = null, decimal? EuroPerUnit = null, DateOnly? RateDate = null, string? RateEvidence = null);

public sealed record ReceiptReversalInput(Guid Id, string Reference, string Reason);
public sealed record ReceiptReversal(Guid Id, string Reference, string Reason, DateTimeOffset RecordedAt, string RecordedBy);

public sealed record KprEntry(Guid Id, Guid? InvoiceId, DateOnly ReceivedOn, ReceiptChannel Channel, string DocumentNumber,
    string Description, string Reference, string Currency, decimal Amount, decimal EuroPerUnit, decimal EuroAmount,
    DateOnly? RateDate, string? RateEvidence, ReceiptTreatment Treatment, string? ExclusionReason,
    DateTimeOffset RecordedAt, ReceiptReversal? Reversal, string? RecordedBy = null)
{
    public bool Included => Treatment == ReceiptTreatment.Turnover && Reversal is null;
}

public sealed record KprDay(DateOnly Date, decimal CashEur, decimal NonCashEur)
{
    public decimal TotalEur => CashEur + NonCashEur;
}

public sealed record KprYear(int Year, decimal CashEur, decimal NonCashEur, decimal? ThresholdEur,
    IReadOnlyList<KprDay> Days, IReadOnlyList<KprEntry> Entries)
{
    public decimal TotalEur => CashEur + NonCashEur;
}
