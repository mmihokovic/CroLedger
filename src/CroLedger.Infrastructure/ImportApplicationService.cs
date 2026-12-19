using System.Data;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record ApplyImport(Guid Id, string Source, DateOnly Cutover, ImportAdjustment[] Adjustments,
    string? Suffix, bool ConfirmSeries, bool Confirmed);
public sealed record TransferReceipt(Guid Id, DateOnly Cutover, string Actor, DateTimeOffset SavedAt,
    ImportAdjustment[] Adjustments, string? Next, string? ReversalReason, string? ReversedBy, DateTimeOffset? ReversedAt);
public sealed record TransferView(Guid BatchId, string Source, DateOnly Today, List<ClifRow> Rows,
    List<EvidenceLink> Links, SeriesPreview Numbering, string[] Blockers, List<TransferReceipt> Results);

public sealed partial class ImportTransfer
{
    public async Task<TransferView> Preview(Guid batch, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        return await Read(batch, ct);
    }

    private async Task<TransferView> Read(Guid batch, CancellationToken ct)
    {
        var owner = await directory.RequireObrtProfile(ct);
        var rows = await Rows(batch, ct);
        var links = await Links(batch, ct);
        var numbering = await Numbering(owner, rows, ct);
        var blockers = new List<string>();
        var results = await Results(batch, ct);
        if (rows.Count == 0) blockers.Add("transferEmpty");
        if (results.Any(r => r.ReversedAt == null)) blockers.Add("transferApplied");
        var existing = await review.ExistingDocuments(rows, ct);
        if (rows.Any(r => r.Section == "invoices" && existing.ContainsKey((r.Text("issueDate")[..4], r.Text("number")))))
            blockers.Add("clifConflict");
        var keys = rows.Select(r => r.Identity).ToArray();
        if (await db.ActiveHistory.AnyAsync(h => keys.Contains(h.Identity), ct) ||
            await db.OpeningBalances.AnyAsync(o => keys.Contains(o.Identity) &&
                db.AppliedImports.Any(a => a.Id == o.ApplicationId && a.BatchId != batch), ct))
        {
            if (!blockers.Contains("transferApplied")) blockers.Add("clifConflict");
        }
        var years = await db.YearRevisions.OrderBy(r => r.Year).ThenBy(r => r.Version)
            .Select(r => new { r.Year, r.Version, r.Action }).ToArrayAsync(ct);
        var switches = await db.Conversions.OrderBy(c => c.Year).Select(c => new { c.Year, c.BooksFrom }).ToArrayAsync(ct);
        var source = ClifReader.Digest(JsonSerializer.SerializeToUtf8Bytes(new
        {
            batch, owner.Oib, owner.FirstNumber, rows, links, numbering, results, years, switches, blockers, clock.Today
        }));
        return new(batch, source, clock.Today, rows, links, numbering, blockers.ToArray(), results);
    }

    public async Task<List<TransferReceipt>> Results(Guid batch, CancellationToken ct)
    {
        var owner = await directory.RequireObrtProfile(ct);
        var records = await db.ImportApplications.AsNoTracking().Where(a => a.BatchId == batch && a.Oib == owner.Oib)
            .OrderByDescending(a => a.SavedAt).ThenByDescending(a => a.Id).ToListAsync(ct);
        return records.Select(a =>
        {
            var cmd = BusinessDirectory.FromJson<ApplyImport>(a.Request);
            var series = BusinessDirectory.FromJson<SeriesPreview>(a.Snapshot);
            return new TransferReceipt(a.Id, a.Cutover, a.Actor, a.SavedAt, cmd.Adjustments,
                series.Choices.SingleOrDefault(c => c.Suffix == cmd.Suffix)?.Next,
                a.ReversalReason, a.ReversedBy, a.ReversedAt);
        }).ToList();
    }

    public async Task<Guid> Apply(Guid batch, ApplyImport cmd, string actor, CancellationToken ct)
    {
        if (cmd.Id == Guid.Empty || !cmd.Confirmed || cmd.ConfirmSeries != (cmd.Suffix != null)) throw Invalid();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var owner = await directory.RequireObrtProfile(ct);
        var request = JsonSerializer.Serialize(cmd);
        var old = await db.ImportApplications.SingleOrDefaultAsync(a => a.Id == cmd.Id, ct);
        if (old != null)
            return old.Request == request && old.BatchId == batch && old.Oib == owner.Oib ? old.Id : throw Conflict();
        var view = await Read(batch, ct);
        if (view.Source != cmd.Source || view.Blockers.Length > 0) throw Conflict();
        var changes = await db.Conversions.Where(c => c.Oib == owner.Oib).Select(c => new { c.BooksFrom, c.Snapshot }).ToListAsync(ct);
        foreach (var change in changes)
        {
            var opening = BusinessDirectory.FromJson<ConversionSnapshot>(change.Snapshot).Opening;
            if (view.Rows.Any(r => r.Section == "invoices" && On(r, "issueDate") < change.BooksFrom &&
                (cmd.Cutover <= change.BooksFrom || opening.Any(o => o.Side == "in" && o.Issued.Year == On(r, "issueDate").Year &&
                    string.Equals(o.Number, r.Text("number"), StringComparison.OrdinalIgnoreCase)))))
                throw new RuleViolation("transferConversion", 409);
        }
        await StageOpenings(cmd.Id, cmd.Cutover, view.Rows, view.Links, cmd.Adjustments, ct);
        if (cmd.Suffix == null && view.Numbering.Choices.Any(c => c.Suffix == (view.Numbering.Mapped ?? "") &&
            c.Last > view.Numbering.Previous)) throw new RuleViolation("transferSeries", 409);
        if (cmd.Suffix != null) await MapSeries(cmd.Id, view.Numbering, cmd.Suffix, ct);
        db.ImportApplications.Add(new() { Id = cmd.Id, BatchId = batch, Oib = owner.Oib, Actor = actor, SavedAt = Now,
            Request = request, Cutover = cmd.Cutover, Snapshot = JsonSerializer.Serialize(view.Numbering) });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return cmd.Id;
    }
}
