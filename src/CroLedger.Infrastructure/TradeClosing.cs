using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record YearReview(PosdFiler Filer, BookUnit[] Units, Dictionary<Guid, int> Assignments,
    Dictionary<Guid, string> BankNotes, decimal? BankEur, decimal? CashEur, decimal? PkkEur, decimal? DomesticEur,
    string BankEvidence, string PkkEvidence, string VatEvidence, DateOnly? VatChangeOn, Guid? ReportId,
    string ImportResult, string CheckResult, string PortalEvidence, JointReturn? Joint = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<Guid, Guid>? PriorReceipts = null);

public sealed record YearCommand(Guid Id, int Version, string Source, string Action, YearReview? Review = null,
    string? Reason = null);
public sealed record YearEvent(Guid Id, int Version, string Action, string Actor, DateTimeOffset SavedAt,
    string? Reason, string? Sha256);
public sealed record ClosingInvoice(Guid Id, string Number, DateOnly IssuedOn, string Customer, string Currency,
    decimal Total, decimal Paid, Guid? OriginalId, string? Sha256)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public AdjustmentRow[]? Adjustments { get; init; }
}
public sealed record BankLine(Guid Id, string TransactionId, DateOnly Date, string? Description, string? Reference,
    decimal AmountGbp, decimal FeeGbp, string StatementSha256, Guid? ReceiptId,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Guid? DecisionId = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    BankShare[]? Shares = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    decimal? RemainingGbp = null);
public sealed record ClosingSources(string Oib, KprYear Book, FlatRateTaxYear Tax, FlatRateAdvanceYear Advances,
    PosdSettlementYear Settlement, ClosingInvoice[] Invoices, BankLine[] Bank, ContributionYear Contributions,
    ElectronicInvoiceView[] Electronic, TradeSaleView[] Sales,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    SupplyConfirmation? SupplyReview = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ClosingHistory[]? Imported = null);
public sealed record CloseCheck(string Code, decimal? Difference = null, Guid? Item = null);
public sealed record YearView(ClosingSources Data, string Source, YearEvent[] History, YearReview? Review,
    CloseCheck[] Issues, DateOnly? LimitExceededOn, DateOnly? BooksFrom, bool Reviewed, bool Locked, bool Demo, Reconciliation Reconciliation);

public sealed partial class TradeClosing(CroLedgerDb db, BusinessDirectory directory, ReceiptService receipts,
    FlatRateTaxReports reports, FlatRateAdvances advances, FlatRateTaxPayments payments,
    BusinessClock clock, InstallationMode mode, FlatRateContributions contributions,
    ElectronicInvoicing electronic, TradeSales sales)
{
    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static string Fingerprint(object source) => Digest(JsonSerializer.SerializeToUtf8Bytes(source));
    private static RuleViolation Invalid() => new("reviewInvalid");
    private static RuleViolation Stale() => new("reviewStale", 409);

    internal static async Task<BankLine[]> BankSources(CroLedgerDb db, string oib, DateOnly from, DateOnly until, CancellationToken ct)
    {
        var transactions = await db.RevolutTransactions.AsNoTracking()
            .Where(t => t.ReceivedOn >= from && t.ReceivedOn < until)
            .OrderBy(t => t.ReceivedOn).ThenBy(t => t.Id)
            .Select(t => new BankLine(t.Id, t.TransactionId, t.ReceivedOn, t.Description, t.Reference, t.AmountGbp,
                t.FeeGbp, t.StatementSha256, db.Payments.Where(p => p.RevolutTransactionId == t.Id && p.ReversalId == null)
                    .Select(p => (Guid?)p.Id).FirstOrDefault() ??
                db.StandaloneReceipts.Where(p => p.RevolutTransactionId == t.Id && p.ReversalId == null)
                    .Select(p => (Guid?)p.Id).FirstOrDefault(),
                db.CurrentDecisions.Where(d => d.BankId == t.TransactionId && d.Currency == "GBP")
                    .Select(d => (Guid?)d.Id).FirstOrDefault())).ToArrayAsync(ct);
        await db.AttachBankShares(transactions, ct);
        var pending = await PendingPdf(db, oib, from, until, ct);
        return [.. transactions, .. pending];
    }

    private async Task<ClosingSources> Sources(int year, CancellationToken ct)
    {
        if (year != 2026) throw new RuleViolation("flatRateYear");
        var taxpayer = await directory.RequireObrtProfile(ct);
        var book = await receipts.Kpr(year, ct);
        var from = new DateOnly(year, 1, 1);
        var until = from.AddYears(1);
        var bank = await BankSources(db, taxpayer.Oib, from, until, ct);
        var history = await Imported(taxpayer.Oib, book, until, ct);
        var invoices = await db.Invoices.AsNoTracking()
            .Where(i => i.IssueDate < until && (i.IssueDate >= from ||
                db.ActiveAdjustments.Any(a => a.InvoiceId == i.Id && a.Date >= from && a.Date < until) ||
                db.Payments.Any(p => p.InvoiceId == i.Id && p.ReceivedOn >= from && p.ReceivedOn < until) ||
                db.Invoices.Any(c => c.OriginalInvoiceId == i.Id && c.IssueDate >= from && c.IssueDate < until)))
            .OrderBy(i => i.IssueDate).ThenBy(i => i.Id)
            .Select(i => new ClosingInvoice(i.Id, i.Number!, i.IssueDate!.Value, i.CustomerName, i.Currency, i.Total,
                db.Payments.Where(p => p.InvoiceId == i.Id && p.ReceivedOn < until && p.ReversalId == null)
                    .Sum(p => p.Amount), i.OriginalInvoiceId,
                db.Documents.Where(d => d.InvoiceId == i.Id).Select(d => d.Sha256).FirstOrDefault())).ToArrayAsync(ct);
        var adjustments = (await db.ActiveAdjustments.AsNoTracking().Where(a => a.Date < until)
            .OrderBy(a => a.Date).ThenBy(a => a.Id).ToArrayAsync(ct)).ToLookup(a => a.InvoiceId);
        for (var index = 0; index < invoices.Length; ++index)
        {
            var invoice = invoices[index];
            if (adjustments.Contains(invoice.Id))
                invoices[index] = invoice with { Adjustments = adjustments[invoice.Id].Select(a =>
                    new AdjustmentRow(a.Id, a.Kind, a.Date, a.Amount, a.Document, a.Evidence, a.CreditId, null)).ToArray() };
        }
        return new(taxpayer.Oib, book, await reports.GetYear(year, ct), await advances.GetYear(year, ct),
            await payments.GetAnnual(year, ct), invoices, bank, await contributions.GetYear(year, ct),
            await electronic.ForYear(year, ct), await sales.List(year, ct), await TurnoverMonitor.Latest(db, year, ct), history);
    }

    private static void Validate(YearReview review, ClosingSources data)
    {
        if (review.Filer is null || review.Units is not { Length: > 0 and <= 100 } ||
            review.Assignments is null || review.BankNotes is null ||
            review.Units.Any(u => u is null || string.IsNullOrWhiteSpace(u.Name) || u.Name.Length > 120 ||
                string.IsNullOrWhiteSpace(u.Address) || u.Address.Length > 250) ||
            review.Units.Distinct().Count() != review.Units.Length ||
            new[] { review.BankEur, review.CashEur, review.PkkEur, review.DomesticEur }
                .Any(v => v is decimal value && (value < 0 || !DoubleEntry.IsMoney(value))) ||
            new[] { review.BankEvidence, review.PkkEvidence, review.VatEvidence, review.PortalEvidence }
                .Any(s => s is null || s.Length > 500) ||
            new[] { review.ImportResult, review.CheckResult }.Any(s => s is not ("pending" or "passed" or "failed")) ||
            (review.CheckResult != "pending" && review.ImportResult != "passed") ||
            (review.ImportResult != "pending" && (review.ReportId is null || string.IsNullOrWhiteSpace(review.PortalEvidence))) ||
            (review.ReportId is { } id && !data.Tax.Reports.Any(r => r.Id == id)) ||
            review.BankNotes.Any(n => string.IsNullOrWhiteSpace(n.Value) || n.Value.Length > 500 ||
                !data.Bank.Any(b => b.Id == n.Key && b.ReceiptId is null)) ||
            review.Assignments.Any(a => a.Value < 0 || a.Value >= review.Units.Length ||
                !data.Book.Entries.Any(e => e.Id == a.Key)))
            throw Invalid();
        if (review.PriorReceipts is { } links)
        {
            var prior = (data.Imported ?? []).SelectMany(h => h.Prior).ToDictionary(p => p.Id);
            if (links.Values.Distinct().Count() != links.Count ||
                links.Any(l => !prior.TryGetValue(l.Key, out var item) || !item.Candidates.Contains(l.Value)))
                throw Invalid();
        }
        if (PosdXml.ValidateFiler(review.Filer) != review.Filer) throw Invalid();
        review.Joint?.Validate(data);
    }

    private static DateOnly? Exceeded(KprYear book) =>
        TradeLimits.Measure(TradeLimits.ReceiptLimit(book.Year), book.Days.Select(d => (d.Date, d.TotalEur))).ExceededOn;

    private IEnumerable<CloseCheck> Check(ClosingSources data, YearReview? review)
    {
        var book = data.Book;
        var tax = data.Tax;
        if (!mode.IsDemo && clock.Today.Year <= book.Year) yield return new("posdPeriodOpen");
        if (!tax.Profile.DemoDefault && tax.AnnualPeriod is null) yield return new("tradeAnnual");
        if (Exceeded(book) != null) yield return new("flatRateReceiptsLimit");
        foreach (var i in data.Invoices.Where(i => i.Sha256 is null)) yield return new("missingPdf", null, i.Id);
        foreach (var b in data.Bank.Where(b => b.AmountGbp > 0 && b.ReceiptId is null))
            if (review?.BankNotes.ContainsKey(b.Id) != true) yield return new("bankUnmatched", null, b.Id);
        foreach (var prior in (data.Imported ?? []).SelectMany(h => h.Prior))
            if (review?.PriorReceipts == null || !review.PriorReceipts.TryGetValue(prior.Id, out var linked) ||
                !prior.Candidates.Contains(linked)) yield return new("priorUnlinked", null, prior.Id);
        foreach (var e in book.Entries)
        {
            if (e.Currency != "EUR" && e.Reversal is null && (e.RateDate is null || string.IsNullOrWhiteSpace(e.RateEvidence)))
                yield return new("missingFx", null, e.Id);
            if (e.Treatment == ReceiptTreatment.Excluded && string.IsNullOrWhiteSpace(e.ExclusionReason))
                yield return new("missingExclusion", null, e.Id);
            if (review?.Units.Length > 1 && e.Treatment == ReceiptTreatment.Turnover && !review.Assignments.ContainsKey(e.Id))
                yield return new("missingUnit", null, e.Id);
        }
        foreach (var e in data.Electronic.Where(e => e.Outstanding.Count != 0))
            yield return new("tradeFiscalMissing", null, e.Id);
        foreach (var s in data.Sales.Where(s => s.RetryBy != null && s.Confirmation == null))
            yield return new("tradeFiscalMissing", null, s.Sale.Id);
        if (review is null) { yield return new("reviewNeeded"); yield break; }
        if (string.IsNullOrWhiteSpace(review.BankEvidence) || string.IsNullOrWhiteSpace(review.PkkEvidence) ||
            string.IsNullOrWhiteSpace(review.VatEvidence) || review.DomesticEur is null)
            yield return new("reviewEvidence");
        if (data.SupplyReview is { } register && register.Through == new DateOnly(book.Year, 12, 31) &&
            register.Lines.Where(l => l.Treatment is "include" or "adjustment").Sum(l => l.AmountEur) != review.DomesticEur)
            yield return new("monitorMismatch");
        if (review.DomesticEur > TradeLimits.VatLimit(book.Year) && (review.VatChangeOn is not { } date ||
            date < new DateOnly(book.Year, 1, 1) || date > new DateOnly(book.Year + 1, 1, 1)))
            yield return new("vatDateNeeded");
        if (review.DomesticEur > TradeLimits.VatLimit(book.Year) && review.VatChangeOn?.Year == book.Year)
            yield return new("vatRegime");
        if (review.ImportResult == "failed" || review.CheckResult == "failed") yield return new("portalFailed");
        if (review.BankEur != book.NonCashEur) yield return new("bankDelta", review.BankEur - book.NonCashEur);
        if (review.CashEur != book.CashEur) yield return new("cashDelta", review.CashEur - book.CashEur);
        if (review.PkkEur != data.Advances.PaidEur) yield return new("pkkDelta", review.PkkEur - data.Advances.PaidEur);
        var report = tax.Reports.SingleOrDefault(r => r.Id == review.ReportId);
        if (report is null) { yield return new("reportNeeded"); yield break; }
        if (data.Settlement.Filings.Count > 0 && data.Settlement.ApplicableReportId != report.Id)
            yield return new("filingMismatch", null, report.Id);
        if (report.Preview.JointDigest != review.Joint?.Digest(book, tax.Profile) ||
            (tax.AnnualPeriod?.Joint == true) != (review.Joint is not null))
            yield return new("jointDecision", null, report.Id);
        var facts = report.Preview.Facts;
        if (review.Filer != report.Filer) yield return new("filerMismatch", null, report.Id);
        if (report.KprChanged || report.AdvancePaymentsChanged)
        {
            yield return new("changedReport", null, report.Id);
            var prior = report.Preview.ReceiptIds.ToHashSet();
            foreach (var e in book.Entries.Where(e => prior.Contains(e.Id) != e.Included))
                yield return new("changedReceipt", e.Included ? e.EuroAmount : -e.EuroAmount, e.Id);
            if (report.Preview.AdvancePaymentIds is { } ids)
            {
                var oldPayments = ids.ToHashSet();
                foreach (var pmt in data.Advances.Quarters.SelectMany(q => q.Payments)
                    .Where(pmt => oldPayments.Contains(pmt.Id) != (pmt.Correction is null)))
                    yield return new("changedPayment", pmt.Correction is null ? pmt.AmountEur : -pmt.AmountEur, pmt.Id);
            }
        }
        if (tax.AnnualPeriod is { } p && (p.From != facts.From || p.To != facts.To || p.Relief != facts.Relief ||
            !(report.Preview.Periods ?? [new(facts.From, facts.To)]).SequenceEqual(tax.Profile.ActivityRanges())))
            yield return new("tradeAnnual", null, report.Id);
        if (facts.NonCashEur != book.NonCashEur) yield return new("posdBankDelta", facts.NonCashEur - book.NonCashEur, report.Id);
        if (facts.CashEur != book.CashEur) yield return new("posdCashDelta", facts.CashEur - book.CashEur, report.Id);
        if (facts.PaidTaxEur != data.Advances.PaidEur) yield return new("posdPaidDelta", facts.PaidTaxEur - data.Advances.PaidEur, report.Id);
    }

    public async Task<YearView> Read(int year, CancellationToken ct)
    {
        await using var tx = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct) : null;
        var data = await Sources(year, ct);
        var source = Fingerprint(data);
        var query = db.YearRevisions.AsNoTracking().Where(r => r.Year == year).OrderByDescending(r => r.Version);
        var history = await query.Select(r => new YearEvent(r.Id, r.Version, r.Action, r.Actor, r.SavedAt, r.Reason,
            r.Sha256)).ToArrayAsync(ct);
        var last = await query.Select(r => new { r.Review, r.Request }).FirstOrDefaultAsync(ct);
        var review = last is null ? null : BusinessDirectory.FromJson<YearReview>(last.Review);
        var reviewed = last != null && history[0].Action == "review" &&
            BusinessDirectory.FromJson<YearCommand>(last.Request).Source == source;
        var exceeded = Exceeded(data.Book);
        var books = TradeLimits.ProposedBooksFrom(exceeded);
        var issues = Check(data, review).ToList();
        if (await db.Conversions.AnyAsync(c => c.Year == year, ct)) issues.Add(new("conversionAnnual"));
        return new(data, source, history, review, issues.ToArray(), exceeded, books,
            reviewed, history.FirstOrDefault()?.Action == "close", mode.IsDemo, Compare(data));
    }

    public async Task<int> Change(int year, YearCommand command, string actor, CancellationToken ct)
    {
        if (command.Id == Guid.Empty || command.Action is not ("review" or "close" or "reopen")) throw Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var view = await Read(year, ct);
        var request = JsonSerializer.Serialize(command);
        var prior = await db.YearRevisions.Where(r => r.Id == command.Id)
            .Select(r => new { r.Year, r.Version, r.Request }).SingleOrDefaultAsync(ct);
        if (prior != null)
            return prior.Year == year && prior.Request == request ? prior.Version : throw Stale();
        if (command.Source != view.Source || command.Version != (view.History.FirstOrDefault()?.Version ?? 0) ||
            view.Locked != (command.Action == "reopen")) throw Stale();
        var reason = command.Action == "reopen" ? Validation.Require(command.Reason, 500, "reopenReason") : null;
        var review = (command.Action == "review" ? command.Review : view.Review) ?? throw Invalid();
        if (command.Action == "review") Validate(review, view.Data);
        else if (command.Review != null) throw Invalid();
        var now = clock.Now;
        byte[]? archive = null;
        if (command.Action == "close")
        {
            if (!view.Reviewed || view.Issues.Length > 0) throw Stale();
            archive = await Archive(view, actor, now, ct);
        }
        var revision = new YearRevision { Year = year, Version = command.Version + 1, Id = command.Id, Request = request,
            Actor = actor, SavedAt = now, Action = command.Action, Reason = reason, Review = JsonSerializer.Serialize(review),
            Archive = archive, Sha256 = archive is null ? null : Digest(archive) };
        db.YearRevisions.Add(revision);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return revision.Version;
    }

    private static byte[] Print(YearView view, int unit)
    {
        var review = view.Review ?? throw Invalid();
        if (unit < 0 || unit > review.Units.Length) throw Invalid();
        var book = view.Data.Book;
        return InvoicePdf.Book(book, view.Data.Oib, review.Filer, unit == 0 ? null : review.Units[unit - 1],
            book.Entries.Where(e => unit == 0 || review.Units.Length == 1 ||
                review.Assignments.GetValueOrDefault(e.Id, -1) == unit - 1), view.Demo);
    }

    public async Task<byte[]> Print(int year, int unit, CancellationToken ct)
    {
        var view = await Read(year, ct);
        if ((!view.Reviewed && !view.Locked) || unit > 0 && view.Issues.Any(i => i.Code == "missingUnit")) throw Stale();
        return Print(view, unit);
    }

    public async Task<byte[]> JointXml(int year, CancellationToken ct)
    {
        var view = await Read(year, ct);
        if (!view.Reviewed || view.Review?.Joint is not { } joint) throw Stale();
        return joint.Render(view);
    }

    public async Task<byte[]> Download(int year, int version, CancellationToken ct)
    {
        await directory.RequireObrt(ct);
        return await db.YearRevisions.Where(r => r.Year == year && r.Version == version)
            .Select(r => r.Archive).SingleOrDefaultAsync(ct) ?? throw new RuleViolation("posdNotFound", 404);
    }

    private async Task<byte[]> Archive(YearView view, string actor, DateTimeOffset now, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            void Add(string name, byte[] bytes, string? hash = null)
            {
                if (hash != null && !Digest(bytes).Equals(hash, StringComparison.OrdinalIgnoreCase)) throw new RuleViolation("archiveIntegrity", 409);
                using var output = zip.CreateEntry(name).Open();
                output.Write(bytes);
            }
            Add("review.json", JsonSerializer.SerializeToUtf8Bytes(new { actor, now, view },
                new JsonSerializerOptions { WriteIndented = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } }));
            for (var n = 0; n <= view.Review!.Units.Length; n++) Add($"KPR/KPR-{n}.pdf", Print(view, n));
            if (view.Review.Joint is { } joint) Add("PO-SD-Z.xml", joint.Render(view));
            foreach (var e in view.Data.Electronic)
                Add($"domestic/{e.Id}.xml", (await electronic.Xml(e.Id, ct)).Content, e.Sha256);
            foreach (var s in view.Data.Sales)
                Add($"domestic/{s.Sale.Id}.pdf", await sales.Pdf(s.Sale.Id, ct), s.Digest);
            foreach (var invoice in view.Data.Invoices)
            {
                var document = await db.Documents.AsNoTracking().SingleAsync(d => d.InvoiceId == invoice.Id, ct);
                Add($"invoices/{invoice.Id}.pdf", document.Pdf, invoice.Sha256);
                Add($"invoices/{invoice.Id}.json", System.Text.Encoding.UTF8.GetBytes(document.SnapshotJson));
            }
            foreach (var report in view.Data.Tax.Reports)
            {
                var row = await db.FlatRateReports.AsNoTracking().SingleAsync(r => r.Id == report.Id, ct);
                Add($"PO-SD/{report.Id}.xml", row.Xml, report.XmlSha256);
                if (report.Filing is { } filing) Add($"PO-SD/{report.Id}-ack.pdf", row.FilingBytes ?? [], filing.Sha256);
            }
        }
        return buffer.ToArray();
    }
}
