using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record ImportConfirmation(AttachmentInput File, string Review, bool Confirmed);
public sealed record ImportLine(string Section, int Position, JsonElement Data, string Status);
public sealed record ImportTotal(string Section, string Currency, decimal Amount);
public sealed record ImportPreview(string Digest, JsonElement? Business, ImportLine[] Rows, List<ImportIssue> Errors,
    ImportTotal[] Totals, int Added, int Duplicates, string? Review);
public sealed record ImportResult(Guid? BatchId, int Added, int Duplicates);
public sealed record ImportHistory(Guid Id, string Name, string Digest, string Actor, DateTimeOffset SavedAt, int Added, int Duplicates,
    bool HasCustomers);

public sealed partial class ImportReview(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock)
{
    public async Task<ImportPreview> Preview(AttachmentInput file, CancellationToken ct) =>
        (await Inspect(file, ct)).Preview;

    private async Task<(ImportPreview Preview, List<ClifRow> New)> Inspect(AttachmentInput file, CancellationToken ct)
    {
        if (file.Content.Length is 0 or > ClifSchema.Limit || file.Name.Length is 0 or > 200 ||
            !file.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || file.Name.Any(c => char.IsControl(c) || c is '/' or '\\'))
            throw new RuleViolation("clifFile");
        var profile = await directory.GetTaxpayer(ct) ?? throw new RuleViolation("profileRequired", 409);
        var digest = ClifReader.Digest(file.Content);
        var parsed = ClifReader.Read(file.Content);
        var errors = parsed.Errors;
        if (parsed.Business is { } business &&
            (!business.GetProperty("oib").ValueEquals(profile.Oib) ||
             !business.GetProperty("form").ValueEquals(profile.Form == TaxpayerForm.Obrt ? "obrt" : "jdoo")))
            errors.Add(new("$.business", "clifBusiness"));
        var ids = parsed.Rows.Select(r => r.Identity).ToArray();
        var known = await db.ImportProposals.AsNoTracking().Where(p => ids.Contains(p.Identity))
            .ToDictionaryAsync(p => p.Identity, p => p.Fingerprint, ct);
        var existing = await ExistingDocuments(parsed.Rows, ct);
        var bankIds = parsed.Rows.Where(r => r.Section == "transactions" && r.Text("bank") == "revolut")
            .Select(r => ClifReader.BankId(r.Text("transactionId"))).ToArray();
        var transfers = await db.RevolutTransactions.AsNoTracking().Where(t => bankIds.Contains(t.TransactionId))
            .ToDictionaryAsync(t => t.TransactionId, ct);
        List<ClifRow> fresh = [];
        List<ImportLine> lines = [];
        foreach (var row in parsed.Rows)
        {
            var status = "new";
            if (known.TryGetValue(row.Identity, out var fingerprint))
                status = fingerprint == row.Fingerprint ? "duplicate" : "conflict";
            else known.Add(row.Identity, row.Fingerprint);

            if (row.Section == "invoices" && existing.TryGetValue((row.Text("issueDate")[..4], row.Text("number")), out var doc))
            {
                if (doc.Date.ToString("yyyy-MM-dd") != row.Text("issueDate") || doc.Currency != row.Text("currency") ||
                    doc.Total != row.Amount("total") || (doc.Customer != null && doc.Customer != row.Text("customer")))
                    status = "conflict";
                else if (status != "conflict") status = "recorded";
            }
            if (row.Section == "transactions" && row.Text("bank") == "revolut" &&
                transfers.TryGetValue(ClifReader.BankId(row.Text("transactionId")), out var transfer))
            {
                if (transfer.ReceivedOn.ToString("yyyy-MM-dd") != row.Text("date") || row.Text("currency") != "GBP" ||
                    transfer.AmountGbp != row.Amount("amount") || Math.Abs(transfer.FeeGbp) != row.Amount("fee"))
                    status = "conflict";
                else if (status != "conflict") status = "recorded";
            }
            if (status == "conflict") errors.Add(new(row.Path, "clifConflict"));
            if (status == "new") fresh.Add(row);
            lines.Add(new(row.Section, row.Position, row.Data, status));
        }
        var totals = fresh.Where(r => r.Section is "invoices" or "expenses" or "transactions" or "payments")
            .GroupBy(r => (r.Section, Currency: r.Text("currency")))
            .Select(g => new ImportTotal(g.Key.Section, g.Key.Currency,
                g.Sum(r => r.Amount(r.Section is "invoices" or "expenses" ? "total" : "amount")))).ToArray();
        var review = errors.Count == 0 ? ClifReader.Digest(JsonSerializer.SerializeToUtf8Bytes(
            new { digest, file.Name, profile.Oib, profile.Form, statuses = lines.Select(l => l.Status) })) : null;
        return (new(digest, parsed.Business, lines.ToArray(), errors, totals, fresh.Count,
            lines.Count(l => l.Status is "duplicate" or "recorded"), review), fresh);
    }

    internal sealed record Document(DateOnly Date, string Currency, decimal Total, string? Customer);
    internal async Task<Dictionary<(string, string), Document>> ExistingDocuments(List<ClifRow> rows, CancellationToken ct)
    {
        var numbers = rows.Where(r => r.Section == "invoices").Select(r => r.Text("number")).ToArray();
        Dictionary<(string, string), Document> result = [];
        if (numbers.Length == 0) return result;
        foreach (var row in await db.Invoices.AsNoTracking().Where(r => r.Number != null && r.IssueDate != null &&
            numbers.Contains(r.Number)).Select(r => new { r.Number, r.IssueDate, r.Currency, r.Total, r.CustomerName }).ToListAsync(ct))
            result[(row.IssueDate!.Value.ToString("yyyy"), row.Number!)] = new(row.IssueDate.Value, row.Currency, row.Total, row.CustomerName);
        foreach (var json in await db.ElectronicInvoices.AsNoTracking().Where(r => r.Direction == OpenItemKind.Receivable &&
            numbers.Contains(r.Number)).Select(r => r.Snapshot).ToListAsync(ct))
        {
            var doc = BusinessDirectory.FromJson<ElectronicDocument>(json);
            result[(doc.IssueDate.ToString("yyyy"), doc.Number)] = new(doc.IssueDate, "EUR", doc.Net + doc.Tax, doc.BuyerName);
        }
        foreach (var json in await db.TradeSales.AsNoTracking().Where(r => numbers.Contains(r.Number))
            .Select(r => r.Snapshot).ToListAsync(ct))
        {
            var doc = BusinessDirectory.FromJson<TradeSaleView>(json);
            result[(doc.Sale.IssuedOn.ToString("yyyy"), doc.Number)] = new(doc.Sale.IssuedOn, "EUR", doc.Sale.Amount, null);
        }
        return result;
    }

    public async Task<ImportResult> Confirm(ImportConfirmation input, string actor, CancellationToken ct)
    {
        if (!input.Confirmed) throw new RuleViolation("clifConfirm");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var (preview, fresh) = await Inspect(input.File, ct);
        if (preview.Errors.Count > 0) throw new RuleViolation("clifInvalid", 409);
        if (fresh.Count == 0)
        {
            var existing = await db.ImportBatches.Where(b => b.Digest == preview.Digest).Select(b => (Guid?)b.Id).SingleOrDefaultAsync(ct);
            return new(existing, 0, preview.Duplicates);
        }
        if (input.Review != preview.Review) throw new RuleViolation("clifChanged", 409);
        var batch = new ImportBatch { Id = Guid.CreateVersion7(), Name = input.File.Name, Original = input.File.Content,
            Digest = preview.Digest, Actor = actor, SavedAt = clock.Now, Added = fresh.Count, Duplicates = preview.Duplicates };
        db.ImportBatches.Add(batch);
        foreach (var row in fresh)
            db.ImportProposals.Add(new() { BatchId = batch.Id, Identity = row.Identity, Fingerprint = row.Fingerprint,
                Section = row.Section, Position = row.Position });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(batch.Id, fresh.Count, preview.Duplicates);
    }

    public async Task<List<ImportHistory>> History(int page, CancellationToken ct)
    {
        if (page is < 1 or > 1_000_000) throw new RuleViolation("invalidRequest");
        return await db.ImportBatches.AsNoTracking().OrderByDescending(b => b.SavedAt).ThenByDescending(b => b.Id)
            .Skip((page - 1) * 20).Take(20)
            .Select(b => new ImportHistory(b.Id, b.Name, b.Digest, b.Actor, b.SavedAt, b.Added, b.Duplicates,
                db.ImportProposals.Any(p => p.BatchId == b.Id && p.Section == "customers"))).ToListAsync(ct);
    }

    public async Task<byte[]> Original(Guid id, CancellationToken ct)
    {
        var batch = await db.ImportBatches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id, ct)
            ?? throw new RuleViolation("clifMissing", 404);
        if (ClifReader.Digest(batch.Original) != batch.Digest) throw new RuleViolation("archiveIntegrity", 409);
        return batch.Original;
    }
}
