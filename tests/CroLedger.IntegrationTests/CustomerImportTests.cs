using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CroLedger.Application;
using CroLedger.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

namespace CroLedger.IntegrationTests;

public sealed partial class FlatRateTaxReportTests
{
    [Fact]
    public async Task CustomerImportIsReviewedIdempotentAndDoesNotTransferInvoices()
    {
        const string path = "/api/imports/customers";
        const string password = "Synthetic customer import administrator password";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var statePath = Directory.CreateTempSubdirectory("croledger-customers-").FullName;
        try
        {
            await using var app = new DemoApi(postgres.GetConnectionString(), statePath,
                new TestClock(new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero)));
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            await using (var scope = app.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(
                    new PasswordHasher<string>().HashPassword("admin", password), ct);
            using var denied = await http.PostAsJsonAsync(path + "/preview", new { }, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

            var sample = JsonNode.Parse(ClifSchema.Example)!;
            sample["customers"] = JsonNode.Parse("""
                [
                  {"id":"GB-001","name":"Synthetic Imports Ltd","country":"GB","taxId":"UK-DEMO","address":"London","sourceFile":"list.xlsx"},
                  {"id":"HR-001","name":"Synthetic Studio","country":"HR","sourceFile":"list.xlsx"}
                ]
                """);
            AttachmentInput FileInput(string json) => new("clients.json", Encoding.UTF8.GetBytes(json));
            var json = sample.ToJsonString();
            var file = FileInput(json);
            var source = new CustomerSource(file);
            Task<JsonElement> Preview(CustomerSource src, object? choices = null) =>
                PostForJson(http, path + "/preview", new { source = src, choices }, ct);
            Task<string> Customers() => http.GetStringAsync("/api/customers?page=1", ct);
            var before = await Customers();
            var kpr = await http.GetStringAsync("/api/receipts/2026/kpr", ct);
            var invoices = await http.GetStringAsync("/api/invoices?page=1", ct);
            var wrong = await Preview(new(FileInput(json.Replace("00000000000", "11000000004"))));
            Assert.Empty(wrong.GetProperty("rows").EnumerateArray());
            Assert.Equal("clifBusiness", wrong.GetProperty("errors")[0].GetProperty("code").GetString());
            var original = await Preview(source);
            var rows = original.GetProperty("rows");
            Assert.Equal("new", rows[0].GetProperty("status").GetString());
            Assert.Equal("invalid", rows[1].GetProperty("status").GetString());
            var choices = JsonNode.Parse(rows.GetRawText())!.AsArray();
            Assert.Equal("unknown", choices[0]!["details"]!["kind"]!.GetValue<string>());
            Assert.Null(choices[0]!["details"]!["vatIdentifier"]);
            var invalid = await Preview(source, choices);
            Assert.Equal(JsonValueKind.Null, invalid.GetProperty("review").ValueKind);
            choices[1]!["details"]!["address"] = "Example Street 1";
            var verified = await Preview(source, choices);
            var review = verified.GetProperty("review").GetString();
            Assert.NotNull(review);
            Assert.Equal(before, await Customers());
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>("/api/imports/history", ct)).EnumerateArray());

            var batchPreview = await PostForJson(http, "/api/imports/preview", file, ct);
            var saved = await PostForJson(http, "/api/imports/confirm",
                new { file, review = batchPreview.GetProperty("review"), confirmed = true }, ct);
            var history = Assert.Single((await http.GetFromJsonAsync<JsonElement>("/api/imports/history", ct)).EnumerateArray());
            Assert.True(history.GetProperty("hasCustomers").GetBoolean());
            var batch = new CustomerSource(BatchId: saved.GetProperty("batchId").GetGuid());
            var batchReview = (await Preview(batch, choices)).GetProperty("review").GetString();
            Assert.NotEqual(review, batchReview);
            var command = new { source = batch, choices, review = batchReview, confirmed = true };
            choices[0]!["details"]!["name"] = "Changed after review";
            using var stale = await Post(http, path + "/confirm", command, ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "clifChanged", ct);
            Assert.Equal(before, await Customers());
            choices[0]!["details"]!["name"] = "Synthetic Imports Ltd";

            var attempts = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Post(http, path + "/confirm", command, ct)));
            Assert.Single(attempts, a => a.IsSuccessStatusCode);
            Assert.Single(attempts, a => a.StatusCode == HttpStatusCode.Conflict);
            foreach (var attempt in attempts) attempt.Dispose();
            var found = await http.GetFromJsonAsync<JsonElement>("/api/customers?page=1&search=Synthetic", ct);
            Assert.Equal(2, found.GetProperty("items").GetArrayLength());
            var replay = await Preview(source);
            Assert.All(replay.GetProperty("rows").EnumerateArray(), row => Assert.Equal("imported", row.GetProperty("status").GetString()));
            var conflict = await Preview(new(FileInput(json.Replace("Synthetic Imports Ltd", "Someone else"))));
            Assert.Equal("conflict", conflict.GetProperty("rows")[0].GetProperty("status").GetString());
            var similar = await Preview(new(FileInput(json.Replace("GB-001", "GB-002").Replace("Synthetic Imports Ltd", "Renamed Ltd"))));
            Assert.Equal("similar", similar.GetProperty("rows")[0].GetProperty("status").GetString());
            Assert.Equal(kpr, await http.GetStringAsync("/api/receipts/2026/kpr", ct));
            Assert.Equal(invoices, await http.GetStringAsync("/api/invoices?page=1", ct));
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>("/api/imports/invoices?page=1", ct)).EnumerateArray());
        }
        finally { Directory.Delete(statePath, recursive: true); }
    }
}
