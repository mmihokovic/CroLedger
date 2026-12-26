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
            Task<JsonElement> Transfer(string url) => http.GetFromJsonAsync<JsonElement>(url + "/transfer", ct);
            var view = await Transfer(root);
            var apply = new { id = Guid.NewGuid(), source = view.GetProperty("source").GetString(),
                cutover = "2026-02-01", adjustments = new[] { new { identity, missingReason = "",
                    settlements = new[] { new { on = "2026-01-08", amount = "3999", evidence = "Synthetic payment" } } } },
                suffix = (string?)null, confirmSeries = false, confirmed = true };
            using var refused = await Post(http, root + "/apply", apply with { confirmed = false }, ct);
            await CheckProblem(refused, HttpStatusCode.BadRequest, "transferInvalid", ct);
            await PostForJson(http, root + "/apply", apply, ct);
            await PostForJson(http, root + "/apply", apply, ct);
            var historical = Assert.Single((await http.GetFromJsonAsync<JsonElement>(path + "/invoices?page=1", ct)).EnumerateArray());
            Assert.Equal(1, Amount(historical, "open"));
            Assert.Equal("SYN-23", historical.GetProperty("data").GetProperty("number").GetString());
            Assert.Equal(before, await http.GetStringAsync("/api/receipts/2026/kpr", ct));
            Assert.Single((await Transfer(root)).GetProperty("results").EnumerateArray());

            var undo = new { id = Guid.NewGuid(), applicationId = apply.id, reason = "Synthetic correction", confirmed = true };
            const string bank = "/api/receipts/revolut";
            await PostForJson(http, bank + "/import", new { csv = csv.Split('\n')[0] +
                ",Reference\n2026-02-01,SYN-PART,TRANSFER,GBP,0.75,0,SYN-23\n2026-02-02,SYN-OVER,TRANSFER,GBP,1,0,SYN-23" }, ct);
            var movements = (await http.GetFromJsonAsync<JsonElement>(bank + "/2026", ct)).EnumerateArray()
                .ToDictionary(r => r.GetProperty("transactionId").GetString()!, r => bank + "/" + r.GetProperty("id").GetGuid());
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>(movements["SYN-T03"] + "/invoices", ct)).EnumerateArray());
            var part = movements["SYN-PART"];
            var offer = Assert.Single((await http.GetFromJsonAsync<JsonElement>(part + "/invoices", ct)).EnumerateArray());
            Assert.True(offer.GetProperty("historical").GetBoolean());
            Assert.True(offer.GetProperty("matchesReference").GetBoolean());
            var match = new { invoiceId = historical.GetProperty("id").GetGuid(), euroPerUnit = "1.20",
                rateDate = "2026-02-01", rateEvidence = "Synthetic", confirmedCustomerPayment = true };
            var linked = await Task.WhenAll(PostForJson(http, part + "/match", match, ct), PostForJson(http, part + "/match", match, ct));
            var receipt = linked[0].GetProperty("id").GetGuid();
            Assert.Equal(receipt, linked[1].GetProperty("id").GetGuid());
            Assert.Equal(0.90m, Amount(await http.GetFromJsonAsync<JsonElement>("/api/receipts/2026/kpr", ct), "totalEur"));
            async Task<decimal> Remaining() => Amount(Assert.Single((await http.GetFromJsonAsync<JsonElement>(
                path + "/invoices?page=1", ct)).EnumerateArray()), "open");
            Assert.Equal(0.25m, await Remaining());
            const string closing = "/api/tax/close/2026";
            Task<JsonElement> ReadClose() => http.GetFromJsonAsync<JsonElement>(closing, ct);
            var partialClose = await ReadClose();
            Assert.Equal(0.90m, Amount(partialClose.GetProperty("reconciliation"), "linkedEur"));
            var previous = Assert.Single(partialClose.GetProperty("data").GetProperty("imported").EnumerateArray());
            Assert.Equal(0.25m, Amount(previous, "open"));
            Assert.Equal(receipt, Assert.Single(previous.GetProperty("receipts").EnumerateArray()).GetGuid());
            Assert.Contains(partialClose.GetProperty("issues").EnumerateArray(), i => i.GetProperty("code").ValueEquals("priorUnlinked"));
            using var over = await Post(http, movements["SYN-OVER"] + "/match", match, ct);
            await CheckProblem(over, HttpStatusCode.Conflict, "revolutInvoice", ct);
            using var blocked = await Post(http, root + "/reverse", undo, ct);
            await CheckProblem(blocked, HttpStatusCode.Conflict, "transferDependent", ct);
            using var correction = await Post(http, $"/api/receipts/standalone/{receipt}/reverse",
                new { id = Guid.NewGuid(), reference = "Correction", reason = "Synthetic" }, ct);
            correction.EnsureSuccessStatusCode();
            Assert.Equal(1, await Remaining());
            before = await http.GetStringAsync("/api/receipts/2026/kpr", ct);
            await PostForJson(http, root + "/reverse", undo, ct);
            await PostForJson(http, root + "/reverse", undo, ct);
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>(path + "/invoices?page=1", ct)).EnumerateArray());
            using var oldReview = await Post(http, root + "/apply", apply with { id = Guid.NewGuid() }, ct);
            await CheckProblem(oldReview, HttpStatusCode.Conflict, "transferConflict", ct);
            var revised = apply with { id = Guid.NewGuid(), source = (await Transfer(root)).GetProperty("source").GetString() };
            var attempts = await Task.WhenAll(PostForJson(http, root + "/apply", revised, ct),
                PostForJson(http, root + "/apply", revised, ct));
            Assert.All(attempts, result => Assert.Equal(revised.id, result.GetGuid()));
            Assert.Equal(2, (await Transfer(root)).GetProperty("results").GetArrayLength());
            var seriesFile = JsonNode.Parse(sample)!;
            seriesFile.AsObject().Remove("transactions");
            var row = seriesFile["invoices"]![0]!;
            row["issueDate"] = "2026-11-25";
            row["number"] = "23-1-1";
            seriesFile["openingBalances"] = JsonNode.Parse("""
                [{"account":"SYN-GBP","date":"2026-12-01","currency":"GBP","amount":"5000","sourceFile":"statement.pdf"}]
                """);
            var seriesUpload = Edit(seriesFile.ToJsonString());
            var seriesCheck = await Preview(seriesUpload);
            var seriesResult = await PostForJson(http, path + "/confirm",
                new ImportConfirmation(seriesUpload, seriesCheck.GetProperty("review").GetString()!, true), ct);
            var seriesRoot = $"{path}/{seriesResult.GetProperty("batchId").GetGuid()}";
            var seriesView = await Transfer(seriesRoot);
            var seriesApply = new { id = Guid.NewGuid(), source = seriesView.GetProperty("source").GetString(),
                cutover = "2026-12-01", adjustments = seriesView.GetProperty("rows").EnumerateArray()
                    .Select(r => new { identity = r.GetProperty("identity").GetString(), missingReason = "Synthetic evidence", settlements = Array.Empty<object>() }).ToArray(),
                suffix = "-1-1", confirmSeries = true, confirmed = true };
            var both = new LinkEvidence(evidence, seriesApply.adjustments.Select(a => a.identity!).ToArray());
            var shared = await PostForJson(http, seriesRoot + "/documents", both, ct);
            Assert.Equal(2, shared.GetArrayLength());
            Assert.All(shared.EnumerateArray(), l => Assert.Equal(document, l.GetProperty("id").GetGuid()));
            using var outdated = await Post(http, seriesRoot + "/apply", seriesApply, ct);
            await CheckProblem(outdated, HttpStatusCode.Conflict, "transferConflict", ct);
            seriesApply = seriesApply with { source = (await Transfer(seriesRoot)).GetProperty("source").GetString() };
            using var unconfirmed = await Post(http, seriesRoot + "/apply", seriesApply with { confirmSeries = false }, ct);
            await CheckProblem(unconfirmed, HttpStatusCode.BadRequest, "transferInvalid", ct);
            using var wrongDate = await Post(http, seriesRoot + "/apply", seriesApply with { cutover = "2026-12-02" }, ct);
            await CheckProblem(wrongDate, HttpStatusCode.BadRequest, "transferInvalid", ct);
            Assert.Empty((await Transfer(seriesRoot)).GetProperty("results").EnumerateArray());
            await PostForJson(http, seriesRoot + "/apply", seriesApply, ct);
            using var coverage = JsonDocument.Parse(await http.GetStringAsync(
                "/api/receipts/revolut/coverage?account=syn-gbp&currency=GBP", ct));
            Assert.Equal(1, coverage.RootElement.GetProperty("openingCount").GetInt32());
            Assert.Equal(5000m, decimal.Parse(coverage.RootElement.GetProperty("check").GetProperty("opening").ToString(),
                System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(before, await http.GetStringAsync("/api/receipts/2026/kpr", ct));
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<InvoicingService>();
                var draft = await service.CreateDemo(false, ct);
                await service.Issue(draft.Summary.Id, new(draft.Version), "admin", ct);
                Assert.Equal("24-1-1", (await service.Get(draft.Summary.Id, ct)).Summary.Number);
            }
            using var dependent = await Post(http, seriesRoot + "/reverse",
                undo with { id = Guid.NewGuid(), applicationId = seriesApply.id }, ct);
            await CheckProblem(dependent, HttpStatusCode.Conflict, "transferDependent", ct);
            Assert.Equal(evidence.Content, await http.GetByteArrayAsync($"{path}/documents/{document}?batch={batch}", ct));
            await PostForJson(http, "/api/tax/profile", new { id = Guid.NewGuid(), expectedVersion = 0,
                timeline = new { periods = new[] { SyntheticPeriod() }, prior2026 = (object?)null }, reviewed = true }, ct);
            const string limit = "/api/tax/limits/2026";
            var monitor = await http.GetFromJsonAsync<JsonElement>(limit, ct);
            await PostForJson(http, limit + "/supplies", new { id = Guid.NewGuid(), expectedVersion = 0,
                source = monitor.GetProperty("source").GetString(), through = "2026-12-18", evidence = "Synthetic",
                lines = new[] { new { source = "manual-V", number = "V", date = "2026-10-14", treatment = "include",
                    amountEur = "60000.01", note = "" } }, reviewed = true }, ct);
            var handover = await http.GetFromJsonAsync<JsonElement>(limit + "/handover", ct);
            var item = Assert.Single(handover.GetProperty("items").EnumerateArray());
            Assert.Equal("history-" + identity, item.GetProperty("key").GetString());
            Assert.Equal(1, Amount(item, "open"));
            var earlier = Guid.NewGuid();
            await PostForJson(http, "/api/receipts/standalone", new { id = earlier, receivedOn = "2026-01-08",
                channel = "nonCash", currency = "GBP", amount = "3999", documentNumber = "SYN-23", description = "Example",
                reference = "SYN-T03", treatment = "turnover", euroPerUnit = "1.2", rateDate = "2026-01-08", rateEvidence = "Synthetic" }, ct);
            var annual = await ReadClose();
            var settlement = Assert.Single(annual.GetProperty("data").GetProperty("imported").EnumerateArray()
                .SelectMany(h => h.GetProperty("prior").EnumerateArray()));
            Assert.Equal(earlier, Assert.Single(settlement.GetProperty("candidates").EnumerateArray()).GetGuid());
            var priorLinks = new Dictionary<Guid, Guid> { [settlement.GetProperty("id").GetGuid()] = receipt };
            var review = new { filer = new { firstName = "Iva", lastName = "Primjer", town = "Zagreb", street = "Primjerna ulica",
                houseNumber = "1", activityName = "Razvoj", activityCode = "6201", activityAddress = "Primjerna 1" },
                units = new[] { new { name = "A", address = "A 1" } }, assignments = new Dictionary<Guid, int>(),
                bankNotes = new Dictionary<Guid, string>(), priorReceipts = priorLinks,
                bankEur = "4798.80", cashEur = "0", pkkEur = "0", domesticEur = "0",
                vatChangeOn = (string?)null, reportId = (Guid?)null, bankEvidence = "Bank", pkkEvidence = "PKK",
                vatEvidence = "Evidence", importResult = "pending", checkResult = "pending", portalEvidence = "" };
            var command = new { id = Guid.NewGuid(), version = 0, source = annual.GetProperty("source").GetString(), action = "review", review };
            using var invalidLink = await Post(http, closing, command, ct);
            await CheckProblem(invalidLink, HttpStatusCode.BadRequest, "reviewInvalid", ct);
            priorLinks[settlement.GetProperty("id").GetGuid()] = earlier;
            await PostForJson(http, closing, command, ct);
            var accepted = await ReadClose();
            Assert.DoesNotContain(accepted.GetProperty("issues").EnumerateArray(), i => i.GetProperty("code").ValueEquals("priorUnlinked"));
            Assert.Equal(4798.80m, Amount(accepted.GetProperty("data").GetProperty("book"), "totalEur"));
        }
        finally { Directory.Delete(statePath, recursive: true); }
    }
}
