using CroLedger.Domain;

namespace CroLedger.Application;

public sealed record TaxpayerDetails(
    string Name, string Address, string Oib, VatStatus VatStatus, string Email,
    string Iban, string Bic, string Series, int FirstNumber, string Currency, string Language, int PaymentTermsDays,
    string? VatIdentifier = null, TaxpayerForm Form = TaxpayerForm.Obrt, CompanyProfile? Company = null,
    GbpBankDetails? GbpBank = null);

public enum GbpPaymentRoute { Local, Swift }

public sealed record GbpBankDetails(string Beneficiary, string? SortCode = null, string? AccountNumber = null,
    string? Iban = null, string? Bic = null, string? CorrespondentBic = null);

public sealed record CompanyProfile(
    string RegisteredSeat, string RegistryCourt, string RegistryNumber, string Directors,
    string BankName, string BankSeat, decimal ShareCapital, decimal PaidCapital);

public sealed record CustomerDetails(
    string Name, string Address, string BillingCountry, string? TaxEstablishment, CustomerKind Kind,
    string? BusinessIdentifier, string? VatIdentifier, string Currency, string Language, int PaymentTermsDays,
    string? EurAccount = null, string? GbpAccount = null);

public sealed record CustomerView(Guid Id, CustomerDetails Details);

public sealed record DraftInput(
    Guid CustomerId, string Currency, string Language, DateOnly ServiceDate, int PaymentTermsDays,
    CroatianVatScope VatScope, string? ServiceRecipientCountry, string? LegalNote, IReadOnlyList<InvoiceLine> Lines,
    bool GeneralRuleServices = false, CrossBorderVatTreatment VatTreatment = CrossBorderVatTreatment.Unconfirmed,
    InvoiceExchangeRate? ExchangeRate = null, InvoiceExchangeRate? AccountingRate = null, string? VatVerification = null,
    GbpPaymentRoute? GbpPaymentRoute = null, DateOnly? DueDate = null, string? PaymentAccount = null);

public sealed record InvoiceExchangeRate(decimal? EuroPerUnit, DateOnly? EffectiveOn, string? Evidence);

public sealed record UpdateDraft(int Version, DraftInput Draft);
public sealed record IssueInvoice(int Version, string? ExpectedNumber = null);
public sealed record CreditInvoice(string Reason, InvoiceExchangeRate? ExchangeRate = null);

public sealed record InvoiceSummary(
    Guid Id, string? Number, string CustomerName, InvoiceStatus Status, string Currency, decimal Total,
    decimal Paid, PaymentStatus? PaymentStatus, DateOnly? IssueDate, DateOnly? DueDate, DateTimeOffset CreatedAt, decimal Adjusted = 0)
{
    public decimal Open => Status == InvoiceStatus.Issued ? Math.Max(0, Total - Paid - Adjusted) : 0;
}

public sealed record InvoiceView(
    InvoiceSummary Summary, int Version, DraftInput Draft, InvoiceTotals Totals, InvoiceRoute Route,
    Guid? RelatedInvoiceId, string? DocumentSha256, IReadOnlyList<PaymentView> Payments, decimal? EuroTotal = null,
    string? ProposedNumber = null);

public sealed record InvoiceDocument(
    bool IsDemo, TaxpayerDetails Supplier, CustomerDetails Customer, DraftInput Draft, InvoiceTotals Totals,
    string? Number, DateOnly? IssueDate, DateOnly? DueDate, string? OriginalNumber = null, string? CreditReason = null,
    decimal? EuroTotal = null);

public sealed record PaymentInput(
    Guid Id, DateOnly ReceivedOn, decimal Amount, decimal? EuroPerUnit, DateOnly? RateDate,
    string? RateEvidence, ReceiptTreatment Treatment, string? ExclusionReason, string BankReference);

public sealed record PaymentView(
    Guid Id, Guid InvoiceId, string InvoiceNumber, string CustomerName, string Currency, decimal Amount,
    DateOnly ReceivedOn, decimal EuroPerUnit, decimal EuroAmount, DateOnly? RateDate, string? RateEvidence,
    ReceiptTreatment Treatment, string? ExclusionReason, string BankReference, DateTimeOffset RecordedAt, ReceiptReversal? Reversal = null);

public sealed record AnnualReceipts(int Year, decimal RecordedTurnoverEur, decimal? ThresholdEur, IReadOnlyList<PaymentView> Payments);
public sealed record ThresholdInput(decimal ThresholdEur);
public sealed record CurrencyBalance(string Currency, decimal Outstanding);
public sealed record Dashboard(IReadOnlyList<CurrencyBalance> Balances, IReadOnlyList<PaymentView> RecentPayments);
public sealed record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, int Total);
public sealed record PdfDownload(string Name, byte[] Content);

public interface IInvoicePdf
{
    byte[] Render(InvoiceDocument document);
}
