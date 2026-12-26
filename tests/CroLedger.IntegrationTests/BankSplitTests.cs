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
    public async Task SplitAcrossImportedAndNativeInvoicesAndRelinkManualReceipt()
    {
        const string password = "Synthetic split administrator password";
        const string path = "/api/receipts/revolut";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var statePath = Directory.CreateTempSubdirectory("croledger-splits-").FullName;
        try
        {
            var clock = new TestClock(new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero));
            await using var app = new DemoApi(postgres.GetConnectionString(), statePath, clock);
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            Guid native;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var services = scope.ServiceProvider;
                await services.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(
                    new PasswordHasher<string>().HashPassword("admin", password), ct);
                var invoices = services.GetRequiredService<InvoicingService>();
                var draft = await invoices.CreateDemo(false, ct);
                native = draft.Summary.Id;
                var adjusted = draft.Draft with { Lines = [draft.Draft.Lines.Single() with { Quantity = 25m }] };
                draft = await invoices.Update(native, new(draft.Version, adjusted), ct);
                await invoices.Issue(native, new(draft.Version), "admin", ct);
            }
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            await PostForJson(http, "/api/tax/profile", new { id = Guid.NewGuid(), expectedVersion = 0,
                timeline = new { periods = new[] { SyntheticPeriod() }, prior2026 = (object?)null }, reviewed = true }, ct);
            var sample = JsonNode.Parse(ClifSchema.Example)!.AsObject();
            sample.Remove("transactions");
            var file = new AttachmentInput("example.json", Encoding.UTF8.GetBytes(sample.ToJsonString()));
            var check = await PostForJson(http, "/api/imports/preview", file, ct);
            var batch = await PostForJson(http, "/api/imports/confirm",
                new ImportConfirmation(file, check.GetProperty("review").GetString()!, true), ct);
            var root = "/api/imports/" + batch.GetProperty("batchId").GetGuid();
            var view = await http.GetFromJsonAsync<JsonElement>(root + "/transfer", ct);
            await PostForJson(http, root + "/apply", new { id = Guid.NewGuid(), source = view.GetProperty("source").GetString(),
                cutover = "2026-01-01", adjustments = view.GetProperty("rows").EnumerateArray()
                    .Select(r => new { identity = r.GetProperty("identity").GetString(), missingReason = "Synthetic evidence",
                        settlements = Array.Empty<object>() }).ToArray(), suffix = (string?)null, confirmSeries = false, confirmed = true }, ct);

            var csv = "Date completed (UTC),ID,Type,Currency,Amount,Fee\n2026-12-18,B1,TRANSFER,GBP,4000,0\n2026-12-18,B2,TRANSFER,GBP,2600,0\n2026-12-18,B3,TRANSFER,GBP,0.06,0";
            await PostForJson(http, path + "/import", new { csv }, ct);
            var banks = (await http.GetFromJsonAsync<RevolutTransactionView[]>(path + "/2026", ct))!;
            string Url(string key) => path + "/" + banks.Single(b => b.TransactionId == key).Id + "/allocations";
            Task<JsonElement> Get(string key) => http.GetFromJsonAsync<JsonElement>(Url(key), ct);
            const string limitPath = "/api/tax/limits/2026";
            var limits = await http.GetFromJsonAsync<JsonElement>(limitPath, ct);
            await PostForJson(http, limitPath + "/supplies", new { id = Guid.NewGuid(), expectedVersion = 0,
                source = limits.GetProperty("source").GetString(), through = "2026-12-18", evidence = "Synthetic",
                lines = new[] { new { source = "manual-V", number = "V", date = "2026-12-18", treatment = "include",
                    amountEur = "60000.01", note = "" } }, reviewed = true }, ct);
            var options = await Get("B1");
            var historical = Assert.Single(options.GetProperty("invoices").EnumerateArray(),
                i => i.GetProperty("historical").GetBoolean()).GetProperty("id").GetGuid();
            var day = new DateOnly(2026, 12, 18);
            var command = new SplitCommand(Guid.NewGuid(), 4000, [new(native, 2500, false), new(historical, 1500, false)],
                1.175m, day, "Synthetic rate", true);
            static object Wire(SplitCommand value) => JsonSerializer.SerializeToElement(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.WriteAsString
            });
            async Task Totals(decimal total)
            {
                var kpr = await http.GetFromJsonAsync<JsonElement>("/api/receipts/2026/kpr", ct);
                Assert.Equal(total, Amount(kpr, "nonCashEur"));
                var tax = await http.GetFromJsonAsync<JsonElement>("/api/tax/flat-rate/2026", ct);
                Assert.Equal(total, Amount(tax, "recordedNonCashEur"));
                var close = await http.GetFromJsonAsync<JsonElement>("/api/tax/close/2026", ct);
                Assert.Equal(total, Amount(close.GetProperty("reconciliation"), "linkedEur"));
                var transfer = await http.GetFromJsonAsync<JsonElement>("/api/tax/limits/2026/handover", ct);
                Assert.Equal("2026-12-19", transfer.GetProperty("cutoff").GetString());
                Assert.Equal(total, Amount(transfer, "collected"));
                var open = (await Get("B2")).GetProperty("invoices").EnumerateArray().Sum(i => Amount(i, "outstandingGbp"));
                Assert.Equal(open, transfer.GetProperty("items").EnumerateArray().Sum(i => Amount(i, "open")));
            }
            using var invalid = await Post(http, Url("B1"), Wire(command with { Parts = [new(native, 2501, false), new(historical, 1499, false)] }), ct);
            await CheckProblem(invalid, HttpStatusCode.Conflict, "splitInvalid", ct);
            await Totals(0);
            var replies = await Task.WhenAll(PostForJson(http, Url("B1"), Wire(command), ct), PostForJson(http, Url("B1"), Wire(command), ct));
            Assert.Equal(replies[0].GetRawText(), replies[1].GetRawText());
            await Totals(4700m);
            using var stale = await Post(http, Url("B1"), Wire(command with { Id = Guid.NewGuid() }), ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "splitInvalid", ct);
            var shares = (await Get("B1")).GetProperty("applied").EnumerateArray().ToArray();
            Assert.Equal(2, shares.Length);
            var payment = shares.Single(s => Amount(s, "amountGbp") == 2500).GetProperty("receiptId").GetGuid();
            using var reversed = await Post(http, $"/api/invoices/{native}/payments/{payment}/reverse",
                new { id = Guid.NewGuid(), reference = "TEST-REV", reason = "Test reversal" }, ct);
            Assert.Equal(HttpStatusCode.NoContent, reversed.StatusCode);
            Assert.Equal(2500m, Amount(await Get("B1"), "remaining"));
            await Totals(1762.50m);
            var manual = Guid.NewGuid();
            await PostForJson(http, $"/api/invoices/{native}/payments", new { id = manual, receivedOn = day, amount = "2500",
                euroPerUnit = "1.175", rateDate = day, rateEvidence = "Manual proof", treatment = "turnover",
                exclusionReason = (string?)null, bankReference = "Manual B1" }, ct);
            var link = command with { Id = Guid.NewGuid(), Remaining = 2500, Parts = [new(manual, 2500, true)] };
            await PostForJson(http, Url("B1"), Wire(link), ct);
            await Totals(4700m);
            using var reuse = await Post(http, Url("B2"), Wire(link with { Id = Guid.NewGuid(), Remaining = 2600 }), ct);
            await CheckProblem(reuse, HttpStatusCode.Conflict, "splitInvalid", ct);
            var rest = await PostForJson(http, Url("B2"), Wire(command with { Id = Guid.NewGuid(), Remaining = 2600,
                Parts = [new(historical, 2500, false)] }), ct);
            Assert.Equal(100m, Amount(rest, "remaining"));
            await Totals(7637.50m);
            Assert.Empty((await Get("B2")).GetProperty("invoices").EnumerateArray());

            await using var roundingScope = app.Services.CreateAsyncScope();
            var service = roundingScope.ServiceProvider.GetRequiredService<InvoicingService>();
            var extra = await service.CreateDemo(false, ct);
            await service.Issue(extra.Summary.Id, new(extra.Version), "admin", ct);
            var pennies = command with { Id = Guid.NewGuid(), Remaining = 0.06m, Parts = [new(extra.Summary.Id, 0.03m, false)] };
            await PostForJson(http, Url("B3"), Wire(pennies), ct);
            await Totals(7637.54m);
            var last = pennies with { Id = Guid.NewGuid(), Remaining = 0.03m };
            using var changed = await Post(http, Url("B3"), Wire(last with { EuroPerUnit = 1.18m }), ct);
            await CheckProblem(changed, HttpStatusCode.Conflict, "splitInvalid", ct);
            await PostForJson(http, Url("B3"), Wire(last), ct);
            await Totals(7637.57m);

            const string package = limitPath + "/handover";
            var preview = await http.GetFromJsonAsync<JsonElement>(package, ct);
            var notes = new { office = "", bank = "", pkk = "", assets = "", annual = "", coverage = "",
                customers = false, suppliers = false, boundary = false, items = preview.GetProperty("items") };
            await PostForJson(http, package, new { id = Guid.NewGuid(), expectedVersion = 0,
                source = preview.GetProperty("source").GetString(), notes, reviewed = false }, ct);
            var bytes = await http.GetByteArrayAsync(package + "/1", ct);
            using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(bytes));
            using var reader = new StreamReader(archive.GetEntry("Dokazi/Raspodjele.csv")!.Open());
            var detail = await reader.ReadToEndAsync(ct);
            Assert.Contains(manual.ToString(), detail);
            Assert.DoesNotContain(payment.ToString(), detail);
            Assert.Contains("B2", detail);
            Assert.Contains("B3", detail);
        }
        finally { Directory.Delete(statePath, recursive: true); }
    }
}
