namespace CroLedger.Application;

public sealed record RevolutStatementInput(string Csv);
public sealed record RevolutImportResult(int Imported, int Duplicates, int Skipped, DateOnly? LatestReceiptDate);
public sealed record RevolutMatchInput(Guid InvoiceId, decimal EuroPerUnit, DateOnly RateDate, string RateEvidence,
    bool ConfirmedCustomerPayment);
public sealed record RevolutInvoice(Guid Id, string Number, string Customer, DateOnly IssueDate, decimal OutstandingGbp,
    bool MatchesReference, bool Historical = false);

public sealed record RevolutTransactionView(Guid Id, string TransactionId, DateOnly ReceivedOn, string Type,
    string? Description, string? Reference, decimal AmountGbp, decimal FeeGbp, decimal? TotalGbp, bool EligibleForMatch,
    Guid? InvoiceId, Guid? HistoricalInvoiceId = null, decimal? RemainingGbp = null);
