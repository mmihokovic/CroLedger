using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record ReverseImport(Guid Id, Guid ApplicationId, string Reason, bool Confirmed);

public sealed partial class ImportTransfer
{
    private static RuleViolation Dependent() => new("transferDependent", 409);

    public async Task<Guid> Reverse(Guid batch, ReverseImport cmd, string actor, CancellationToken ct)
    {
        if (cmd.Id == Guid.Empty || !cmd.Confirmed) throw Invalid();
        var reason = Validation.Require(cmd.Reason, 500, "transferInvalid");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var owner = await directory.RequireObrtProfile(ct);
        var app = await db.ImportApplications.SingleOrDefaultAsync(a => a.Id == cmd.ApplicationId &&
            a.BatchId == batch && a.Oib == owner.Oib, ct) ?? throw Conflict();
        if (app.ReversalId != null)
            return app.ReversalId == cmd.Id && app.ReversalReason == reason ? cmd.Id : throw Conflict();
        if (await db.ImportApplications.AnyAsync(a => a.ReversalId == cmd.Id, ct)) throw Conflict();
        await db.RequireOpenYear(app.Cutover.Year, ct);

        if (await db.StandaloneReceipts.AnyAsync(r => r.ReversalId == null &&
            db.HistoricalInvoices.Any(h => h.ApplicationId == app.Id && h.Id == r.HistoricalInvoiceId), ct))
            throw Dependent();
        var keys = (await db.HistoricalInvoices.Where(h => h.ApplicationId == app.Id)
            .Select(h => h.Identity).ToListAsync(ct)).Select(key => "history-" + key).ToHashSet();
        if (keys.Count > 0)
        {
            var packages = await db.Handovers.AsNoTracking().Where(h => h.Oib == owner.Oib && h.Reviewed &&
                h.Year >= app.Cutover.Year).Select(h => h.Request).ToListAsync(ct);
            if (packages.Any(json => BusinessDirectory.FromJson<SaveHandover>(json).Notes.Items.Any(i => keys.Contains(i.Key))))
                throw Dependent();
            var links = await db.TransferMovements.Where(m => m.Oib == owner.Oib && m.Year >= app.Cutover.Year)
                .Select(m => m.Request).ToListAsync(ct);
            if (links.Any(json => BusinessDirectory.FromJson<RecordMovement>(json).Item is { } key && keys.Contains(key)))
                throw Dependent();
        }
        var mapping = await db.ImportSeries.SingleOrDefaultAsync(m => m.ApplicationId == app.Id, ct);
        if (mapping != null)
        {
            await db.RequireOpenYear(mapping.Year, ct);
            var sequence = await db.InvoiceSequences.FindAsync([mapping.Year, mapping.Series], ct);
            if (sequence == null || sequence.LastNumber != mapping.Last ||
                await db.ActiveMappings.AnyAsync(m => m.Year == mapping.Year && m.Series == mapping.Series &&
                    m.ApplicationId != app.Id && m.Last >= mapping.Last, ct)) throw Dependent();
            // Only undo an unused reservation. Issuance always increments this counter under the same lock.
            if (BusinessDirectory.FromJson<SeriesPreview>(app.Snapshot).CreatedSequence) db.InvoiceSequences.Remove(sequence);
            else sequence.LastNumber = mapping.Previous;
        }
        app.ReversalId = cmd.Id;
        app.ReversalReason = reason;
        app.ReversedAt = Now;
        app.ReversedBy = actor;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return cmd.Id;
    }
}
