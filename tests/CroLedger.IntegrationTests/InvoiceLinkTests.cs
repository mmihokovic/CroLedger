using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Npgsql;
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
    public async Task LinkAdvanceCreditAndRefundWithoutReposting()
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
                var adjusted = draft.Draft with { Lines = [draft.Draft.Lines.Single() with { Quantity = 10m }] };
                draft = await invoices.Update(native, new(draft.Version, adjusted), ct);
                await invoices.Issue(native, new(draft.Version), "admin", ct);
            }
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            var invoice = "/api/invoices/" + native;
            var url = invoice + "/adjustments";
            var pdf = await http.GetByteArrayAsync(invoice + "/pdf", ct);
            Task<JsonElement> Links() => http.GetFromJsonAsync<JsonElement>(url, ct);
            async Task<int> Version() => (await http.GetFromJsonAsync<JsonElement>(invoice, ct)).GetProperty("version").GetInt32();
            var receipt = Guid.NewGuid();
            await PostForJson(http, "/api/receipts/standalone", new
            {
                id = receipt, receivedOn = "2026-12-01", channel = "nonCash", currency = "GBP", amount = "300",
                documentNumber = "ADV-1", description = "Synthetic advance", reference = "ADV-1", treatment = "turnover",
                exclusionReason = (string?)null, euroPerUnit = "1.20", rateDate = "2026-12-01", rateEvidence = "Test rate"
            }, ct);
            var advance = new { id = Guid.NewGuid(), version = await Version(), kind = "advance", source = receipt.ToString(),
                creditId = (Guid?)null, date = "2026-12-01", amount = "300", evidence = "Confirmed customer", confirmed = true };
            await Task.WhenAll(PostForJson(http, url, advance, ct), PostForJson(http, url, advance, ct));
            Assert.Equal(700m, Amount(await Links(), "open"));
            using var reverse = await Post(http, $"/api/receipts/standalone/{receipt}/reverse",
                new { id = Guid.NewGuid(), reference = "TEST-REV", reason = "Test reversal" }, ct);
            await CheckProblem(reverse, HttpStatusCode.Conflict, "adjustmentLinked", ct);
            var payment = new { id = Guid.NewGuid(), receivedOn = "2026-12-18", amount = "700", euroPerUnit = "1.20",
                rateDate = "2026-12-18", rateEvidence = "Test rate", treatment = "turnover", exclusionReason = (string?)null,
                bankReference = "Final payment" };
            using var over = await Post(http, invoice + "/payments", payment with { amount = "701" }, ct);
            Assert.False(over.IsSuccessStatusCode);
            await PostForJson(http, invoice + "/payments", payment, ct);
            var credit = advance with { id = Guid.NewGuid(), version = await Version(), kind = "credit", source = "CN-1",
                date = "2026-12-18", amount = "150" };
            await PostForJson(http, url, credit, ct);
            Assert.Equal(150m, Amount(await Links(), "customerBalance"));
            using var tooMuch = await Post(http, url, credit with { id = Guid.NewGuid(), source = "CN-2", amount = "851", version = await Version() }, ct);
            await CheckProblem(tooMuch, HttpStatusCode.Conflict, "adjustmentInvalid", ct);
            clock.Now = new(2027, 1, 7, 12, 0, 0, TimeSpan.Zero);
            using var nextYearLogin = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, nextYearLogin.StatusCode);
            const string csv = "Completed Date (UTC),ID,Type,Payment currency,Amount,Fee,Total amount,Fee currency,Description\n" +
                "2027-01-05,R1,TRANSFER,GBP,-100,0,-100,GBP,Customer\n2027-01-06,R2,TRANSFER,GBP,-75,0,-75,GBP,Customer";
            var file = new RevolutFileInput(new("refund.csv", Encoding.UTF8.GetBytes(csv)), "Main");
            var check = await PostForJson(http, path + "/preview", file, ct);
            var confirm = new ConfirmStatement(file, check.GetProperty("review").GetString()!, true);
            await PostForJson(http, path + "/confirm", confirm, ct);
            await PostForJson(http, path + "/confirm", confirm, ct);
            var debits = (await Links()).GetProperty("debits").EnumerateArray().ToArray();
            Assert.Equal(2, debits.Length);
            string Source(decimal value) => debits.Single(d => Amount(d, "amount") == value).GetProperty("source").GetString()!;
            var refund = credit with { id = Guid.NewGuid(), version = await Version(), kind = "refund", source = Source(100),
                date = "2027-01-05", amount = "100", creditId = credit.id };
            await PostForJson(http, url, refund, ct);
            Assert.Equal(50m, Amount(await Links(), "customerBalance"));
            var reviewed = await http.GetFromJsonAsync<JsonElement>(path + "/review/2027", ct);
            var linkedRow = reviewed.EnumerateArray().Single(r => r.GetProperty("identity").GetString() == refund.source);
            Assert.Equal(native, linkedRow.GetProperty("refundInvoiceId").GetGuid());
            var closeView = await http.GetFromJsonAsync<JsonElement>("/api/tax/close/2026", ct);
            var yearRows = Assert.Single(closeView.GetProperty("data").GetProperty("invoices").EnumerateArray())
                .GetProperty("adjustments").EnumerateArray().ToArray();
            Assert.Equal(2, yearRows.Length);
            Assert.DoesNotContain(yearRows, a => a.GetProperty("kind").GetString() == "refund");
            using var repeated = await Post(http, url, refund with { id = Guid.NewGuid(), version = await Version() }, ct);
            await CheckProblem(repeated, HttpStatusCode.Conflict, "adjustmentInvalid", ct);
            using var excess = await Post(http, url, refund with { id = Guid.NewGuid(), version = await Version(), source = Source(75),
                date = "2027-01-06", amount = "75" }, ct);
            await CheckProblem(excess, HttpStatusCode.Conflict, "adjustmentInvalid", ct);
            var correction = new { reason = "Wrong source" };
            using var linked = await Post(http, url + "/" + credit.id + "/correct", correction, ct);
            await CheckProblem(linked, HttpStatusCode.Conflict, "adjustmentLinked", ct);
            await PostForJson(http, url + "/" + refund.id + "/correct", correction, ct);
            Assert.Equal(150m, Amount(await Links(), "customerBalance"));
            Assert.Equal(1200m, Amount(await http.GetFromJsonAsync<JsonElement>("/api/receipts/2026/kpr", ct), "nonCashEur"));
            Assert.Equal(pdf, await http.GetByteArrayAsync(invoice + "/pdf", ct));
            // Apply a December receipt to a January final invoice, preserving its original KPR year.
            var december = Guid.NewGuid();
            await PostForJson(http, "/api/receipts/standalone", new
            {
                id = december, receivedOn = "2026-12-28", channel = "nonCash", currency = "GBP", amount = "300",
                documentNumber = "ADV-2", description = "December advance", reference = "ADV-2", treatment = "turnover",
                exclusionReason = (string?)null, euroPerUnit = "1.20", rateDate = "2026-12-28", rateEvidence = "Test rate"
            }, ct);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var invoices = scope.ServiceProvider.GetRequiredService<InvoicingService>();
                var draft = await invoices.CreateDemo(false, ct);
                var adjusted = draft.Draft with { Lines = [draft.Draft.Lines.Single() with { Quantity = 10m }] };
                draft = await invoices.Update(draft.Summary.Id, new(draft.Version, adjusted), ct);
                var final = await invoices.Issue(draft.Summary.Id, new(draft.Version), "admin", ct);
                var next = "/api/invoices/" + final.Summary.Id + "/adjustments";
                var link = advance with { id = Guid.NewGuid(), version = final.Version, date = "2026-12-28", source = december.ToString() };
                var result = await PostForJson(http, next, link, ct);
                Assert.Equal(700m, Amount(result.GetProperty("summary"), "open"));
                Assert.Equal(1560m, Amount(await http.GetFromJsonAsync<JsonElement>("/api/receipts/2026/kpr", ct), "nonCashEur"));
                Assert.Equal(0m, Amount(await http.GetFromJsonAsync<JsonElement>("/api/receipts/2027/kpr", ct), "nonCashEur"));
            }
            await using var connection = new NpgsqlConnection(postgres.GetConnectionString());
            await connection.OpenAsync(ct);
            await using var close = new NpgsqlCommand("""
                INSERT INTO trade_year_revisions ("Id","Year","Version","Actor","SavedAt","Request","Review","Action")
                VALUES (gen_random_uuid(),2027,1,'test',now(),'{}','{}','close')
                """, connection);
            await close.ExecuteNonQueryAsync(ct);
            using var locked = await Post(http, url, refund with { id = Guid.NewGuid(), version = await Version() }, ct);
            await CheckProblem(locked, HttpStatusCode.Conflict, "yearLocked", ct);
        }
        finally { Directory.Delete(statePath, recursive: true); }
    }
}
