namespace CroLedger.Application;

public enum PosdCreditMovementKind { Refund = 1, Reallocation = 2 }

public sealed record ConfirmPosdCredit(Guid Id, int ExpectedVersion, DateOnly AsOf, decimal AmountEur, string Evidence);

public sealed record PosdCreditConfirmation(Guid Id, int Version, DateOnly AsOf, decimal AmountEur, string Evidence,
    DateTimeOffset RecordedAt, string RecordedBy);

public sealed record PosdCreditMovementInput(Guid Id, PosdCreditMovementKind Kind, DateOnly BookedOn, decimal AmountEur,
    string PkkReference, string? Destination = null, string? BankReference = null);

public sealed record PosdCreditMovement(Guid Id, PosdCreditMovementKind Kind, DateOnly BookedOn, decimal AmountEur,
    string PkkReference, string? Destination, string? BankReference, DateTimeOffset RecordedAt, string RecordedBy,
    FlatRateTaxPaymentCorrection? Correction);

public sealed record PosdCreditBalance(IReadOnlyList<PosdCreditConfirmation> Confirmations,
    IReadOnlyList<PosdCreditMovement> Movements, decimal RemainingEur);
