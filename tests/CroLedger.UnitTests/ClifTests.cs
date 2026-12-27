using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CroLedger.Application;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class ClifTests
{
    private static ClifFile Read(string text) => ClifReader.Read(Encoding.UTF8.GetBytes(text));
    [Fact]
    public void PreservesDiscountsWithoutChangingSourceTotals()
    {
        var file = JsonNode.Parse(Example)!;
        file.AsObject().Remove("transactions");
        var invoice = file["invoices"]![0]!;
        var line = invoice["lines"]![0]!;
        line["quantity"] = "1";
        line["unitPrice"] = "20.05";
        line["discountPercent"] = "10";
        line["discountAmount"] = "2.01";
        line["lineTotal"] = "18.04";
        invoice["discountAmount"] = "1.04";
        invoice["tax"] = "2";
        invoice["total"] = "19";
        ClifFile Parse() => Read(file.ToJsonString());
        var valid = Parse();
        Assert.Empty(valid.Errors);
        line["discountPercent"] = "10.0";
        Assert.Equal(valid.Rows[0].Fingerprint, Parse().Rows[0].Fingerprint);
        line.AsObject().Remove("discountPercent");
        Assert.Empty(Parse().Errors);
        Assert.NotEqual(valid.Rows[0].Fingerprint, Parse().Rows[0].Fingerprint);
        invoice["discountPercent"] = "50";
        Assert.Contains(Parse().Errors, e => e.Code == "clifDiscountInvalid");
        invoice["discountAmount"] = "9.02";
        invoice["total"] = "11.02";
        Assert.Empty(Parse().Errors);
        line["lineTotal"] = "18.05";
        Assert.Contains(Parse().Errors, e => e.Path.EndsWith(".lineTotal", StringComparison.Ordinal));
        line["discountAmount"] = "-1";
        Assert.Contains(Parse().Errors, e => e.Code == "clifDiscountInvalid");
        invoice["discountPercent"] = "101";
        Assert.Contains(Parse().Errors, e => e.Path.EndsWith(".discountPercent", StringComparison.Ordinal));
    }

    private static string Example => Encoding.UTF8.GetString(ClifSchema.Example);

    [Fact]
    public void EmbeddedExampleValidatesAndMatchesOverlappingSources()
    {
        var file = Read(Example);
        Assert.Empty(file.Errors);
        Assert.Equal(2, file.Rows.Count);
        var overlapping = Read(Example.Replace("4000.00", "4000").Replace("example-invoices.xlsx", "export.pdf"));
        Assert.Equal(file.Rows[0].Fingerprint, overlapping.Rows[0].Fingerprint);
        var changed = Read(Example.Replace("3999.00", "3999.01"));
        Assert.Equal(file.Rows[1].Identity, changed.Rows[1].Identity);
        Assert.NotEqual(file.Rows[1].Fingerprint, changed.Rows[1].Fingerprint);
        var another = Read(Example.Replace("SYN-T01", "SYN-T02"));
        Assert.NotEqual(file.Rows[1].Identity, another.Rows[1].Identity);
    }

    [Theory]
    [InlineData("CroLedger", "Other", "clifVersion")]
    [InlineData("\"1.0\"", "\"2.0\"", "clifVersion")]
    [InlineData("\"1.0\"", "\"1.0\", \"version\":\"1.0\"", "clifJson")]
    [InlineData("customer\"", "customerX\"", "clifUnknown")]
    [InlineData("\"4000.00\"", "4000", "clifType")]
    [InlineData("4000.00", "4000,00", "clifValue")]
    [InlineData("4000.00", "4000.01", "clifMath")]
    [InlineData("2025-12-22", "2025-02-29", "clifDate")]
    [InlineData("example-invoices.xlsx", "../book.pdf", "clifValue")]
    [InlineData("\"SYN-T01\"", "\"SYN-T01\", \"uncertainFields\":[\"amount\"]", "clifUncertain")]
    public void RejectsInvalidImports(string before, string after, string issue)
    {
        var parsed = Read(Example.Replace(before, after));
        Assert.Contains(parsed.Errors, item => item.Code == issue);
    }

    [Fact]
    public void BoundsAndRequiredFieldsAreEnforced()
    {
        Assert.Equal("clifSize", Assert.Single(ClifReader.Read(new byte[1_000_001]).Errors).Code);
        Assert.Equal("clifJson", Assert.Single(Read("{").Errors).Code);
        var root = JsonNode.Parse(Example)!.AsObject();
        root["invoices"]![0]!.AsObject().Remove("number");
        Assert.Contains(Read(root.ToJsonString()).Errors, e => e.Path == "$.invoices[0].number" && e.Code == "clifRequired");
        root.Remove("invoices");
        root.Remove("transactions");
        Assert.Contains(Read(root.ToJsonString()).Errors, e => e.Code == "clifEmpty");
    }

    [Fact]
    public void AllOptionalSectionsHaveDefinedIdentities()
    {
        var root = JsonNode.Parse(Example)!.AsObject();
        var extra = JsonNode.Parse("""
            {
              "customers":[{"id":"C","name":"Buyer","country":"GB","sourceFile":"customers.json"}],
              "suppliers":[{"id":"C","name":"Seller","country":"GB","sourceFile":"suppliers.json"}],
              "expenses":[{"supplier":"Seller","supplierId":"C","number":"E1","issueDate":"2025-12-10","currency":"GBP","total":"99","sourceFile":"expense.pdf"}],
              "payments":[{"bank":"revolut","transactionId":"SYN-T01","invoiceNumber":"SYN-23","invoiceIssueDate":"2025-12-22","currency":"GBP","amount":"3999","sourceFile":"bank.pdf"}],
              "exchangeRates":[{"date":"2026-01-08","provider":"test","currency":"GBP","eurPerUnit":"1.12345678","sourceFile":"rates.json"}],
              "openingBalances":[{"account":"GBP-1","date":"2025-12-01","currency":"GBP","amount":"-1","sourceFile":"bank.pdf"}],
              "taxRecords":[{"id":"C","form":"PO-SD","from":"2025-01-01","to":"2025-12-31","currency":"EUR","amount":"12","sourceFile":"form.pdf"}]
            }
            """)!.AsObject();
        foreach (var field in extra) root.Add(field.Key, field.Value!.DeepClone());
        var file = Read(root.ToJsonString());
        Assert.Empty(file.Errors);
        Assert.Equal(9, file.Rows.Select(r => r.Identity).Distinct().Count());
        root["payments"]![0]!["amount"] = "4000.00";
        Assert.Contains(Read(root.ToJsonString()).Errors, e => e.Path == "$.payments[0].transactionId" && e.Code == "clifAllocation");
        root["payments"]![0]!["amount"] = "4000.01";
        Assert.Equal(2, Read(root.ToJsonString()).Errors.Count(e => e.Code == "clifAllocation"));
    }
}
