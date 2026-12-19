using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

internal sealed class ImportApplication
{
    public Guid Id { get; init; }
    public Guid BatchId { get; init; }
    public required string Oib { get; init; }
    public DateOnly Cutover { get; init; }
    public required string Request { get; init; }
    public required string Snapshot { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
    public Guid? ReversalId { get; set; }
    public string? ReversalReason { get; set; }
    public string? ReversedBy { get; set; }
    public DateTimeOffset? ReversedAt { get; set; }
}

internal sealed class HistoricalInvoice
{
    public Guid Id { get; init; }
    public Guid ApplicationId { get; init; }
    public required string Identity { get; init; }
    public required string Number { get; init; }
    public DateOnly Issued { get; init; }
    public required string Customer { get; init; }
    public required string Data { get; init; }
    public decimal Paid { get; init; }
}

internal sealed class OpeningBalance
{
    public Guid ApplicationId { get; init; }
    public required string Identity { get; init; }
    public required string Account { get; init; }
    public required string Currency { get; init; }
    public DateOnly On { get; init; }
    public decimal Amount { get; init; }
}

internal sealed class ImportSourceDocument
{
    public Guid Id { get; init; }
    public required string Digest { get; init; }
    public required byte[] Original { get; init; }
}

internal sealed class ImportDocumentLink
{
    public Guid BatchId { get; init; }
    public required string Identity { get; init; }
    public Guid DocumentId { get; init; }
    public required string Name { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
}

internal sealed class InvoiceSeriesMapping
{
    public Guid ApplicationId { get; init; }
    public int Year { get; init; }
    public required string Series { get; init; }
    public required string Suffix { get; init; }
    public int Last { get; init; }
    public int Previous { get; init; }
}

public sealed partial class CroLedgerDb
{
    internal DbSet<ImportApplication> ImportApplications => Set<ImportApplication>();
    internal DbSet<HistoricalInvoice> HistoricalInvoices => Set<HistoricalInvoice>();
    internal DbSet<OpeningBalance> OpeningBalances => Set<OpeningBalance>();
    internal DbSet<ImportDocumentLink> ImportLinks => Set<ImportDocumentLink>();
    internal DbSet<ImportSourceDocument> ImportDocuments => Set<ImportSourceDocument>();
    internal DbSet<InvoiceSeriesMapping> ImportSeries => Set<InvoiceSeriesMapping>();
    internal IQueryable<ImportApplication> AppliedImports => ImportApplications.Where(a => a.ReversalId == null);
    internal IQueryable<HistoricalInvoice> ActiveHistory => HistoricalInvoices.Where(h =>
        AppliedImports.Any(a => a.Id == h.ApplicationId));

    private static void ConfigureHistory(ModelBuilder builder)
    {
        var app = builder.Entity<ImportApplication>();
        app.ToTable("import_applications").HasKey(a => a.Id);
        app.HasIndex(a => a.BatchId).IsUnique().HasFilter("\"ReversalId\" IS NULL");
        app.HasIndex(a => a.ReversalId).IsUnique();
        app.HasOne<ImportBatch>().WithMany().HasForeignKey(a => a.BatchId).OnDelete(DeleteBehavior.Restrict);
        var invoice = builder.Entity<HistoricalInvoice>();
        invoice.ToTable("historical_invoices").HasKey(h => h.Id);
        invoice.HasIndex(h => new { h.ApplicationId, h.Identity }).IsUnique();
        invoice.HasIndex(h => new { h.Number, h.Issued });
        invoice.HasOne<ImportApplication>().WithMany().HasForeignKey(h => h.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        var opening = builder.Entity<OpeningBalance>();
        opening.ToTable("import_openings").HasKey(o => new { o.ApplicationId, o.Identity });
        opening.HasOne<ImportApplication>().WithMany().HasForeignKey(o => o.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        var doc = builder.Entity<ImportSourceDocument>();
        doc.ToTable("import_documents").HasKey(d => d.Id);
        doc.HasIndex(d => d.Digest).IsUnique();
        var link = builder.Entity<ImportDocumentLink>();
        link.ToTable("import_document_links").HasKey(l => new { l.BatchId, l.Identity, l.DocumentId });
        link.HasOne<ImportBatch>().WithMany().HasForeignKey(l => l.BatchId).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<ImportSourceDocument>().WithMany().HasForeignKey(l => l.DocumentId).OnDelete(DeleteBehavior.Restrict);
        var mapping = builder.Entity<InvoiceSeriesMapping>();
        mapping.ToTable("import_series").HasKey(m => m.ApplicationId);
        mapping.Property(m => m.ApplicationId).ValueGeneratedNever();
        mapping.HasOne<ImportApplication>().WithMany().HasForeignKey(m => m.ApplicationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed record HistoricalRow(Guid Id, Guid BatchId, string Identity, JsonElement Data, decimal Paid, decimal Open);

public sealed partial class ImportTransfer(CroLedgerDb db, BusinessDirectory directory, ImportReview review, BusinessClock clock)
{
    internal async Task<List<ClifRow>> Rows(Guid batch, CancellationToken ct)
    {
        var owner = await directory.RequireObrtProfile(ct);
        var file = ClifReader.Read(await review.Original(batch, ct));
        if (file.Errors.Count > 0 || file.Business is not { } business ||
            !business.GetProperty("oib").ValueEquals(owner.Oib) || !business.GetProperty("form").ValueEquals("obrt"))
            throw new RuleViolation("clifBusiness", 409);
        var accepted = await db.ImportProposals.Where(p => p.BatchId == batch &&
            (p.Section == "invoices" || p.Section == "openingBalances")).ToDictionaryAsync(p => p.Identity, ct);
        var rows = file.Rows.Where(r => accepted.TryGetValue(r.Identity, out var p) &&
            p.Position == r.Position && p.Fingerprint == r.Fingerprint).ToList();
        if (rows.Count != accepted.Count) throw new RuleViolation("archiveIntegrity", 409);
        return rows;
    }

    public async Task<List<HistoricalRow>> Invoices(string? search, int page, CancellationToken ct)
    {
        var owner = await directory.RequireObrtProfile(ct);
        var pattern = BusinessDirectory.SearchPattern(search);
        var query = from h in db.HistoricalInvoices.AsNoTracking()
                    join a in db.AppliedImports on h.ApplicationId equals a.Id
                    where a.Oib == owner.Oib
                    select new { Invoice = h, a.BatchId, Paid = h.Paid + db.StandaloneReceipts
                        .Where(r => r.HistoricalInvoiceId == h.Id && r.ReversalId == null).Sum(r => r.Amount) };
        if (pattern != null)
            query = query.Where(r => EF.Functions.ILike(r.Invoice.Customer, pattern, "\\") ||
                EF.Functions.ILike(r.Invoice.Number, pattern, "\\"));
        var result = await query.OrderByDescending(r => r.Invoice.Issued).ThenBy(r => r.Invoice.Id)
            .Skip((BusinessDirectory.PageNumber(page) - 1) * 20).Take(20).ToListAsync(ct);
        return result.Select(r =>
        {
            var data = JsonSerializer.Deserialize<JsonElement>(r.Invoice.Data);
            return new HistoricalRow(r.Invoice.Id, r.BatchId, r.Invoice.Identity, data, r.Paid,
                decimal.Parse(data.GetProperty("total").GetString()!, System.Globalization.CultureInfo.InvariantCulture) - r.Paid);
        }).ToList();
    }

    private DateTimeOffset Now => clock.Now;
}
