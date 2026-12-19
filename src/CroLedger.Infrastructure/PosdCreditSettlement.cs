using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class FlatRateTaxPayments
{
    public async Task<PosdCreditConfirmation> ConfirmCredit(int year, Guid reportId, ConfirmPosdCredit input,
        string actor, CancellationToken ct)
    {
        FlatRateTax.ValidateYear(year);
        if (input.Id == Guid.Empty || input.ExpectedVersion < 0 || input.AsOf == default || input.AsOf > clock.Today)
            throw new RuleViolation("posdCreditAsOf");
        if (input.AmountEur < 0m || !DoubleEntry.IsMoney(input.AmountEur))
            throw new RuleViolation("posdCreditOpeningAmount");
        var evidence = Validation.Require(input.Evidence, 250, "posdCreditEvidence");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        var existing = await db.PosdCreditConfirmations.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Id, ct);
        if (existing is not null)
        {
            if (existing.Year != year || existing.PosdReportId != reportId || existing.Version - 1 != input.ExpectedVersion ||
                existing.AsOf != input.AsOf || existing.AmountEur != input.AmountEur || existing.Evidence != evidence)
                throw new RuleViolation("posdCreditConflict", 409);
            return CreditConfirmation(existing);
        }

        await RequireApplicableFiling(year, reportId, "posdCreditUnavailable", ct);
        var latest = await CurrentCredit(reportId, ct);
        if ((latest?.Version ?? 0) != input.ExpectedVersion)
            throw new RuleViolation("posdCreditChanged", 409);
        var movements = ActiveCreditMovements(reportId);
        if (await movements.AnyAsync(row => row.PaidOn < input.AsOf, ct) ||
            await movements.SumAsync(row => row.AmountEur, ct) > input.AmountEur)
            throw new RuleViolation("posdCreditOpeningConflictsWithMovements", 409);

        var record = new PosdCreditConfirmationRecord
        {
            Id = input.Id, PosdReportId = reportId, Year = year, Version = input.ExpectedVersion + 1,
            AsOf = input.AsOf, AmountEur = input.AmountEur, Evidence = evidence, RecordedAt = clock.Now, RecordedBy = actor
        };
        db.PosdCreditConfirmations.Add(record);
        await db.RequireOpenYear(year, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return CreditConfirmation(record);
    }

    public async Task<PosdCreditMovement> RecordCreditMovement(int year, Guid reportId, PosdCreditMovementInput input,
        string actor, CancellationToken ct)
    {
        FlatRateTax.ValidateYear(year);
        if (input.Id == Guid.Empty || input.Kind is not (PosdCreditMovementKind.Refund or PosdCreditMovementKind.Reallocation))
            throw new RuleViolation("posdCreditMovementInvalid");
        if (input.BookedOn == default || input.BookedOn > clock.Today)
            throw new RuleViolation("posdCreditBookedOn");
        if (input.AmountEur <= 0m || !DoubleEntry.IsMoney(input.AmountEur))
            throw new RuleViolation("advanceAmount");
        var pkkReference = Validation.Require(input.PkkReference, 250, "advancePkkReference");
        var referenceKey = pkkReference.ToUpperInvariant();
        var destination = Validation.Optional(input.Destination, 250, "posdCreditDestination");
        var bankReference = Validation.Optional(input.BankReference, 250, "advanceBankReference");
        if (input.Kind == PosdCreditMovementKind.Reallocation && destination is null)
            throw new RuleViolation("posdCreditDestination");
        if ((input.Kind == PosdCreditMovementKind.Refund && destination is not null) ||
            (input.Kind == PosdCreditMovementKind.Reallocation && bankReference is not null))
            throw new RuleViolation("posdCreditMovementInvalid");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        var existing = await db.TaxPayments.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Id, ct);
        if (existing is not null)
        {
            if (existing.Year != year || existing.PosdReportId != reportId || existing.CreditMovementKind != input.Kind ||
                existing.PaidOn != input.BookedOn || existing.AmountEur != input.AmountEur || existing.PkkReference != pkkReference ||
                existing.BankReference != bankReference || existing.Destination != destination)
                throw new RuleViolation("posdCreditConflict", 409);
            return CreditMovement(existing);
        }

        await RequireApplicableFiling(year, reportId, "posdCreditUnavailable", ct);
        await RequireUnusedReference(referenceKey, ct);
        var opening = await CurrentCredit(reportId, ct) ?? throw new RuleViolation("posdCreditConfirmFirst", 409);
        if (input.BookedOn < opening.AsOf)
            throw new RuleViolation("posdCreditMovementBeforeOpening", 409);
        var used = await ActiveCreditMovements(reportId).SumAsync(row => row.AmountEur, ct);
        if (input.AmountEur > opening.AmountEur - used)
            throw new RuleViolation("posdCreditInsufficient", 409);

        var record = new FlatRateTaxPaymentRecord
        {
            Id = input.Id, Year = year, PosdReportId = reportId, CreditMovementKind = input.Kind, PaidOn = input.BookedOn,
            AmountEur = input.AmountEur, PkkReference = pkkReference, PkkReferenceKey = referenceKey,
            Destination = destination, BankReference = bankReference, RecordedAt = clock.Now, RecordedBy = actor
        };
        db.TaxPayments.Add(record);
        await db.RequireOpenYear(year, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return CreditMovement(record);
    }

    public async Task<PosdCreditMovement> CorrectCreditMovement(int year, Guid reportId, Guid movementId,
        FlatRateTaxPaymentCorrectionInput input, string actor, CancellationToken ct)
    {
        FlatRateTax.ValidateYear(year);
        var record = await CorrectPosting(year, null, reportId, movementId, creditMovement: true,
            "posdCreditMovementNotFound", input, actor, ct);
        return CreditMovement(record);
    }

    private Task<PosdCreditConfirmationRecord?> CurrentCredit(Guid reportId, CancellationToken ct) =>
        db.PosdCreditConfirmations.AsNoTracking().Where(row => row.PosdReportId == reportId)
            .OrderByDescending(row => row.Version).FirstOrDefaultAsync(ct);

    private IQueryable<FlatRateTaxPaymentRecord> ActiveCreditMovements(Guid reportId) =>
        db.TaxPayments.AsNoTracking().Where(row => row.PosdReportId == reportId &&
            row.CreditMovementKind != null && row.CorrectionJson == null);

    private static PosdCreditBalance? CreditBalance(IEnumerable<PosdCreditConfirmationRecord> confirmations,
        IEnumerable<FlatRateTaxPaymentRecord> postings)
    {
        var versions = confirmations.Select(CreditConfirmation).ToArray();
        if (versions.Length == 0)
            return null;
        var entries = postings.Where(row => row.CreditMovementKind is not null).Select(CreditMovement).ToArray();
        var used = entries.Where(entry => entry.Correction is null).Sum(entry => entry.AmountEur);
        return new(versions, entries, versions[0].AmountEur - used);
    }

    private static PosdCreditConfirmation CreditConfirmation(PosdCreditConfirmationRecord row) =>
        new(row.Id, row.Version, row.AsOf, row.AmountEur, row.Evidence, row.RecordedAt, row.RecordedBy);

    private static PosdCreditMovement CreditMovement(FlatRateTaxPaymentRecord row) =>
        new(row.Id, row.CreditMovementKind!.Value, row.PaidOn, row.AmountEur, row.PkkReference, row.Destination,
            row.BankReference, row.RecordedAt, row.RecordedBy, Correction(row));
}
