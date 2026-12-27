using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CroLedger.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

namespace CroLedger.IntegrationTests;

public sealed partial class FlatRateTaxReportTests
{
    [Fact]
    public async Task HandoverUsesCutoffAndArchivesVerifiedBytes()
    {
        const string path = "/api/tax/limits/2026";
        const string package = path + "/handover";
        const string password = "Synthetic limit check administrator password";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var statePath = Directory.CreateTempSubdirectory("croledger-limits-").FullName;
        try
        {
            var clock = new TestClock(new(2026, 12, 18, 22, 59, 0, TimeSpan.Zero));
            await using var app = new DemoApi(postgres.GetConnectionString(), statePath, clock);
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            await using (var scope = app.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(
                    new PasswordHasher<string>().HashPassword("admin", password), ct);
            Guid invoice;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var before = clock.Now;
                clock.Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);
                var service = scope.ServiceProvider.GetRequiredService<InvoicingService>();
                var draft = await service.CreateDemo(false, ct);
                invoice = draft.Summary.Id;
                await service.Issue(invoice, new(draft.Version), "admin", ct);
                var unpaidDraft = await service.CreateDemo(false, ct);
                await service.Issue(unpaidDraft.Summary.Id, new(unpaidDraft.Version), "admin", ct);
                clock.Now = before;
            }
            using var denied = await http.GetAsync(path + "/handover", ct);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            Task<JsonElement> Read() => http.GetFromJsonAsync<JsonElement>(path, ct);
            var baseline = await Read();
            Assert.False(baseline.GetProperty("complete").GetBoolean());
            Assert.Equal(0m, Amount(baseline.GetProperty("receipts"), "totalEur"));
            await PostForJson(http, "/api/tax/profile", new { id = Guid.NewGuid(), expectedVersion = 0,
                timeline = new { periods = new[] { SyntheticPeriod() }, prior2026 = (object?)null }, reviewed = true }, ct);

            async Task Pay(string day, string amount) => await PostForJson(http, $"/api/invoices/{invoice}/payments",
                new { id = Guid.NewGuid(), receivedOn = day, amount, euroPerUnit = "1.20", rateDate = day,
                    rateEvidence = "Synthetic", treatment = "turnover", exclusionReason = (string?)null, bankReference = day }, ct);
            await Pay("2026-10-10", "200");
            await Pay("2026-11-01", "100");
            await Pay("2026-11-02", "900");
            var limits = await Read();
            await PostForJson(http, path + "/supplies", new { id = Guid.NewGuid(), expectedVersion = 0,
                source = limits.GetProperty("source").GetString(), through = "2026-12-18", evidence = "Synthetic",
                lines = new[] { new { source = "manual-V", number = "V", date = "2026-10-14", treatment = "include",
                    amountEur = "60000.01", note = "" } }, reviewed = true }, ct);
            var view = await http.GetFromJsonAsync<JsonElement>(package, ct);
            Assert.Equal("2026-11-01", view.GetProperty("cutoff").GetString());
            Assert.Equal(240m, Amount(view, "collected"));
            Assert.Equal(120m, Amount(view, "boundary"));
            var items = view.GetProperty("items").EnumerateArray().OrderBy(row => Amount(row, "open")).ToArray();
            Assert.Equal(2, items.Length);
            var item = items[0];
            var unpaid = items[1];
            Assert.Equal(1200m, Amount(unpaid, "open"));
            Assert.Equal(0m, Amount(unpaid, "paid"));
            Assert.Equal(1000m, Amount(item, "open"));
            var manual = new { key = "manual-" + Guid.NewGuid(), side = "out", number = "=TEST", partner = "Supplier",
                issued = "2026-10-20", receivedOn = (string?)"2026-10-24", due = "2026-11-05", currency = "EUR", original = "400", paid = "90",
                credits = "10", evidence = "Synthetic" };
            var notes = new { office = "", bank = "", pkk = "", assets = "", annual = "", coverage = "",
                customers = false, suppliers = false, boundary = false, items = new object[] { item, unpaid, manual } };
            var request = new { id = Guid.NewGuid(), expectedVersion = 0, source = view.GetProperty("source").GetString(),
                notes, reviewed = false };
            foreach (var date in new[] { "2026-10-19", "2026-11-01", "2026-11-02" })
            {
                var invalid = notes with { items = [item, unpaid, manual with { receivedOn = date }] };
                using var badDate = await Post(http, package, request with { notes = invalid }, ct);
                await CheckProblem(badDate, HttpStatusCode.BadRequest, "handoverReceived", ct);
            }
            using var incomplete = await Post(http, package, request with { reviewed = true }, ct);
            await CheckProblem(incomplete, HttpStatusCode.BadRequest, "handoverInvalid", ct);
            using var duplicate = await Post(http, package, request with { notes = notes with { items = [item, unpaid, manual, manual] } }, ct);
            await CheckProblem(duplicate, HttpStatusCode.BadRequest, "handoverInvalid", ct);
            await PostForJson(http, package, request, ct);
            await PostForJson(http, package, request, ct);
            using var stale = await Post(http, package, request with { id = Guid.NewGuid() }, ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "handoverStale", ct);
            var bytes = await http.GetByteArrayAsync(package + "/1", ct);
            using var archive = new ZipArchive(new MemoryStream(bytes));
            async Task<byte[]> FileBytes(string name)
            {
                await using var stream = archive.GetEntry(name)!.Open();
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, ct);
                return buffer.ToArray();
            }
            var manifest = JsonSerializer.Deserialize<JsonElement>(await FileBytes("manifest.json"));
            foreach (var file in manifest.GetProperty("files").EnumerateArray())
                Assert.Equal(file.GetProperty("sha256").GetString(), Convert.ToHexStringLower(
                    SHA256.HashData(await FileBytes(file.GetProperty("path").GetString()!))));
            Assert.True((await FileBytes("Nacrti/P-PDV.pdf")).AsSpan().StartsWith("%PDF"u8));
            var customers = Encoding.UTF8.GetString(await FileBytes("TO-KPI/Izdani.csv"));
            var opening = customers.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1)
                .Select(line => decimal.Parse(line.Split(';')[11], System.Globalization.CultureInfo.GetCultureInfo("hr-HR")))
                .Order().ToArray();
            Assert.Equal(new decimal[] { 1000, 1200 }, opening);
            var suppliers = Encoding.UTF8.GetString(await FileBytes("TO-KPI/Primljeni.csv"));
            Assert.Contains("'=TEST", suppliers);
            Assert.Contains(";300;", suppliers);
            Assert.Contains(";2026-10-20;2026-10-24;2026-11-05;", suppliers);
            foreach (var task in new[] { "rpo", "ppdv" })
            {
                var current = (await Read()).GetProperty("transition");
                var dates = current.GetProperty("tasks").EnumerateArray().Single(t =>
                    t.GetProperty("key").GetString() == task).GetProperty("dates");
                await PostForJson(http, path + "/transition", new { id = Guid.NewGuid(), task, action = "review",
                    expectedVersion = current.GetProperty("version").GetInt32(), source = current.GetProperty("source").GetString(),
                    on = "2026-12-18", evidence = "Synthetic", confirmedDue = dates.GetProperty("proposedDue").GetString() }, ct);
            }
            var updated = await http.GetFromJsonAsync<JsonElement>(package, ct);
            var complete = notes with { office = "Test", bank = "Test", pkk = "Test", assets = "None", annual = "Test",
                coverage = "Test", customers = true, suppliers = true, boundary = true };
            var missing = complete with { items = [item, unpaid, manual with { receivedOn = null }] };
            var next = request with { id = Guid.NewGuid(), expectedVersion = 1,
                source = updated.GetProperty("source").GetString(), notes = missing, reviewed = true };
            using var missingDate = await Post(http, package, next, ct);
            await CheckProblem(missingDate, HttpStatusCode.BadRequest, "handoverReceived", ct);
            await PostForJson(http, package, next with { reviewed = false }, ct);
            await PostForJson(http, package, next with { id = Guid.NewGuid(), expectedVersion = 2, notes = complete }, ct);
            var conversion = path + "/conversion";
            Task<JsonElement> Preview() => http.GetFromJsonAsync<JsonElement>(conversion, ct);
            var pending = await Preview();
            Assert.Contains("conversionDecision", pending.GetProperty("blockers").EnumerateArray().Select(b => b.GetString()));
            var expense = new { id = Guid.NewGuid(), source = pending.GetProperty("source").GetString(), item = manual.key,
                receiptId = (Guid?)null, on = "2026-11-05", reference = "Bank-1", currency = "EUR", amount = "120",
                euroPerUnit = "1", evidence = "Synthetic" };
            await PostForJson(http, conversion + "/movements", expense, ct);
            await PostForJson(http, conversion + "/movements", expense, ct);
            foreach (var action in new[] { "register", "review", "file", "receive", "decide" })
            {
                var current = (await Read()).GetProperty("transition");
                var task = current.GetProperty("tasks").EnumerateArray().Single(t => t.GetProperty("key").GetString() == "rpo");
                if (action == "review" && task.GetProperty("stage").GetString() == "review") continue;
                await PostForJson(http, path + "/transition", new { id = Guid.NewGuid(), task = action == "register" ? "case" : "rpo", action,
                    expectedVersion = current.GetProperty("version").GetInt32(), source = current.GetProperty("source").GetString(),
                    on = action == "register" ? "2026-10-15" : "2026-12-18", evidence = "Synthetic",
                    confirmedDue = action == "register" ? null : task.GetProperty("dates").GetProperty("proposedDue").GetString() }, ct);
            }
            var latest = await http.GetFromJsonAsync<JsonElement>(package, ct);
            await PostForJson(http, package, next with { id = Guid.NewGuid(), expectedVersion = 3,
                source = latest.GetProperty("source").GetString(), notes = complete }, ct);
            var ready = await Preview();
            Assert.Empty(ready.GetProperty("blockers").EnumerateArray());
            var apply = new { id = Guid.NewGuid(), profileVersion = 1, packageVersion = 4,
                source = ready.GetProperty("source").GetString(), booksFrom = "2026-11-01", vatFrom = "2026-10-15",
                evidence = "Synthetic decision", confirmed = true };
            using var invalidApply = await Post(http, conversion, apply with { confirmed = false }, ct);
            await CheckProblem(invalidApply, HttpStatusCode.BadRequest, "conversionInvalid", ct);
            using var outdated = await Post(http, conversion, apply with { source = expense.source }, ct);
            await CheckProblem(outdated, HttpStatusCode.Conflict, "conversionConflict", ct);
            await PostForJson(http, conversion, apply, ct);
            await PostForJson(http, conversion, apply, ct);
            var done = await Preview();
            Assert.True(done.GetProperty("applied").GetBoolean());
            Assert.False(done.GetProperty("changed").GetBoolean());
            Assert.Equal(2, done.GetProperty("profileVersion").GetInt32());
            Assert.Equal(240m, Amount(done, "flatEur"));
            var route = new { date = "2026-10-14", direction = "receivable", audience = "business", domestic = true,
                payment = "transfer", article39 = false };
            async Task<string?> Route(object value) =>
                (await PostForJson(http, "/api/trade/fiscalisation/route", value, ct)).GetProperty("route").GetString();
            Assert.Equal("ordinary", await Route(route));
            Assert.Equal("electronicInvoice", await Route(route with { date = "2026-10-15" }));
            Assert.Equal("electronicInvoice", await Route(route with { date = "2026-11-01" }));
            using var rewrite = await Post(http, "/api/tax/profile", new { id = Guid.NewGuid(), expectedVersion = 2,
                timeline = new { periods = new[] { SyntheticPeriod() }, prior2026 = (object?)null }, reviewed = true }, ct);
            await CheckProblem(rewrite, HttpStatusCode.Conflict, "conversionProtected", ct);
            Assert.Equal(1200m, Amount(done, "incomeEur"));
            Assert.Equal(120m, Amount(done, "expenseEur"));
            Assert.Equal(240m, Amount(await http.GetFromJsonAsync<JsonElement>("/api/tax/flat-rate/2026", ct), "recordedNonCashEur"));
            var balances = done.GetProperty("balances").EnumerateArray().Select(b => Amount(b, "remaining")).Order().ToArray();
            Assert.Equal(new decimal[] { 0, 180, 1200 }, balances);
            using var over = await Post(http, conversion + "/movements", expense with { id = Guid.NewGuid(),
                reference = "Bank-2", amount = "181", source = done.GetProperty("source").GetString() }, ct);
            await CheckProblem(over, HttpStatusCode.BadRequest, "conversionInvalid", ct);
            await PostForJson(http, conversion + "/movements", new { id = Guid.NewGuid(), reference = "Reversal",
                source = done.GetProperty("source").GetString(), expense.item, expense.receiptId, expense.on,
                expense.currency, expense.amount, expense.euroPerUnit, expense.evidence, reverses = expense.id }, ct);
            Assert.Equal(0m, Amount(await Preview(), "expenseEur"));
            Assert.Equal(bytes, await http.GetByteArrayAsync(package + "/1", ct));
        }
        finally { Directory.Delete(statePath, recursive: true); }
    }
}
