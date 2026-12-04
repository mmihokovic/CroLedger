namespace CroLedger.Application;

public enum VatFlow { DomesticSale, DomesticPurchase, EuServiceSale, NonEuServiceSale, EuServicePurchase }

public sealed record EuServicePurchaseInput(Guid Id, string Name, string VatId, string Number, DateOnly IssueDate,
    DateOnly ReceivedOn, DateOnly TaxDate, DateOnly DueDate, decimal Net, decimal Rate, decimal Deductible,
    string ExpenseAccount, string Evidence, AttachmentInput Document);
public sealed record VatWorkpaperLine(Guid SourceId, string Number, DateOnly Date, string? PartnerVatId, VatFlow Flow,
    decimal Rate, decimal Net, decimal OutputVat, decimal DeductibleVat);
public sealed record VatReviewItem(Guid SourceId, string Number, string Reason);
public sealed record VatPartnerTotal(string VatId, decimal Services);
public sealed record VatWorkpaper(DateOnly From, DateOnly To, DateOnly NominalDueOn, IReadOnlyList<VatWorkpaperLine> Lines,
    IReadOnlyList<VatPartnerTotal> Zp, IReadOnlyList<VatPartnerTotal> PdvS, IReadOnlyList<VatReviewItem> Review,
    decimal OutputVat, decimal DeductibleVat, decimal Balance);
