using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record AdjustmentCorrection(string Reason);
public sealed record InvoiceLinkInput(Guid Id, int Version, string Kind, string Source, Guid? CreditId,
    DateOnly Date, decimal Amount, string Evidence, bool Confirmed);
public sealed record AdjustmentChoice(string Source, DateOnly Date, decimal Amount, string Description);
public sealed record AdjustmentRow(Guid Id, string Kind, DateOnly Date, decimal Amount, string Document,
    string Evidence, Guid? CreditId, string? Correction);
public sealed record AdjustmentView(decimal Open, decimal CustomerBalance, AdjustmentRow[] Rows,
    AdjustmentChoice[] Advances, AdjustmentChoice[] Debits);

internal sealed class InvoiceAdjustment
{
    public Guid Id { get; init; }
    public Guid InvoiceId { get; init; }
    public required string Kind { get; init; }
    public required string Document { get; init; }
    public required string Evidence { get; init; }
    public DateOnly Date { get; init; }
    public decimal Amount { get; init; }
    public Guid? ReceiptId { get; init; }
    public string? Entry { get; init; }
    public Guid? CreditId { get; init; }
    public required string Request { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
    public string? Correction { get; set; }
    public DateTimeOffset? CorrectedAt { get; set; }
    public string? CorrectedBy { get; set; }
}

public sealed partial class CroLedgerDb
{
    internal DbSet<InvoiceAdjustment> Adjustments => Set<InvoiceAdjustment>();
    internal IQueryable<InvoiceAdjustment> ActiveAdjustments => Adjustments.Where(a => a.CorrectedAt == null);
    private static void ConfigureAdjustments(ModelBuilder model)
    {
        var row = model.Entity<InvoiceAdjustment>();
        row.ToTable("invoice_adjustments");
        row.HasOne<InvoiceRecord>().WithMany().HasForeignKey(a => a.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        row.HasOne<StandaloneReceipt>().WithMany().HasForeignKey(a => a.ReceiptId).OnDelete(DeleteBehavior.Restrict);
        row.HasOne<StatementEntry>().WithMany().HasForeignKey(a => a.Entry).OnDelete(DeleteBehavior.Restrict);
        row.HasOne<InvoiceAdjustment>().WithMany().HasForeignKey(a => a.CreditId).OnDelete(DeleteBehavior.Restrict);
        row.HasIndex(a => a.Entry).IsUnique().HasFilter("\"CorrectedAt\" IS NULL");
        row.HasIndex(a => a.ReceiptId).IsUnique().HasFilter("\"CorrectedAt\" IS NULL");
        row.HasIndex(a => a.Document).IsUnique().HasFilter("\"CorrectedAt\" IS NULL AND \"Kind\" = 'credit'");
    }
}

public sealed partial class InvoicingService
{
    private static RuleViolation InvalidLink() => new("adjustmentInvalid", 409);

    private async Task RequireLinkPeriod(DateOnly date, CancellationToken ct)
    {
        var year = await directory.TradeFor(date.Year, ct);
        if (!year.DemoDefault && !year.Periods.Any(p => p.Flat && p.Intersects(date, date)) ||
            await db.Conversions.AnyAsync(c => c.BooksFrom <= date, ct))
            throw new RuleViolation("adjustmentPeriod", 409);
    }

    private async Task<string> AdjustmentOwner(InvoiceRecord invoice, CancellationToken ct)
    {
        var owner = await directory.RequireObrtProfile(ct);
        if (owner.VatStatus != VatStatus.OutsideRegister || invoice.Status != InvoiceStatus.Issued ||
            invoice.Currency is not ("EUR" or "GBP")) throw InvalidLink();
        var snapshot = await db.Documents.Where(d => d.InvoiceId == invoice.Id).Select(d => d.SnapshotJson).SingleAsync(ct);
        var supplier = BusinessDirectory.FromJson<InvoiceDocument>(snapshot).Supplier;
        if (supplier.Oib != owner.Oib || supplier.VatStatus != VatStatus.OutsideRegister) throw InvalidLink();
        return owner.Oib;
    }

    private async Task<AdjustmentChoice[]> Debits(InvoiceRecord invoice, string owner, CancellationToken ct)
    {
        var entries = await db.StatementEntries.AsNoTracking().Where(e => e.Format == "csv" && e.Net < 0 &&
            e.Currency == invoice.Currency && e.On >= invoice.IssueDate!.Value.AddDays(-1) &&
            db.Statements.Any(a => a.Id == e.ArchiveId && a.Oib == owner) &&
            !db.CurrentDecisions.Any(d => d.Identity == e.Identity && d.Kind != "review") &&
            !db.ActiveAdjustments.Any(a => a.Entry == e.Identity))
            .OrderByDescending(e => e.On).Select(e => new { e.Identity, e.Data }).ToListAsync(ct);
        return entries.Select(e => (e.Identity, Line: BusinessDirectory.FromJson<StatementLine>(e.Data)))
            .Where(e => e.Line is { BankId: not null, Type: "TRANSFER", Net: < 0, Fee: 0 } &&
                e.Line.Net == e.Line.Amount && (e.Line.OriginalCurrency == null || e.Line.OriginalCurrency == invoice.Currency) &&
                e.Line.Date >= invoice.IssueDate && e.Line.Date <= clock.Today)
            .Select(e => new AdjustmentChoice(e.Identity, e.Line.Date, -e.Line.Net,
                $"{e.Line.BankId} · {e.Line.Description} {e.Line.Reference}".Trim())).ToArray();
    }

    private IQueryable<StandaloneReceipt> AdvanceCandidates(InvoiceRecord invoice) =>
        db.StandaloneReceipts.AsNoTracking().Where(r => r.Currency == invoice.Currency && r.HistoricalInvoiceId == null &&
            r.ReceivedOn <= invoice.IssueDate && r.ReversalId == null && r.Treatment == ReceiptTreatment.Turnover &&
            r.Amount > 0 && r.Amount <= invoice.Total - invoice.Paid - invoice.Adjusted &&
            !db.ActiveAdjustments.Any(a => a.ReceiptId == r.Id) &&
            !db.FiscalEvidence.Any(e => e.ReceiptId == r.Id && !e.Failed));

    public async Task<AdjustmentView> Links(Guid id, CancellationToken ct)
    {
        var invoice = await db.Invoices.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, ct) ?? throw InvalidLink();
        var owner = await AdjustmentOwner(invoice, ct);
        var rows = await db.Adjustments.AsNoTracking().Where(a => a.InvoiceId == id)
            .OrderBy(a => a.SavedAt).Select(a => new AdjustmentRow(a.Id, a.Kind, a.Date, a.Amount, a.Document,
                a.Evidence, a.CreditId, a.Correction)).ToArrayAsync(ct);
        var balance = invoice.Total - invoice.Paid - invoice.Adjusted;
        var due = -balance - rows.Where(r => r.Kind == "refund" && r.Correction == null).Sum(r => r.Amount);
        var advances = await AdvanceCandidates(invoice).OrderByDescending(r => r.ReceivedOn)
            .Select(r => new AdjustmentChoice(r.Id.ToString(), r.ReceivedOn, r.Amount,
                r.DocumentNumber + " · " + r.Description + " · " + r.Reference)).ToArrayAsync(ct);
        return new(Math.Max(0, balance), Math.Max(0, due), rows, advances, due > 0 ? await Debits(invoice, owner, ct) : []);
    }

    public async Task<InvoiceView> Link(Guid id, InvoiceLinkInput input, string actor, CancellationToken ct)
    {
        if (!input.Confirmed || input.Id == Guid.Empty || input.Amount <= 0 || !DoubleEntry.IsMoney(input.Amount) ||
            input.Date > clock.Today || string.IsNullOrWhiteSpace(input.Source)) throw InvalidLink();
        var evidence = Validation.Require(input.Evidence, 250, "adjustmentInvalid");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var invoice = await LockInvoice(id, ct);
        var owner = await AdjustmentOwner(invoice, ct);
        var json = JsonSerializer.Serialize(input);
        var prior = await db.Adjustments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == input.Id, ct);
        if (prior != null)
            return prior.InvoiceId == id && prior.Request == json ? await Get(id, ct) : throw InvalidLink();
        if (invoice.Version != input.Version || (input.Kind == "refund") != input.CreditId.HasValue) throw InvalidLink();
        var date = input.Kind == "advance" ? invoice.IssueDate!.Value : input.Date;
        if (input.Date == default || date < invoice.IssueDate || date > clock.Today) throw InvalidLink();
        await db.RequireOpenYear(date.Year, ct);
        foreach (var day in new[] { invoice.IssueDate!.Value, date, input.Date }.Distinct())
            await RequireLinkPeriod(day, ct);
        var active = await db.ActiveAdjustments.Where(a => a.InvoiceId == id).ToListAsync(ct);
        var open = invoice.Total - invoice.Paid - invoice.Adjusted;
        Guid? receipt = null;
        string? entry = null;
        string document;
        switch (input.Kind)
        {
            case "credit":
                document = Validation.Require(input.Source, 100, "adjustmentInvalid").ToUpperInvariant();
                if (active.Where(a => a.Kind == "credit").Sum(a => a.Amount) + input.Amount > invoice.Total ||
                    await db.Taken(date.Year, document, ct) ||
                    await db.Invoices.AnyAsync(i => i.Number != null && i.Number.ToUpper() == document, ct)) throw InvalidLink();
                break;
            case "advance":
                if (!Guid.TryParse(input.Source, out var key)) throw InvalidLink();
                var item = await AdvanceCandidates(invoice).SingleOrDefaultAsync(r => r.Id == key, ct) ?? throw InvalidLink();
                if (item.Amount != input.Amount || input.Date != item.ReceivedOn) throw InvalidLink();
                receipt = item.Id;
                document = $"{item.DocumentNumber} · {item.ReceivedOn:yyyy-MM-dd} · {item.Reference}";
                break;
            case "refund":
                var credit = active.SingleOrDefault(a => a.Id == input.CreditId && a.Kind == "credit") ?? throw InvalidLink();
                var refunds = active.Where(a => a.Kind == "refund").ToArray();
                var debit = (await Debits(invoice, owner, ct)).SingleOrDefault(d => d.Source == input.Source) ?? throw InvalidLink();
                var collected = await db.Payments.Where(p => p.InvoiceId == id && p.ReversalId == null && p.ReceivedOn <= date)
                    .SumAsync(p => p.Amount, ct);
                var excess = collected + active.Where(a => a.Kind != "refund" && a.Date <= date).Sum(a => a.Amount) - invoice.Total;
                if (date < credit.Date || date != debit.Date || input.Amount != debit.Amount ||
                    input.Amount > Math.Min(-open, excess) - refunds.Sum(a => a.Amount) ||
                    input.Amount > credit.Amount - refunds.Where(a => a.CreditId == credit.Id).Sum(a => a.Amount)) throw InvalidLink();
                entry = debit.Source;
                document = debit.Description;
                break;
            default: throw InvalidLink();
        }
        db.Adjustments.Add(new()
        {
            Id = input.Id, InvoiceId = id, Date = date, Kind = input.Kind, Document = document, Evidence = evidence,
            Amount = input.Amount, Entry = entry, ReceiptId = receipt, CreditId = input.CreditId, Request = json,
            Actor = actor, SavedAt = clock.Now
        });
        if (input.Kind != "refund") invoice.Adjusted += input.Amount;
        return await SaveLink(invoice, input.Id, input.Kind, tx, ct);
    }

    public async Task<InvoiceView> Unlink(Guid id, Guid link, string reason, string actor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var invoice = await LockInvoice(id, ct);
        await AdjustmentOwner(invoice, ct);
        var row = await db.Adjustments.SingleOrDefaultAsync(a => a.Id == link && a.InvoiceId == id, ct) ?? throw InvalidLink();
        if (row.CorrectedAt != null) return await Get(id, ct);
        await db.RequireOpenYear(row.Date.Year, ct);
        if (row.Kind != "refund" && await db.ActiveAdjustments.AnyAsync(a => a.InvoiceId == id && a.Kind == "refund", ct))
            throw new RuleViolation("adjustmentLinked", 409);
        if (row.Kind != "refund") invoice.Adjusted -= row.Amount;
        row.Correction = Validation.Require(reason, 250, "adjustmentInvalid");
        row.CorrectedBy = actor;
        row.CorrectedAt = clock.Now;
        return await SaveLink(invoice, link, "unlink", tx, ct);
    }

    private async Task<InvoiceView> SaveLink(InvoiceRecord invoice, Guid link, string action,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx, CancellationToken ct)
    {
        invoice.Version++;
        db.InvoiceEvents.Add(new() { InvoiceId = invoice.Id, Action = "link-" + action, RelatedId = link,
            Version = invoice.Version, OccurredAt = clock.Now });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await Get(invoice.Id, ct);
    }
}
