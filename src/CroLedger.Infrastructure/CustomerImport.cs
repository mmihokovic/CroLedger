using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record CustomerSource(AttachmentInput? File = null, Guid? BatchId = null);
public sealed record CustomerChoice(int Position, CustomerDetails Details);
public sealed record CustomerImportInput(CustomerSource Source, CustomerChoice[]? Choices = null,
    string? Review = null, bool Confirmed = false);
public sealed record CustomerCandidate(int Position, string SourceId, string SourceFile, string? SourceLocation,
    string? TaxId, CustomerDetails Details, string Status, string? Error);
public sealed record CustomerPreview(List<CustomerCandidate> Rows, List<ImportIssue> Errors, string? Review, int Created);

public sealed partial class ImportReview
{
    // Review only the customer section. The ordinary CLIF archive and accounting transfers are independent.
    public async Task<CustomerPreview> ReviewCustomers(CustomerImportInput input, string actor, CancellationToken ct)
    {
        if (input.Confirmed) throw new RuleViolation("clifConfirm");
        return await Customers(input, actor, ct);
    }

    public async Task<CustomerPreview> ImportCustomers(CustomerImportInput input, string actor, CancellationToken ct)
    {
        if (!input.Confirmed || input.Choices is not { Length: > 0 } || string.IsNullOrEmpty(input.Review))
            throw new RuleViolation("clifConfirm");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var result = await Customers(input, actor, ct);
        if (result.Errors.Count != 0 || result.Review != input.Review)
            throw new RuleViolation("clifChanged", 409);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<CustomerPreview> Customers(CustomerImportInput input, string actor, CancellationToken ct)
    {
        var source = input.Source;
        if ((source.File is null) == (source.BatchId is null)) throw new RuleViolation("clifFile");
        if (source.File is { } file && (file.Name.Length is 0 or > 200 ||
            !file.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || file.Name.Any(c => char.IsControl(c) || c is '/' or '\\')))
            throw new RuleViolation("clifFile");
        var content = source.BatchId is { } id ? await Original(id, ct) : source.File!.Content;
        var parsed = ClifReader.Read(content);
        if (parsed.Errors.Count != 0 || parsed.Business is not { } business)
            return new([], parsed.Errors, null, 0);
        var profile = await directory.GetTaxpayer(ct) ?? throw new RuleViolation("profileRequired", 409);
        if (!business.GetProperty("oib").ValueEquals(profile.Oib) ||
            !business.GetProperty("form").ValueEquals(profile.Form == TaxpayerForm.Obrt ? "obrt" : "jdoo"))
            return new([], [new("$.business", "clifBusiness")], null, 0);

        var rows = parsed.Rows.Where(r => r.Section == "customers").ToArray();
        if (rows.Length == 0) return new([], [new("$.customers", "customerImportEmpty")], null, 0);
        var choices = new Dictionary<int, CustomerDetails>();
        foreach (var choice in input.Choices ?? [])
        {
            if (choice is null || choice.Position < 0 || choice.Position >= rows.Length ||
                !choices.TryAdd(choice.Position, choice.Details))
                throw new RuleViolation("clifInvalid");
        }
        var keys = rows.Select(r => r.Identity).ToArray();
        var applied = await db.ImportedCustomers.AsNoTracking().Where(c => keys.Contains(c.Identity))
            .ToDictionaryAsync(c => c.Identity, c => c.Fingerprint, ct);
        var proposals = await db.ImportProposals.AsNoTracking().Where(c => keys.Contains(c.Identity))
            .ToDictionaryAsync(c => c.Identity, c => c.Fingerprint, ct);
        var conflicts = rows.GroupBy(r => r.Identity).Where(g => g.Select(r => r.Fingerprint).Distinct().Count() > 1)
            .Select(g => g.Key).ToHashSet();

        var matchKeys = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var json in db.Customers.AsNoTracking().Select(r => r.DetailsJson).AsAsyncEnumerable().WithCancellation(ct))
            matchKeys.UnionWith(CustomerKeys(BusinessDirectory.FromJson<CustomerDetails>(json)));
        var seen = new HashSet<string>();
        var candidates = new List<CustomerCandidate>();
        var pending = new List<(ClifRow Row, CustomerDetails Details)>();
        foreach (var row in rows)
        {
            string? Field(string key) => row.Data.TryGetProperty(key, out var value) ? value.GetString() : null;
            var taxId = Field("taxId");
            var selected = choices.TryGetValue(row.Position, out var edited);
            var details = edited ?? new CustomerDetails(row.Text("name"), Field("address") ?? "", row.Text("country"),
                null, CustomerKind.Unknown, taxId, null, profile.Currency, profile.Language, profile.PaymentTermsDays);
            string? error = null;
            var status = "new";
            if (conflicts.Contains(row.Identity) ||
                proposals.TryGetValue(row.Identity, out var proposed) && proposed != row.Fingerprint ||
                applied.TryGetValue(row.Identity, out var saved) && saved != row.Fingerprint)
                status = "conflict";
            else if (applied.ContainsKey(row.Identity)) status = "imported";
            else if (!seen.Add(row.Identity)) status = "duplicate";
            else
            {
                try
                {
                    if (details.EurAccount != null || details.GbpAccount != null || !Enum.IsDefined(details.Kind))
                        throw new RuleViolation("clifValue");
                    details = Validation.Customer(details);
                    var identifiers = CustomerKeys(details).ToArray();
                    if (identifiers.Any(matchKeys.Contains)) status = "similar";
                    else if (input.Choices == null || selected)
                    {
                        matchKeys.UnionWith(identifiers);
                        if (selected) pending.Add((row, details));
                    }
                }
                catch (RuleViolation ex) { status = "invalid"; error = ex.Code; }
            }
            candidates.Add(new(row.Position, row.Text("id"), row.Text("sourceFile"), Field("sourceLocation"),
                taxId, details, status, error));
        }

        // Bind confirmation to the exact selected and edited data. Revalidate under the same lock as manual edits.
        var review = choices.Count > 0 && pending.Count == choices.Count
            ? ClifReader.Digest(JsonSerializer.SerializeToUtf8Bytes(new
            {
                actor, source.BatchId, digest = ClifReader.Digest(content),
                selected = pending.Select(p => new { p.Row.Identity, p.Details })
            })) : null;
        if (!input.Confirmed) return new(candidates, [], review, 0);
        if (review == null || review != input.Review) throw new RuleViolation("clifChanged", 409);
        foreach (var (row, details) in pending)
        {
            var customer = BusinessDirectory.NewCustomer(Guid.CreateVersion7(), details);
            db.Customers.Add(customer);
            db.ImportedCustomers.Add(new()
            {
                Identity = row.Identity, Fingerprint = row.Fingerprint, CustomerId = customer.Id,
                BatchId = source.BatchId, SourceFile = row.Text("sourceFile"),
                SourceLocation = candidates[row.Position].SourceLocation, Actor = actor, SavedAt = clock.Now
            });
        }
        return new([], [], review, pending.Count);
    }

    private static IEnumerable<string> CustomerKeys(CustomerDetails customer)
    {
        static string Normal(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        yield return $"name:{customer.BillingCountry}:{Normal(customer.Name)}";
        if (!string.IsNullOrWhiteSpace(customer.BusinessIdentifier))
            yield return $"id:{customer.BillingCountry}:{Normal(customer.BusinessIdentifier)}";
        if (!string.IsNullOrWhiteSpace(customer.VatIdentifier))
            yield return $"vat:{Normal(customer.VatIdentifier)}";
    }
}
