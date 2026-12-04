using CroLedger.Domain;

namespace CroLedger.Application;

public sealed record AccountView(string Code, string Name, AccountPurpose Purpose);
public sealed record AccountInput(string Code, string Name);
public sealed record CompanyBooksView(DateOnly? OpenedOn, IReadOnlyList<AccountView> Accounts, decimal PaidCapital);

public sealed record OpeningItemInput(string Partner, string PartnerIdentifier, string Number, DateOnly DocumentDate,
    DateOnly DueDate, string Currency, decimal Amount);
public sealed record OpeningLineInput(string Account, decimal Debit, decimal Credit, OpeningItemInput? OpenItem = null);
public sealed record OpenBooksInput(DateOnly Date, string Reference, IReadOnlyList<OpeningLineInput> Lines);

public sealed record AttachmentInput(string Name, byte[] Content);
public sealed record ExternalReceipt(InvoiceAudience Audience, InvoicePaymentMethod Payment, bool Article39,
    string Jir, string Zki, string? ClearingAccount = null);

public sealed record CompanyInvoiceInput(Guid Id, OpenItemKind Kind, string Partner, string? PartnerOib,
    string Number, DateOnly DocumentDate, DateOnly AccountingDate, DateOnly DueDate, string Description,
    decimal NetAmount, decimal VatAmount, decimal DeductibleVat, string? ExpenseAccount,
    string ChannelReference, AttachmentInput Document, string? FiscalisationReference = null, DateOnly? ReceivedOn = null,
    decimal? VatRate = null, DateOnly? VatDate = null, ExternalReceipt? Receipt = null);

public sealed record OpenItemView(Guid Id, OpenItemKind Kind, string Partner, string PartnerIdentifier, string Number,
    DateOnly DocumentDate, DateOnly AccountingDate, DateOnly DueDate, string Currency, decimal Amount, decimal OriginalEuro,
    decimal OpenAmount, decimal OpenEuro, Guid? InvoiceId, string? DocumentName, string? ChannelReference,
    string? FiscalisationReference, DateOnly? ReceivedOn, decimal? NetEuro, decimal? VatEuro, decimal? DeductibleVatEuro);

public sealed record StatementInput(string Reference, decimal OpeningBalance, decimal ClosingBalance, string Csv);
public sealed record StatementSummary(Guid Id, string Reference, DateOnly FirstDate, DateOnly LastDate,
    decimal OpeningBalance, decimal ClosingBalance, int LineCount, int PostedCount, decimal PostedMovement);
public sealed record StatementView(StatementSummary Summary, IReadOnlyList<BankLineView> Lines);
public sealed record BankLineView(Guid Id, string TransactionId, DateOnly Date, decimal Amount, string Reference, Guid? EntryId);
public sealed record AllocationInput(Guid ItemId, decimal DocumentAmount, decimal EuroAmount);
public sealed record BankMatchInput(IReadOnlyList<AllocationInput> Allocations, string? OffsetAccount, string? Note);

public sealed record AdjustmentInput(Guid Id, DateOnly Date, string Reference, string Description, IReadOnlyList<BookLine> Lines);
public sealed record ReverseAdjustmentInput(DateOnly Date, string Reason);
public sealed record LedgerEntryView(Guid Id, EntryKind Kind, Guid SourceId, DateOnly Date, string Reference,
    string Description, string PostedBy, DateTimeOffset PostedAt, IReadOnlyList<BookLine> Lines);

public sealed record TrialBalanceLine(string Account, string Name, decimal OpeningDebit, decimal OpeningCredit,
    decimal Debit, decimal Credit, decimal ClosingDebit, decimal ClosingCredit);
public sealed record TrialBalance(DateOnly From, DateOnly To, IReadOnlyList<TrialBalanceLine> Lines, TrialBalanceLine Totals);

public sealed record CompanyUserView(Guid Id, string Username, bool Active);
public sealed record CompanyUserInput(string Username, string Password);
