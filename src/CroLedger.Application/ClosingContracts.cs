using CroLedger.Domain;

namespace CroLedger.Application;

public sealed record FinancialAccount(string Account, FinancialGroup Group, string? Aop = null);
public sealed record TaxAdjustment(string Description, decimal Amount, bool Deduction, string Evidence);
public sealed record AnnualCloseInput(int Year, IReadOnlyList<FinancialAccount> Accounts, decimal RevenueForRate,
    decimal Advances, decimal? VerifiedBoundaryRate, decimal PrecedingLoss, IReadOnlyList<TaxAdjustment> Adjustments,
    string TaxEvidence, string InventoryEvidence, string ApprovalReference, string TaxExpenseAccount,
    string TaxPayableAccount, string RetainedAccount);
public sealed record FinancialLine(string Account, string Name, FinancialGroup Group, string? Aop, decimal Balance);
public sealed record ReconciliationVariance(string Account, string Kind, decimal Register, decimal Ledger);
public sealed record AnnualPreview(int Year, DateOnly AsOf, TrialBalance TrialBalance, IReadOnlyList<FinancialLine> FinancialLines,
    IReadOnlyList<string> MissingMappings, IReadOnlyList<ReconciliationVariance> Variances, IReadOnlyList<string> MissingStockCounts,
    int UnpostedBankLines, ProfitTaxAmounts? ProfitTax, decimal? ProfitAfterTax, decimal? LegalReserve,
    DateOnly StatisticalDueOn, DateOnly PublicDueOn);
public sealed record AnnualFilingInput(AnnualFilingPurpose Purpose, DateOnly AcceptedOn, string Reference, AttachmentInput Acknowledgement);
public sealed record AnnualFilingView(AnnualFilingPurpose Purpose, DateOnly AcceptedOn, string Reference, string FileName);
public sealed record AnnualCloseView(int Year, AnnualPreview Report, AnnualCloseInput Decisions, Guid? TaxJournalId,
    Guid? ClosingJournalId, Guid? ReserveJournalId, string ClosedBy, DateTimeOffset ClosedAt, IReadOnlyList<AnnualFilingView> Filings);
public sealed record ReserveAllocationInput(DateOnly Date, string ReserveAccount, string DecisionReference);
