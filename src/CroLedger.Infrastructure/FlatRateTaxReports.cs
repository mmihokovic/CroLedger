using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class FlatRateTaxReports(CroLedgerDb db, BusinessDirectory directory, ReceiptService receipts,
    FlatRateAdvances advances, BusinessClock clock, InstallationMode mode)
{
    public async Task<FlatRateTaxYear> GetYear(int year, CancellationToken ct)
    {
        FlatRateTax.ValidateYear(year);
        var book = await receipts.Kpr(year, ct);
        var sources = book.Entries.Where(row => row.Included).Select(row => row.Id).ToHashSet();
        var snapshots = await db.FlatRateReports.AsNoTracking().Where(row => row.Year == year)
            .OrderByDescending(row => row.SavedAt).ThenByDescending(row => row.Id)
            .Select(row => new { row.SnapshotJson, row.FilingJson }).ToListAsync(ct);
        var paid = await advances.Paid(year, ct);
        var reports = snapshots.Select(row => Report(row.SnapshotJson, row.FilingJson))
            .Select(report => report with
            {
                KprChanged = !sources.SetEquals(report.Preview.ReceiptIds),
                AdvancePaymentsChanged = report.Preview.Facts.AdvancePaymentsVersion is { } version && version != paid?.Version
            }).ToList();
        var profile = await directory.FlatAssessment(year, ct);
        return new(year, book.NonCashEur, reports, book.CashEur, paid, profile, profile.AnnualPeriod());
    }

    internal static async Task<IReadOnlyList<PosdReport>> FiledForYear(CroLedgerDb db, int year, CancellationToken ct)
    {
        var snapshots = await db.FlatRateReports.AsNoTracking().Where(row => row.Year == year && row.FilingJson != null)
            .Select(row => new { row.SnapshotJson, row.FilingJson }).ToListAsync(ct);
        return snapshots.Select(row => Report(row.SnapshotJson, row.FilingJson)).OrderBy(report => report.Filing!.FiledOn)
            .ThenBy(report => report.SavedAt).ThenBy(report => report.Id).ToArray();
    }

    public async Task<FlatRateTaxPreview> Preview(int year, FlatRateTaxFacts facts, CancellationToken ct)
    {
        var confirmed = Confirm(facts);
        FlatRateTax.ValidateYear(year);
        var profile = await directory.FlatAssessment(year, ct);
        var periods = profile.ActivityRanges();
        var amounts = FlatRateTax.Calculate(year, facts.From, facts.To, facts.CashEur, facts.NonCashEur, facts.PaidTaxEur,
            facts.Relief, periods.Length > 1 ? periods : null);
        profile.RequireAnnual(facts.From, facts.To, facts.Relief);
        var book = await receipts.Kpr(year, ct);
        var included = book.Entries.Where(row => row.Included).ToList();
        if (included.Any(row => row.ReceivedOn < facts.From || row.ReceivedOn > facts.To))
            throw new RuleViolation("flatRateReceiptPeriod", 409);
        if (facts.CashEur < book.CashEur || facts.NonCashEur < book.NonCashEur)
            throw new RuleViolation("flatRateReconcile", 409);
        string? jointDigest = null;
        if (profile.AnnualPeriod()?.Joint == true)
        {
            var revision = await db.YearRevisions.Where(r => r.Year == year).OrderByDescending(r => r.Version)
                .Select(r => r.Review).FirstOrDefaultAsync(ct);
            var joint = revision is null ? null : BusinessDirectory.FromJson<YearReview>(revision).Joint;
            if (joint == null || facts.HolderIncomeEur is not decimal income || string.IsNullOrWhiteSpace(facts.DecisionEvidence) ||
                facts.DecisionEvidence.Length > 250 || facts.CashEur != book.CashEur || facts.NonCashEur != book.NonCashEur ||
                income != Money.Round(amounts.TaxBaseEur * joint.Partners[0].Share / 100m))
                throw new RuleViolation("jointDecision");
            jointDigest = joint.Digest(book, profile);
            amounts = FlatRateTax.HolderTax(amounts, income, facts.PaidTaxEur, facts.Relief);
        }
        else if (facts.HolderIncomeEur is not null || !string.IsNullOrWhiteSpace(facts.DecisionEvidence))
            throw new RuleViolation("jointDecision");
        AdvancePaymentTotal? paid = null;
        if (confirmed.AdvancePaymentsVersion is { } version)
        {
            paid = await advances.Paid(year, ct);
            if (paid is null || paid.Version != version || paid.AmountEur != confirmed.PaidTaxEur)
                throw new RuleViolation("advancePaymentsChanged", 409);
        }

        amounts = amounts with { MonthlyTaxEur = FlatRateTax.PosdMonthly(year, amounts, facts.Relief, jointDigest != null) };
        return new(confirmed, book.NonCashEur, included.Select(row => row.Id).ToArray(), amounts, FlatRateTax.RulesFor(year),
            year <= FlatRateTax.LastExportYear && (mode.IsDemo || clock.Today > facts.To) &&
                !await db.Conversions.AnyAsync(c => c.Year == year, ct), book.CashEur,
            paid?.PaymentIds, profile.Version, periods, jointDigest);
    }

    public async Task<PosdReport> Save(int year, SavePosd input, string actor, CancellationToken ct)
    {
        FlatRateTax.ValidateYear(year);
        if (year > FlatRateTax.LastExportYear) throw new RuleViolation("tradeEstimateOnly", 409);
        if (input.Id == Guid.Empty)
            throw new RuleViolation("posdId");
        var filer = PosdXml.ValidateFiler(input.Filer);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var taxpayer = await directory.RequireObrtProfile(ct);
        var existing = await db.FlatRateReports.AsNoTracking().SingleOrDefaultAsync(row => row.Id == input.Id, ct);
        if (existing is not null)
        {
            var saved = Report(existing.SnapshotJson, existing.FilingJson);
            if (saved.Year != year || saved.CorrectsId != input.CorrectsId || saved.Filer != filer || saved.Preview.Facts != Confirm(input.Facts))
                throw new RuleViolation("posdIdConflict", 409);
            return saved;
        }

        if (input.CorrectsId is { } original && !await db.FlatRateReports.AnyAsync(
            r => r.Year == year && r.Id == original && r.FilingJson != null, ct))
            throw new RuleViolation("posdNotFound", 404);
        var preview = await Preview(year, input.Facts, ct);
        if (!preview.CanSave)
            throw new RuleViolation("posdPeriodOpen", 409);
        var time = clock.Now;
        var xml = PosdXml.Render(input.Id, year, time, taxpayer.Oib, filer, preview);
        var report = new PosdReport(input.Id, year, time, preview, filer, Digest(xml), null, CorrectsId: input.CorrectsId);
        var snapshot = JsonSerializer.SerializeToNode(report)!.AsObject();
        snapshot["Evidence"] = JsonSerializer.SerializeToNode(await Capture(year, taxpayer.Oib, ct));
        db.FlatRateReports.Add(new() { Id = input.Id, Year = year, SavedAt = time, SavedBy = actor,
            Xml = xml, SnapshotJson = snapshot.ToJsonString() });
        await db.RequireOpenYear(year, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return report;
    }

    public async Task<PosdReport> RecordFiling(int year, Guid id, PosdFilingInput input, string actor, CancellationToken ct)
    {
        var document = input.Acknowledgement;
        var name = Validation.Require(document.Name, 180, "posdAcknowledgement");
        if (name.Any(char.IsControl) || name.Contains('/') || name.Contains('\\') ||
            !name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || document.Content.Length is < 5 or > 1_000_000 ||
            !document.Content.AsSpan().StartsWith("%PDF-"u8))
            throw new RuleViolation("posdAcknowledgement");
        var reference = Validation.Require(input.Reference, 250, "posdReference");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrt(ct);
        if (await db.Conversions.AnyAsync(c => c.Year == year, ct)) throw new RuleViolation("conversionAnnual", 409);
        var row = await RequireReport(year, id, ct);
        var report = Report(row.SnapshotJson, row.FilingJson);
        if (input.FiledOn <= report.Preview.Facts.To || input.FiledOn > clock.Today)
            throw new RuleViolation("posdFiledOn");
        var filing = new PosdFiling(input.FiledOn, reference, name, Digest(document.Content));
        if (report.Filing is not null)
        {
            if (report.Filing != filing)
                throw new RuleViolation("posdFilingConflict", 409);
            return report;
        }

        row.FilingJson = JsonSerializer.Serialize(filing);
        row.FilingBytes = document.Content;
        row.FilingRecordedAt = clock.Now;
        row.FilingRecordedBy = actor;
        await db.RequireOpenYear(year, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return report with { Filing = filing };
    }

    public async Task<AttachmentInput> Download(int year, Guid id, bool acknowledgement, CancellationToken ct)
    {
        await directory.RequireObrt(ct);
        var row = await RequireReport(year, id, ct);
        if (acknowledgement)
            return row.FilingBytes is not null && row.FilingJson is not null
                ? new(BusinessDirectory.FromJson<PosdFiling>(row.FilingJson).FileName, row.FilingBytes)
                : throw new RuleViolation("posdNotFound", 404);

        var prefix = mode.IsDemo ? "croledger-demo" : "croledger";
        return new($"{prefix}-po-sd-{year}-{id:N}.xml", row.Xml);
    }

    private static FlatRateTaxFacts Confirm(FlatRateTaxFacts facts)
    {
        if (!facts.Confirmed)
            throw new RuleViolation("flatRateConfirmation");
        return facts with
        {
            KprEvidence = Validation.Require(facts.KprEvidence, 250, "flatRateKprEvidence"),
            PaymentEvidence = Validation.Require(facts.PaymentEvidence, 250, "flatRatePaymentEvidence"),
            ReliefEvidence = facts.Relief == FlatRateRelief.None
                ? null : Validation.Require(facts.ReliefEvidence, 250, "flatRateReliefEvidence")
        };
    }

    private static PosdReport Report(string snapshot, string? filing) =>
        BusinessDirectory.FromJson<PosdReport>(snapshot) with
        {
            Filing = filing is null ? null : BusinessDirectory.FromJson<PosdFiling>(filing)
        };

    private async Task<FlatRateReportRecord> RequireReport(int year, Guid id, CancellationToken ct) =>
        await db.FlatRateReports.SingleOrDefaultAsync(row => row.Year == year && row.Id == id, ct)
            ?? throw new RuleViolation("posdNotFound", 404);

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
