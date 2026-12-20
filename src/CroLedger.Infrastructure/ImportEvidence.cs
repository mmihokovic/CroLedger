using System.IO.Compression;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record LinkEvidence(AttachmentInput File, string[] Identities);
public sealed record EvidenceLink(Guid Id, string Identity, string Name, string Digest, int Size, string Actor, DateTimeOffset SavedAt);

public sealed partial class ImportTransfer
{
    private static RuleViolation Invalid() => new("transferInvalid");
    private static RuleViolation Conflict() => new("transferConflict", 409);

    private static bool ValidFile(AttachmentInput file)
    {
        if (file.Content is not { Length: > 0 and <= 1_000_000 } || file.Name is not { Length: > 0 and <= 200 } ||
            file.Name.Any(c => char.IsControl(c) || c is '/' or '\\' or ':')) return false;
        switch (Path.GetExtension(file.Name).ToLowerInvariant())
        {
            case ".pdf": return file.Content.AsSpan().StartsWith("%PDF-"u8);
            case ".xls": return file.Content.AsSpan().StartsWith(new byte[] { 208, 207, 17, 224, 161, 177, 26, 225 });
            case ".xlsx":
                try
                {
                    using var zip = new ZipArchive(new MemoryStream(file.Content));
                    return zip.GetEntry("xl/workbook.xml") != null && zip.GetEntry("[Content_Types].xml") != null;
                }
                catch (InvalidDataException) { return false; }
            default: return false;
        }
    }

    private Task<List<EvidenceLink>> Links(Guid batch, CancellationToken ct) =>
        (from link in db.ImportLinks.AsNoTracking()
         join doc in db.ImportDocuments on link.DocumentId equals doc.Id
         where link.BatchId == batch
         orderby link.Identity, doc.Id
         select new EvidenceLink(doc.Id, link.Identity, link.Name, doc.Digest, doc.Original.Length, link.Actor, link.SavedAt))
        .ToListAsync(ct);

    public async Task<List<EvidenceLink>> Attach(Guid batch, LinkEvidence input, string actor, CancellationToken ct)
    {
        if (input.File == null || !ValidFile(input.File) || input.Identities is not { Length: > 0 and <= 1000 })
            throw new RuleViolation("transferFile");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var rows = await Rows(batch, ct);
        var ids = rows.Select(r => r.Identity).ToHashSet();
        if (input.Identities.Any(id => !ids.Contains(id))) throw Invalid();
        var digest = ClifReader.Digest(input.File.Content);
        var id = await db.ImportDocuments.Where(d => d.Digest == digest).Select(d => d.Id).SingleOrDefaultAsync(ct);
        if (id == Guid.Empty)
        {
            id = Guid.CreateVersion7();
            db.ImportDocuments.Add(new() { Id = id, Digest = digest, Original = input.File.Content });
        }
        var previous = await db.ImportLinks.Where(l => l.BatchId == batch && l.DocumentId == id)
            .Select(l => l.Identity).ToArrayAsync(ct);
        var fresh = input.Identities.Except(previous).ToArray();
        if (fresh.Length > 0 && await db.AppliedImports.AnyAsync(a => a.BatchId == batch, ct)) throw Conflict();
        foreach (var identity in fresh)
            db.ImportLinks.Add(new() { BatchId = batch, DocumentId = id, Name = input.File.Name, Identity = identity,
                Actor = actor, SavedAt = Now });
        await db.SaveChangesAsync(ct);
        var links = await Links(batch, ct);
        await tx.CommitAsync(ct);
        return links;
    }

    public async Task<AttachmentInput> Download(Guid id, Guid batch, CancellationToken ct)
    {
        await Rows(batch, ct);
        var file = await (from link in db.ImportLinks.AsNoTracking()
                          join doc in db.ImportDocuments on link.DocumentId equals doc.Id
                          where link.DocumentId == id && link.BatchId == batch
                          orderby link.Identity
                          select new { link.Name, doc.Original, doc.Digest }).FirstOrDefaultAsync(ct)
            ?? throw new RuleViolation("clifMissing", 404);
        if (ClifReader.Digest(file.Original) != file.Digest) throw new RuleViolation("archiveIntegrity", 409);
        return new(file.Name, file.Original);
    }
}
