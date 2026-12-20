using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

namespace CroLedger.IntegrationTests;

public sealed partial class FlatRateTaxReportTests
{
    [Fact]
    public async Task TradeFiscalRoutesDocumentsReceiptsAndRetries()
    {
        const string path = "/api/trade/fiscalisation";
        const string password = "Synthetic domestic administrator password";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var statePath = Directory.CreateTempSubdirectory("croledger-domestic-").FullName;
        try
        {
            var clock = new TestClock(new(2027, 1, 15, 15, 0, 0, TimeSpan.Zero));
            await using var app = new DemoApi(postgres.GetConnectionString(), statePath, clock);
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            await using (var scope = app.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(
                    new PasswordHasher<string>().HashPassword("admin", password), ct);
            using var denied = await http.GetAsync(path + "/invoices", ct);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            using var wrong = await http.GetAsync("/api/company/fiscalisation/invoices", ct);
            await CheckProblem(wrong, HttpStatusCode.Conflict, "companyOnly", ct);

            var periods = new[] { SyntheticPeriod(), SyntheticPeriod("2027-01-01", "2027-12-31", "income") };
            await PostForJson(http, "/api/tax/profile", new { id = Guid.NewGuid(), expectedVersion = 0,
                timeline = new { periods, prior2026 = (object?)null }, reviewed = true }, ct);
            var route = new { date = "2026-12-31", direction = "receivable", audience = "business", domestic = true,
                payment = "transfer", article39 = false };
            async Task<string?> Classify(object value) =>
                (await PostForJson(http, path + "/route", value, ct)).GetProperty("route").GetString();
            Assert.Equal("ordinary", await Classify(route));
            Assert.Equal("electronicInvoice", await Classify(route with { direction = "payable" }));
            Assert.Equal("electronicInvoice", await Classify(route with { date = "2027-01-01" }));
            Assert.Equal("ordinary", await Classify(route with { date = "2027-01-01", domestic = false }));
            Assert.Equal("consumerFiscalisation", await Classify(route with { audience = "consumer" }));

            var address = new PostalAddress("Primjer 1", "Zagreb", "10000");
            var date = new DateOnly(2026, 12, 14);
            var supplier = new TaxpayerDetails("Synthetic seller", "Primjer 1", "12345123454", VatStatus.OutsideRegister,
                "demo@example.invalid", "HR1210010051863000160", "NBHRHR2XXXX", "DEMO", 1, "EUR", "hr", 30);
            var xml = CroatianUbl.Write(new(Guid.NewGuid(), "1/STORE/1", date, new(10, 0), date, date,
                InvoiceAudience.Business, new("Test buyer", "11000000004", address, "HR11000000004"), address,
                "23456123457", "Operator", null, null, [new("Service", "HUR", 1, 100, "62.20.20", 0)]), supplier, true);
            var inbound = new { id = Guid.NewGuid(), receivedOn = "2026-12-14", audience = "business",
                receiptReference = "EXT-1", document = new AttachmentInput("receipt.xml", xml), channel = "intermediary" };
            var read = await PostForJson(http, path + "/receive", inbound, ct);
            Assert.Equal("2026-12-21", read.GetProperty("outstanding")[0].GetProperty("dueOn").GetString());
            var same = await PostForJson(http, path + "/receive", inbound with { id = Guid.NewGuid() }, ct);
            Assert.Equal(inbound.id, same.GetProperty("id").GetGuid());
            var url = path + "/invoices/" + inbound.id;
            Assert.Equal(xml, await http.GetByteArrayAsync(url + "/xml", ct));
            var failed = new { id = Guid.NewGuid(), action = "receiptFiscalisation", eventOn = "2026-12-15",
                reference = "TRY1", reason = "Offline", failed = true };
            var retry = await PostForJson(http, url + "/evidence", failed, ct);
            Assert.Single(retry.GetProperty("outstanding").EnumerateArray());
            var success = failed with { id = Guid.NewGuid(), reference = "ACK1", reason = "", failed = false };
            await PostForJson(http, url + "/evidence", success, ct);
            var ack = await PostForJson(http, url + "/evidence", success, ct);
            Assert.Empty(ack.GetProperty("outstanding").EnumerateArray());
            Assert.Equal(3, ack.GetProperty("evidence").GetArrayLength());
            var rejectionRetry = await PostForJson(http, url + "/evidence", failed with { id = Guid.NewGuid(),
                action = "rejection", reference = "REJECT-FAIL" }, ct);
            Assert.Equal("rejection", Assert.Single(rejectionRetry.GetProperty("outstanding").EnumerateArray()).GetProperty("action").GetString());
            var rejected = await PostForJson(http, url + "/evidence", success with { id = Guid.NewGuid(),
                action = "rejection", reason = "Incorrect service", reference = "REJECT-1" }, ct);
            Assert.Empty(rejected.GetProperty("outstanding").EnumerateArray());
            Assert.Contains(rejected.GetProperty("evidence").EnumerateArray(), e =>
                e.GetProperty("action").GetString() == "rejection" && e.GetProperty("dueOn").GetString() == "2027-01-20");

            var draft = new { id = Guid.NewGuid(), number = "2/STORE/1", issueDate = "2027-01-04", issueTime = "10:00:00",
                supplyDate = "2027-01-04", dueDate = "2027-01-12", audience = "business", supplierAddress = address,
                buyer = new { name = "Test buyer", oib = supplier.Oib, address, vatId = "HR" + supplier.Oib },
                operatorOib = "23456123457", operatorName = "Operator", buyerReference = (string?)null, orderReference = (string?)null,
                lines = new[] { new { name = "Service", unit = "HUR", quantity = "1", unitPrice = "100", kpd = "62.20.20", vatRate = "0" } } };
            var outgoing = await PostForJson(http, path + "/prepare", draft, ct);
            Assert.Equal(100m, Amount(outgoing.GetProperty("document"), "payable"));
            var saleUrl = path + "/invoices/" + draft.id;
            foreach (var action in new[] { "exchange", "issueFiscalisation" })
                await PostForJson(http, saleUrl + "/evidence", new { id = Guid.NewGuid(), action, reference = "SYN-" + action,
                    eventOn = draft.issueDate }, ct);
            var collection = new { id = Guid.NewGuid(), receivedOn = "2027-01-07", channel = "nonCash", currency = "EUR",
                amount = "40", documentNumber = draft.number, description = "Synthetic sale", reference = "KPR-1", treatment = "turnover" };
            await PostForJson(http, "/api/receipts/standalone", collection, ct);
            Assert.Single((await http.GetFromJsonAsync<JsonElement>(saleUrl + "/collections", ct)).EnumerateArray());
            var detail = await http.GetFromJsonAsync<JsonElement>(saleUrl, ct);
            var pending = Assert.Single(detail.GetProperty("outstanding").EnumerateArray());
            Assert.Equal("collection", pending.GetProperty("action").GetString());
            Assert.Equal("2027-02-20", pending.GetProperty("dueOn").GetString());
            var payment = new { id = Guid.NewGuid(), eventOn = collection.receivedOn, action = "collection",
                reference = "COL-1", bankLineId = collection.id };
            await PostForJson(http, saleUrl + "/payload", payment, ct);
            var reported = await PostForJson(http, saleUrl + "/evidence", payment, ct);
            Assert.Empty(reported.GetProperty("outstanding").EnumerateArray());
            await PostForJson(http, saleUrl + "/evidence", payment, ct);
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>(saleUrl + "/collections", ct)).EnumerateArray());
            using var reversed = await Post(http, "/api/receipts/standalone/" + collection.id + "/reverse",
                new { id = Guid.NewGuid(), reference = "R-1", reason = "Test correction" }, ct);
            await CheckProblem(reversed, HttpStatusCode.Conflict, "reportedReceipt", ct);
            await CheckTradeSale(http, path, ct);
        }
        finally { Directory.Delete(statePath, recursive: true); }
    }

    private static async Task CheckTradeSale(HttpClient http, string path, CancellationToken ct)
    {
        var sale = new { id = Guid.NewGuid(), issuedOn = "2026-12-14", issuedAt = "12:45:00", premise = "PP1",
            device = "1", serial = 1, byPremise = false, premiseEvidence = "Test act", operatorCode = "OP1",
            operatorOib = "23456123457", audience = "consumer", payment = "cash", buyerOib = (string?)null,
            amount = "10.50", reference = "TEST1", zki = new string('a',32), jir = (Guid?)null, interruptedOn = (string?)"2026-12-14",
            refundOf = (Guid?)null, qr = $"https://porezna.gov.hr/rn?zki={new string('a',32)}&datv=20261214_1245&izn=1050" };
        var pdf = new AttachmentInput("test.pdf", "%PDF-1.7\nSynthetic receipt"u8.ToArray());
        var saved = await PostForJson(http, path + "/sales", new { sale, pdf }, ct);
        Assert.Equal("2026-12-16", saved.GetProperty("retryBy").GetString());
        var confirmation = new { jir = Guid.NewGuid(), confirmedOn = "2026-12-15", reference = "TEST-OK" };
        for (var n = 0; n < 2; n++)
            await PostForJson(http, path + "/sales/" + sale.id + "/confirm", confirmation, ct);
        var refund = sale with { id = Guid.NewGuid(), serial = 2, reference = "TEST2", jir = Guid.NewGuid(), interruptedOn = null,
            amount = "-10.50", refundOf = sale.id, zki = new string('b', 32), qr = sale.qr.Replace("1050", "-1050").Replace(sale.zki, new string('b',32)) };
        using var gap = await Post(http, path + "/sales", new { sale = refund with { serial = 3 }, pdf }, ct);
        await CheckProblem(gap, HttpStatusCode.Conflict, "tradeSequence", ct);
        await PostForJson(http, path + "/sales", new { sale = refund, pdf }, ct);
        using var extra = await Post(http, path + "/sales", new { sale = refund with { serial = 3, id = Guid.NewGuid(),
            jir = Guid.NewGuid(), zki = new string('c', 32), qr = refund.qr.Replace(refund.zki, new string('c', 32)) }, pdf }, ct);
        await CheckProblem(extra, HttpStatusCode.Conflict, "fiscalOriginal", ct);
        Assert.Equal(2, (await http.GetFromJsonAsync<JsonElement>(path + "/sales/2026", ct)).GetArrayLength());
    }
}
