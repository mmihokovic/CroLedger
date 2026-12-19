using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class FlatRateTaxPayments
{
    public async Task<PosdFilingReview> ConfirmFilingReview(int year, ConfirmPosdFilingReview input, string actor, CancellationToken ct)
    {
        FlatRateTax.ValidateYear(year);
        if (input.Id == Guid.Empty || input.ExpectedVersion < 0 ||
            input.ReviewedReportIds is not { Count: >= 2 } ids ||
            !ids.Contains(input.ReportId) || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Count)
            throw new RuleViolation("posdFilingReviewSelection");
        if (input.ConfirmedOn == default || input.ConfirmedOn > clock.Today)
            throw new RuleViolation("posdFilingReviewDate");
        if (input.DueOn == DateOnly.MinValue)
            throw new RuleViolation("posdFilingReviewDueOn");
        var evidence = Validation.Require(input.Evidence, 250, "posdFilingReviewEvidence");
        var reviewed = ids.Order().ToArray();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        var existing = await db.PosdFilingReviews.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Id, ct);
        if (existing is not null)
        {
            if (existing.Year != year || existing.Version - 1 != input.ExpectedVersion || existing.ReportId != input.ReportId ||
                existing.ConfirmedOn != input.ConfirmedOn || existing.Evidence != evidence || existing.DueOn != input.DueOn ||
                !existing.ReviewedReportIds.SequenceEqual(reviewed))
                throw new RuleViolation("posdFilingReviewConflict", 409);
            return FilingReview(existing);
        }

        var filings = await FlatRateTaxReports.FiledForYear(db, year, ct);
        if (!MatchesFilings(filings, reviewed))
            throw new RuleViolation("posdFilingReviewFilingsChanged", 409);
        var selected = filings.Single(report => report.Id == input.ReportId);
        if (input.ConfirmedOn < filings.Max(report => report.Filing!.FiledOn))
            throw new RuleViolation("posdFilingReviewDate");
        if (input.DueOn is not null && selected.Preview.Amounts.ToPayEur <= 0m)
            throw new RuleViolation("posdFilingReviewDueOn");
        var current = await FilingReviews(year).FirstOrDefaultAsync(ct);
        if ((current?.Version ?? 0) != input.ExpectedVersion)
            throw new RuleViolation("posdFilingReviewChanged", 409);

        var record = new PosdFilingReviewRecord
        {
            Id = input.Id, Year = year, Version = input.ExpectedVersion + 1, ReportId = input.ReportId,
            ReviewedReportIds = reviewed, ConfirmedOn = input.ConfirmedOn, Evidence = evidence, DueOn = input.DueOn,
            RecordedAt = clock.Now, RecordedBy = actor
        };
        db.PosdFilingReviews.Add(record);
        await db.RequireOpenYear(year, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return FilingReview(record);
    }

    private async Task<PosdReport> RequireApplicableFiling(int year, Guid reportId, string missing, CancellationToken ct)
    {
        var filings = await FlatRateTaxReports.FiledForYear(db, year, ct);
        if (filings.Count > 1)
        {
            var latest = await FilingReviews(year).FirstOrDefaultAsync(ct);
            var active = ActiveFilingReview(filings, latest) ?? throw new RuleViolation("posdSettlementReviewFilings", 409);
            if (active.ReportId != reportId)
                throw new RuleViolation("posdFilingNotSelected", 409);
        }
        return filings.SingleOrDefault(report => report.Id == reportId) ?? throw new RuleViolation(missing, 409);
    }

    private IQueryable<PosdFilingReviewRecord> FilingReviews(int year) =>
        db.PosdFilingReviews.AsNoTracking().Where(row => row.Year == year).OrderByDescending(row => row.Version);

    internal static PosdFilingReviewRecord? ActiveFilingReview(IReadOnlyList<PosdReport> filings, PosdFilingReviewRecord? latest) =>
        latest is not null && MatchesFilings(filings, latest.ReviewedReportIds) ? latest : null;

    private static bool MatchesFilings(IReadOnlyList<PosdReport> filings, IReadOnlyList<Guid> reviewed) =>
        filings.Count == reviewed.Count && filings.Select(report => report.Id).Order().SequenceEqual(reviewed);

    private static PosdFilingReview FilingReview(PosdFilingReviewRecord row) =>
        new(row.Id, row.Version, row.ReportId, row.ReviewedReportIds, row.ConfirmedOn, row.Evidence, row.DueOn,
            row.RecordedAt, row.RecordedBy);
}
