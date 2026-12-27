using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Domain;

namespace CroLedger.Application;

public sealed record ClifRow(string Section, int Position, JsonElement Data, string Identity, string Fingerprint)
{
    public string Path => $"$.{Section}[{Position}]";
    public string Text(string name) => Data.GetProperty(name).GetString()!;
    public decimal Amount(string name) => decimal.Parse(Text(name), CultureInfo.InvariantCulture);
}

public sealed record ClifFile(JsonElement? Business, List<ClifRow> Rows, List<ImportIssue> Errors);

public static class ClifReader
{
    public static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static ClifFile Read(byte[] content)
    {
        if (content.Length is 0 or > ClifSchema.Limit) return new(null, [], [new("$", "clifSize")]);
        var errors = new List<ImportIssue>();
        JsonElement root;
        try
        {
            var start = content.AsSpan().StartsWith("\uFEFF"u8) ? 3 : 0;
            using var doc = JsonDocument.Parse(content.AsMemory(start), new JsonDocumentOptions
                { MaxDepth = 12, AllowDuplicateProperties = false });
            root = doc.RootElement.Clone();
            ClifSchema.Validate(root, errors);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return new(null, [], [new("$", "clifJson")]);
        }
        if (errors.Count != 0) return new(null, [], errors);

        var business = root.GetProperty("business");
        if (!business.GetProperty("form").ValueEquals("obrt") && business.TryGetProperty("regime", out _))
            errors.Add(new("$.business.regime", "clifValue"));
        var sections = root.EnumerateObject().Where(f => f.Value.ValueKind == JsonValueKind.Array).ToArray();
        if (sections.Sum(s => s.Value.GetArrayLength()) > ClifSchema.MaxRows)
            return new(business, [], [new("$", "clifSize")]);
        List<ClifRow> rows = [];
        foreach (var section in sections)
        {
            var index = 0;
            foreach (var data in section.Value.EnumerateArray())
            {
                var row = new ClifRow(section.Name, index++, data, Identity(section.Name, data), Fingerprint(data));
                rows.Add(row);
                if (errors.Count < 100) ValidateRow(row, errors);
            }
        }
        if (errors.Count == 0) CheckAllocations(rows, errors);
        return new(business, rows, errors);
    }

    // Only check links explicitly supplied in this file. Matching and posting are separate operations.
    private static void CheckAllocations(List<ClifRow> rows, List<ImportIssue> errors)
    {
        if (!rows.Any(r => r.Section == "payments")) return;
        var unique = rows.DistinctBy(r => r.Identity).ToList();
        var invoices = unique.Where(r => r.Section == "invoices")
            .ToDictionary(r => (r.Text("issueDate")[..4], r.Text("number")));
        var transactions = unique.Where(r => r.Section == "transactions")
            .ToDictionary(r => (r.Text("bank"), BankId(r.Text("transactionId"))));
        Dictionary<string, decimal> allocated = [];
        foreach (var payment in unique.Where(r => r.Section == "payments"))
        {
            var date = payment.Text("invoiceIssueDate");
            var currency = payment.Text("currency");
            var amount = payment.Amount("amount");
            if (invoices.TryGetValue((date[..4], payment.Text("invoiceNumber")), out var invoice))
            {
                allocated[invoice.Identity] = allocated.GetValueOrDefault(invoice.Identity) + amount;
                if (invoice.Text("issueDate") != date || invoice.Text("currency") != currency ||
                    allocated[invoice.Identity] > invoice.Amount("total"))
                    errors.Add(new(payment.Path + ".invoiceNumber", "clifAllocation"));
            }
            if (transactions.TryGetValue((payment.Text("bank"), BankId(payment.Text("transactionId"))), out var tx))
            {
                allocated[tx.Identity] = allocated.GetValueOrDefault(tx.Identity) + amount;
                if (tx.Text("currency") != currency || tx.Text("type") != "transfer" ||
                    allocated[tx.Identity] > tx.Amount("amount"))
                    errors.Add(new(payment.Path + ".transactionId", "clifAllocation"));
            }
        }
    }

    public static string BankId(string id) => Guid.TryParse(id, out var guid) ? guid.ToString() : id;

    private static string Identity(string section, JsonElement row)
    {
        string Field(string key) => row.GetProperty(key).GetString()!;
        string[] fields = section switch
        {
            "invoices" => [Field("issueDate")[..4], Field("number")],
            "expenses" => [Field("supplierId"), Field("issueDate")[..4], Field("number")],
            "transactions" => [Field("bank"), BankId(Field("transactionId"))],
            "payments" => [Field("bank"), BankId(Field("transactionId")), Field("invoiceIssueDate")[..4], Field("invoiceNumber")],
            "exchangeRates" => [Field("provider"), Field("date"), Field("currency")],
            "openingBalances" => [Field("account"), Field("date"), Field("currency")],
            "customers" or "suppliers" or "taxRecords" => [Field("id")],
            _ => throw new InvalidOperationException()
        };
        return Digest(JsonSerializer.SerializeToUtf8Bytes(new { section, fields }));
    }

    // Source location can move on overlapping statements. Preserve line order and exact textual identifiers.
    private static string Fingerprint(JsonElement data)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            void WriteObject(JsonElement item)
            {
                writer.WriteStartObject();
                foreach (var field in item.EnumerateObject().OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    if (field.Name is "sourceFile" or "sourceLocation" or "uncertainFields") continue;
                    writer.WritePropertyName(field.Name);
                    if (field.Name == "lines")
                    {
                        writer.WriteStartArray();
                        foreach (var line in field.Value.EnumerateArray()) WriteObject(line);
                        writer.WriteEndArray();
                    }
                    else if (field.Name == "transactionId") writer.WriteStringValue(BankId(field.Value.GetString()!));
                    else if (field.Name is "quantity" or "unitPrice" or "discountPercent" or "discountAmount" or "lineTotal" or "tax" or "total" or "amount" or "fee" or "eurPerUnit")
                        writer.WriteStringValue(Number(item, field.Name).ToString("G29", CultureInfo.InvariantCulture));
                    else field.Value.WriteTo(writer);
                }
                writer.WriteEndObject();
            }
            WriteObject(data);
        }
        return Digest(buffer.ToArray());
    }

    private static decimal Number(JsonElement obj, string key) =>
        decimal.Parse(obj.GetProperty(key).GetString()!, CultureInfo.InvariantCulture);

    private static decimal Discounted(JsonElement item, decimal basis, string path, List<ImportIssue> errors)
    {
        var percentage = item.TryGetProperty("discountPercent", out _);
        var fixedAmount = item.TryGetProperty("discountAmount", out _);
        if (!percentage && !fixedAmount) return basis;
        var rate = percentage ? Number(item, "discountPercent") : 0m;
        if (rate is < 0 or > 100)
        {
            errors.Add(new(path + ".discountPercent", "clifDiscountInvalid"));
            return basis;
        }
        var calculated = Money.Round(basis * rate / 100m);
        var amount = fixedAmount ? Number(item, "discountAmount") : calculated;
        if (amount < 0 || amount > basis || (percentage && calculated != amount))
        {
            errors.Add(new(path + ".discountAmount", "clifDiscountInvalid"));
            return basis;
        }
        return basis - amount;
    }

    private static void ValidateRow(ClifRow row, List<ImportIssue> errors)
    {
        void Error(string field, string code = "clifValue") => errors.Add(new(row.Path + "." + field, code));
        var data = row.Data;
        if (data.TryGetProperty("uncertainFields", out _)) Error("uncertainFields", "clifUncertain");
        if (row.Text("sourceFile") is "." or "..") Error("sourceFile");
        switch (row.Section)
        {
            case "invoices":
            case "expenses":
                if (data.TryGetProperty("dueDate", out _) && string.CompareOrdinal(row.Text("dueDate"), row.Text("issueDate")) < 0)
                    Error("dueDate", "clifDate");
                var total = row.Amount("total");
                var tax = data.TryGetProperty("tax", out _) ? row.Amount("tax") : 0m;
                if (total <= 0m) Error("total");
                if (tax < 0m || tax > total) Error("tax");
                if (!data.TryGetProperty("lines", out var lines))
                {
                    if (data.TryGetProperty("discountAmount", out _) || data.TryGetProperty("discountPercent", out _))
                        Error("lines", "clifRequired");
                    break;
                }
                var sum = 0m;
                var i = 0;
                foreach (var line in lines.EnumerateArray())
                {
                    var qty = Number(line, "quantity");
                    if (qty <= 0m) Error($"lines[{i}].quantity");
                    var gross = Money.Round(qty * Number(line, "unitPrice"));
                    var lineNet = Discounted(line, gross, $"{row.Path}.lines[{i}]", errors);
                    if (line.TryGetProperty("lineTotal", out _) && lineNet != Number(line, "lineTotal"))
                        Error($"lines[{i}].lineTotal", "clifMath");
                    if (line.TryGetProperty("total", out _) && lineNet != Number(line, "total"))
                        Error($"lines[{i}].total", "clifMath");
                    sum += lineNet;
                    i++;
                }
                if (Discounted(data, sum, row.Path, errors) + tax != total) Error("total", "clifMath");
                break;
            case "transactions":
                if (row.Amount("amount") == 0m) Error("amount");
                if (row.Amount("fee") < 0m) Error("fee");
                break;
            case "payments":
                if (row.Amount("amount") <= 0m) Error("amount");
                break;
            case "exchangeRates":
                if (row.Amount("eurPerUnit") <= 0m || row.Text("currency") == "EUR" && row.Amount("eurPerUnit") != 1m)
                    Error("eurPerUnit");
                break;
            case "taxRecords":
                if (string.CompareOrdinal(row.Text("from"), row.Text("to")) > 0) Error("to", "clifDate");
                break;
        }
    }
}
