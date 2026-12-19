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
    public async Task ImportReviewIsAtomicRepeatableAndSeparateFromTheBooks()
    {
        const string path = "/api/imports";
        const string password = "Synthetic CLIF administrator password";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var statePath = Directory.CreateTempSubdirectory("croledger-clif-").FullName;
        try
        {
            var clock = new TestClock(new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero));
            await using var app = new DemoApi(postgres.GetConnectionString(), statePath, clock);
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            await using (var scope = app.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(
                    new PasswordHasher<string>().HashPassword("admin", password), ct);
            using var denied = await http.GetAsync(path + "/history", ct);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            var file = new AttachmentInput("sample.json", await http.GetByteArrayAsync(path + "/example", ct));
            Assert.Equal(ClifSchema.Example, file.Content);
            Assert.Equal(ClifSchema.Schema, await http.GetByteArrayAsync(path + "/schema", ct));
            var sample = Encoding.UTF8.GetString(file.Content);
            AttachmentInput Edit(string text) => new("other.json", Encoding.UTF8.GetBytes(text));
            Task<JsonElement> Preview(AttachmentInput f) => PostForJson(http, path + "/preview", f, ct);
            Task<JsonElement> History() => http.GetFromJsonAsync<JsonElement>(path + "/history", ct);
            var before = await http.GetStringAsync("/api/receipts/2026/kpr", ct);
            var invoices = await http.GetStringAsync("/api/invoices", ct);
            using var csrf = await http.PostAsJsonAsync(path + "/preview", file, ct);
            await CheckProblem(csrf, HttpStatusCode.BadRequest, "invalidCsrf", ct);
            var wrong = await Preview(Edit(sample.Replace("00000000000", "11000000004")));
            Assert.Equal("clifBusiness", Assert.Single(wrong.GetProperty("errors").EnumerateArray()).GetProperty("code").GetString());
            var first = await Preview(file);
            Assert.Equal(2, first.GetProperty("added").GetInt32());
            Assert.Empty((await History()).EnumerateArray());
            var confirm = new ImportConfirmation(file, first.GetProperty("review").GetString()!, true);
            using var stale = await Post(http, path + "/confirm", confirm with { File = Edit(sample.Replace("3999.00", "3000")) }, ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "clifChanged", ct);
            using var uncheckedInput = await Post(http, path + "/confirm", confirm with { Confirmed = false }, ct);
            await CheckProblem(uncheckedInput, HttpStatusCode.BadRequest, "clifConfirm", ct);
            Assert.Empty((await History()).EnumerateArray());

            var concurrent = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => PostForJson(http, path + "/confirm", confirm, ct)));
            Assert.Equal(new[] { 0, 2 }, concurrent.Select(x => x.GetProperty("added").GetInt32()).Order());
            var batch = Assert.Single((await History()).EnumerateArray()).GetProperty("id").GetGuid();
            Assert.Equal(file.Content, await http.GetByteArrayAsync($"{path}/{batch}/original", ct));
            Assert.Equal(2, (await Preview(file)).GetProperty("duplicates").GetInt32());

            var identity = ClifReader.Read(file.Content).Rows.Single(r => r.Section == "invoices").Identity;
            var evidence = new AttachmentInput("receipt.pdf", "%PDF-1.7 synthetic"u8.ToArray());
            var upload = new LinkEvidence(evidence, [identity]);
            var root = $"{path}/{batch}";
            var links = await PostForJson(http, root + "/documents", upload, ct);
            var document = Assert.Single(links.EnumerateArray()).GetProperty("id").GetGuid();
            Assert.Single((await PostForJson(http, root + "/documents", upload, ct)).EnumerateArray());
            Assert.Equal(evidence.Content, await http.GetByteArrayAsync($"{path}/documents/{document}?batch={batch}", ct));
            using var invalidFile = await Post(http, root + "/documents",
                upload with { File = new("bad.pdf", "not a pdf"u8.ToArray()) }, ct);
            await CheckProblem(invalidFile, HttpStatusCode.BadRequest, "transferFile", ct);
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>(path + "/invoices?page=1", ct)).EnumerateArray());

            var changedInvoice = await Preview(Edit(sample.Replace("200.00", "201.00").Replace("4000.00", "4020.00")));
            Assert.Contains(changedInvoice.GetProperty("errors").EnumerateArray(),
                e => e.GetProperty("code").GetString() == "clifConflict" && e.GetProperty("path").GetString() == "$.invoices[0]");
            var conflict = Edit(sample.Replace("3999.00", "4001.00").Replace("SYN-23\"", "SYN-24\""));
            var invalid = await Preview(conflict);
            Assert.Contains(invalid.GetProperty("errors").EnumerateArray(), e => e.GetProperty("code").GetString() == "clifConflict");
            using var rejected = await Post(http, path + "/confirm", confirm with { File = conflict }, ct);
            await CheckProblem(rejected, HttpStatusCode.Conflict, "clifInvalid", ct);
            Assert.Single((await History()).EnumerateArray());

            var more = JsonNode.Parse(sample)!;
            var transactions = more["transactions"]!.AsArray();
            var another = transactions[0]!.DeepClone();
            another["transactionId"] = "SYN-T02";
            transactions.Add(another);
            transactions.Add(another.DeepClone());
            var overlap = Edit(more.ToJsonString());
            var partial = await Preview(overlap);
            Assert.Equal(3, partial.GetProperty("duplicates").GetInt32());
            Assert.Equal(1, partial.GetProperty("added").GetInt32());
            var next = new ImportConfirmation(overlap, partial.GetProperty("review").GetString()!, true);
            Assert.Equal(1, (await PostForJson(http, path + "/confirm", next, ct)).GetProperty("added").GetInt32());
            Assert.Equal(2, (await History()).GetArrayLength());
            Assert.Equal(before, await http.GetStringAsync("/api/receipts/2026/kpr", ct));
            Assert.Equal(invoices, await http.GetStringAsync("/api/invoices", ct));
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>("/api/receipts/revolut/2026", ct)).EnumerateArray());

            const string csv = "Date completed (UTC),ID,Type,Payment currency,Amount,Fee\n2026-01-08,SYN-T03,TRANSFER,GBP,3999.00,0.00";
            await PostForJson(http, "/api/receipts/revolut/import", new { csv }, ct);
            var inBank = await Preview(Edit(sample.Replace("SYN-T01", "SYN-T03")));
            Assert.Equal("recorded", inBank.GetProperty("rows")[1].GetProperty("status").GetString());
        }
        finally { Directory.Delete(statePath, recursive: true); }
    }
}
