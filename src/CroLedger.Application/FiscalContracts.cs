using CroLedger.Domain;

namespace CroLedger.Application;

public sealed record PostalAddress(string Street, string City, string PostalCode);
public sealed record ElectronicParty(string Name, string Oib, PostalAddress Address, string? VatId = null);
public sealed record ElectronicLine(string Name, string Unit, decimal Quantity, decimal UnitPrice, string Kpd, decimal VatRate);
public sealed record ElectronicDraft(Guid Id, string Number, DateOnly IssueDate, TimeOnly IssueTime, DateOnly SupplyDate,
    DateOnly DueDate, InvoiceAudience Audience, ElectronicParty Buyer, PostalAddress SupplierAddress,
    string OperatorOib, string OperatorName, string? BuyerReference, string? OrderReference, IReadOnlyList<ElectronicLine> Lines);
public sealed record VatBreakdown(string Category, decimal Rate, decimal Net, decimal Tax, string? Reason = null);
public sealed record ElectronicDocument(string Number, DateOnly IssueDate, DateOnly SupplyDate, DateOnly DueDate,
    string SupplierOib, string SupplierName, string BuyerOib, string BuyerName, string? BuyerVatId,
    decimal Net, decimal Tax, decimal Payable, IReadOnlyList<VatBreakdown> Vat);
public sealed record ElectronicIntake(Guid Id, DateOnly ReceivedOn, InvoiceAudience Audience, string ReceiptReference, AttachmentInput Document);
public sealed record DomesticRouteRequest(DateOnly Date, OpenItemKind Direction, InvoiceAudience Audience, bool Domestic,
    InvoicePaymentMethod Payment, bool Article39);
public sealed record DomesticRouteView(FiscalRoute Route, DateOnly? FiscalDeadline);
public sealed record FiscalEvidenceInput(Guid Id, FiscalAction Action, DateOnly EventOn, string Reference,
    string? Reason = null, Guid? BankLineId = null);
public sealed record FiscalEvidenceView(Guid Id, FiscalAction Action, DateOnly EventOn, DateOnly? DueOn,
    string Reference, string? Reason, Guid? BankLineId, string RecordedBy);
public sealed record FiscalTask(FiscalAction Action, DateOnly? DueOn);
public sealed record ElectronicInvoiceView(Guid Id, OpenItemKind Direction, FiscalRoute Route, ElectronicDocument Document,
    DateOnly? ReceivedOn, string Sha256, bool IsDemo, bool Posted, IReadOnlyList<FiscalEvidenceView> Evidence,
    IReadOnlyList<FiscalTask> Outstanding);
public sealed record ElectronicInvoicePage(IReadOnlyList<ElectronicInvoiceView> Items, bool HasNext);
public sealed record FiscalCollection(Guid Id, DateOnly Date, string Reference, decimal Amount);
public sealed record ElectronicPosting(DateOnly AccountingDate, decimal DeductibleVat, string? ExpenseAccount, DateOnly? VatDate = null);
public sealed record FiscalPayloadInput(FiscalAction Action, DateOnly? EventOn = null, string? Reason = null, Guid? BankLineId = null);
