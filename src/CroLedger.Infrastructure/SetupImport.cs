using System.Text.Json;
using System.Text.Json.Nodes;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record SetupRequest(string Json, string? Review = null, bool Confirmed = false);
public sealed record SetupResult(JsonObject Data, List<ImportIssue> Errors, string? Review, bool Applied,
    TaxpayerDetails? Current, TaxpayerDetails? Proposed, JsonNode? PreviousSources);

public sealed partial class BusinessDirectory
{
    // Private import evidence belongs to settings, never to the taxpayer DTO embedded in invoices.
    private static string WithSetup(TaxpayerDetails profile, JsonNode? evidence)
    {
        var node = JsonSerializer.SerializeToNode(profile)!.AsObject();
        if (evidence != null) node["SetupEvidence"] = evidence.DeepClone();
        return node.ToJsonString();
    }

    public async Task<SetupResult> Setup(SetupRequest request, bool apply, string actor, BusinessClock clock, CancellationToken ct)
    {
        if (mode.IsDemo) throw new RuleViolation("demoProfile",409);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (apply) await db.LockInstallation(ct);
        var row = await db.Taxpayers.SingleOrDefaultAsync(ct);
        var current = row == null ? null : FromJson<TaxpayerDetails>(row.DetailsJson);
        var check = SetupImport.Check(request.Json,current);
        var previous = row == null ? null : JsonNode.Parse(row.DetailsJson)!["SetupEvidence"];
        var evidence = previous?.DeepClone().AsObject() ?? new JsonObject();
        var proposal = check.Profile;
        var latest = await db.TradeRevisions.AsNoTracking().OrderByDescending(r=>r.Version).FirstOrDefaultAsync(ct);
        if (proposal != null && check.Tax != null)
        {
            var same = current == proposal && JsonNode.DeepEquals(previous?["full"],check.Data) &&
                latest?.Snapshot == JsonSerializer.Serialize(check.Tax);
            if ((current != null || latest != null) && !same)
                check.Errors.Add(new("business","setupBanksOnly"));
            evidence["full"] = check.Data.DeepClone();
        }
        if (proposal != null && check.Errors.Count == 0)
        {
            foreach (var group in check.Data["accounts"]!.AsArray().GroupBy(a=>a!["currency"]!.ToString()))
            {
                var entries = new JsonArray();
                foreach (var account in group) entries.Add(account!.DeepClone());
                evidence[group.Key] = new JsonObject { ["accounts"] = entries, ["sources"] = check.Data["sources"]?.DeepClone() };
            }
            if (current?.Iban != proposal.Iban && await db.Journal.AnyAsync(ct))
                check.Errors.Add(new("accounts","fixedBookAccount"));
        }
        var review = check.Errors.Count == 0 ? ClifReader.Digest(JsonSerializer.SerializeToUtf8Bytes(
            new { request.Json, row?.DetailsJson, latest?.Version, actor })) : null;
        if (!apply) return new(check.Data,check.Errors,review,false,current,proposal,previous);
        if (review == null || proposal == null || !request.Confirmed || request.Review != review)
            throw new RuleViolation("setupChanged",409);
        if (current != proposal || !JsonNode.DeepEquals(previous,evidence))
        {
            var json = WithSetup(proposal,evidence);
            if (row == null) db.Taxpayers.Add(new() { Id = 1, DetailsJson = json });
            else row.DetailsJson = json;
            if (check.Tax != null && latest == null)
                db.TradeRevisions.Add(new TradeRevision { Id = Guid.NewGuid(), Version = 1, Actor = actor,
                    SavedAt = clock.Now, Snapshot = JsonSerializer.Serialize(check.Tax) });
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return new(check.Data,check.Errors,null,true,current,proposal,previous);
    }
}
