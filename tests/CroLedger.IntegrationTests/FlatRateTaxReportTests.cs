using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace CroLedger.IntegrationTests;

public sealed partial class FlatRateTaxReportTests
{
    [Fact]
    public async Task ReconcilesReceiptsAndArchivesAnIdempotentPosdAndItsAcknowledgement()
    {
        const string path = "/api/tax/flat-rate/2026";
        const string password = "Synthetic PO-SD administrator password";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var connection = postgres.GetConnectionString();
        await using (var preTaxDb = new CroLedgerDb(new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options))
            await preTaxDb.GetService<IMigrator>().MigrateAsync("20261204210412_CompanyOperations", ct);

        var statePath = Directory.CreateTempSubdirectory("croledger-posd-").FullName;
        var clock = new TestClock(new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
        try
        {
            await using var app = new DemoApi(connection, statePath, clock);
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            using var unauthenticated = await http.GetAsync(path, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

            Guid invoiceId;
            var originalPaymentId = Guid.NewGuid();
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var services = scope.ServiceProvider;
                var hash = new PasswordHasher<string>().HashPassword("admin", password);
                await services.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(hash, ct);
                var invoices = services.GetRequiredService<InvoicingService>();
                var draft = await invoices.CreateDemo(eu: false, ct);
                invoiceId = draft.Summary.Id;
                await invoices.Issue(invoiceId, new(draft.Version), "admin", ct);
                var date = services.GetRequiredService<BusinessClock>().Today;
                await services.GetRequiredService<ReceiptService>().Record(invoiceId,
                    new(originalPaymentId, date, 600m, 1.175m, date, "Synthetic exchange rate",
                        ReceiptTreatment.Turnover, null, "Synthetic bank reference"), ct);
            }

            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            var year = await http.GetFromJsonAsync<JsonElement>(path, ct);
            Assert.Equal("705.00", year.GetProperty("recordedNonCashEur").GetString());
            var facts = new
            {
                from = "2026-01-01", to = "2026-12-31", cashEur = "500", nonCashEur = "1000",
                paidTaxEur = "150", relief = "none", kprEvidence = "Reconciled synthetic KPR",
                paymentEvidence = "Confirmed synthetic advances", confirmed = true
            };

            using var noCsrf = await http.PostAsJsonAsync(path + "/preview", facts, ct);
            Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
            using var undercount = await Post(http, path + "/preview", facts with { nonCashEur = "704.99" }, ct);
            await CheckProblem(undercount, HttpStatusCode.Conflict, "flatRateReconcile", ct);
            using var outside = await Post(http, path + "/preview", facts with { to = "2026-11-30" }, ct);
            await CheckProblem(outside, HttpStatusCode.Conflict, "flatRateReceiptPeriod", ct);

            foreach (var (receipts, monthly, annual) in new[] { ("45000", "150.00", "900.00"), ("55000", "270.00", "1080.00") })
            {
                var high = await PostForJson(http, path + "/preview", facts with { cashEur = "0", nonCashEur = receipts }, ct);
                Assert.Equal(monthly, high.GetProperty("amounts").GetProperty("monthlyTaxEur").GetString());
                Assert.Equal(annual, high.GetProperty("amounts").GetProperty("taxEur").GetString());
            }

            using var previewResponse = await Post(http, path + "/preview", facts, ct);
            previewResponse.EnsureSuccessStatusCode();
            var preview = await previewResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Equal("203.40", preview.GetProperty("amounts").GetProperty("taxEur").GetString());
            Assert.Equal("53.40", preview.GetProperty("amounts").GetProperty("toPayEur").GetString());
            Assert.Single(preview.GetProperty("receiptIds").EnumerateArray());

            var id = Guid.NewGuid();
            var filer = new
            {
                firstName = "Iva", lastName = "Primjer", town = "Zagreb", street = "Primjerna ulica",
                houseNumber = "1", activityName = "Razvoj & testiranje", activityCode = "6201",
                activityAddress = "Primjerna ulica 1, Zagreb"
            };
            var input = new { id, facts, filer };
            var reportPath = path + "/reports/" + id;
            using var saved = await Post(http, path + "/reports", input, ct);
            saved.EnsureSuccessStatusCode();
            var snapshot = await saved.Content.ReadFromJsonAsync<JsonElement>(ct);
            var tracePath = reportPath + "/trace";
            var trace = await http.GetFromJsonAsync<JsonElement>(tracePath, ct);
            Assert.Equal(500m, Amount(trace, "cashDelta"));
            Assert.Equal(295m, Amount(trace, "nonCashDelta"));
            Assert.Equal(705m, Amount(trace.GetProperty("book"), "nonCashEur"));
            var hashOfXml = snapshot.GetProperty("xmlSha256").GetString();
            Assert.Equal(id, snapshot.GetProperty("id").GetGuid());
            using var retry = await Post(http, path + "/reports", input, ct);
            Assert.Equal(hashOfXml, (await retry.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("xmlSha256").GetString());
            using var conflict = await Post(http, path + "/reports", input with { facts = facts with { paidTaxEur = "140" } }, ct);
            await CheckProblem(conflict, HttpStatusCode.Conflict, "posdIdConflict", ct);

            var xml = await http.GetByteArrayAsync(reportPath + "/xml", ct);
            Assert.Equal(hashOfXml, Convert.ToHexString(SHA256.HashData(xml)));
            using var stream = new MemoryStream(xml);
            var root = XDocument.Load(stream).Root!;
            Assert.Equal("ObrazacPOSD", root.Name.LocalName);
            Assert.EndsWith("/v3-0", root.Name.NamespaceName);
            Assert.Equal("00000000000", Value(root, "OIB"));
            Assert.Equal("Razvoj & testiranje", Value(root, "NazivDjelatnosti"));
            Assert.Equal("1500.00", Value(root, "Ukupno"));
            Assert.Equal("53.40", Value(root, "RazlikaZaUplatu"));

            clock.Now = new(2027, 1, 15, 12, 0, 0, TimeSpan.Zero);
            using var nextYearLogin = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, nextYearLogin.StatusCode);
            var acknowledgement = "%PDF-1.7\nsynthetic acknowledgement"u8.ToArray();
            var filing = new
            {
                filedOn = "2027-01-15", reference = "TEST-PO-SD",
                acknowledgement = new AttachmentInput("receipt.pdf", acknowledgement)
            };
            using var attached = await Post(http, reportPath + "/filing", filing, ct);
            attached.EnsureSuccessStatusCode();
            using var retryFiling = await Post(http, reportPath + "/filing", filing, ct);
            retryFiling.EnsureSuccessStatusCode();
            using var differentFiling = await Post(http, reportPath + "/filing", filing with { reference = "TEST-DIFFERENT" }, ct);
            await CheckProblem(differentFiling, HttpStatusCode.Conflict, "posdFilingConflict", ct);
            Assert.Equal(acknowledgement, await http.GetByteArrayAsync(reportPath + "/filing", ct));
            Assert.Equal(xml, await http.GetByteArrayAsync(reportPath + "/xml", ct));

            var reread = await http.GetFromJsonAsync<JsonElement>(path, ct);
            var report = Assert.Single(reread.GetProperty("reports").EnumerateArray());
            Assert.Equal("TEST-PO-SD", report.GetProperty("filing").GetProperty("reference").GetString());
            Assert.False(report.GetProperty("kprChanged").GetBoolean());

            using var anonymous = app.CreateClient(new() { AllowAutoRedirect = false });
            using var deniedTrace = await anonymous.GetAsync(tracePath, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, deniedTrace.StatusCode);
            // Exercise a backup restore into an isolated database, then change only the receipt identity.
            var restored = new NpgsqlConnectionStringBuilder(connection);
            var user = restored.Username!;
            var dump = await postgres.ExecAsync(["pg_dump", "-U", user, "-Fc", "-f", "/tmp/posd.dump", restored.Database!], ct);
            Assert.Equal(0, dump.ExitCode);
            restored.Database = "rehearsal";
            Assert.Equal(0, (await postgres.ExecAsync(["createdb", "-U", user, "rehearsal"], ct)).ExitCode);
            var recovery = await postgres.ExecAsync(
                ["pg_restore", "-e", "-U", user, "-d", "rehearsal", "/tmp/posd.dump"], ct);
            Assert.Equal(0, recovery.ExitCode);
            const string purpose = "CroLedger synthetic recovery probe";
            var probe = app.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(purpose).Protect("test");
            var recoveredState = Directory.CreateDirectory(Path.Combine(statePath, "recovered")).FullName;
            var recoveredKeys = Directory.CreateDirectory(Path.Combine(recoveredState, "keys")).FullName;
            foreach (var key in Directory.GetFiles(Path.Combine(statePath, "keys"), "*.xml"))
                File.Copy(key, Path.Combine(recoveredKeys, Path.GetFileName(key)));
            await using (var copy = new DemoApi(restored.ConnectionString, recoveredState, clock))
            {
                var protector = copy.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(purpose);
                Assert.Equal("test", protector.Unprotect(probe));
                using var client = copy.CreateClient(new() { AllowAutoRedirect = false });
                using var auth = await Post(client, "/api/session/login", new { password }, ct);
                auth.EnsureSuccessStatusCode();
                Assert.Equal(xml, await client.GetByteArrayAsync(reportPath + "/xml", ct));
                Assert.Equal(acknowledgement, await client.GetByteArrayAsync(reportPath + "/filing", ct));
                var before = await client.GetFromJsonAsync<JsonElement>(tracePath, ct);
                Assert.Equal(trace.GetProperty("book").GetRawText(), before.GetProperty("book").GetRawText());
                var payments = $"/api/invoices/{invoiceId}/payments";
                using var undo = await Post(client, $"{payments}/{originalPaymentId}/reverse",
                    new { id = Guid.NewGuid(), reference = "RESTORE-TEST", reason = "Synthetic identity correction" }, ct);
                undo.EnsureSuccessStatusCode();
                var replacementId = Guid.NewGuid();
                await PostForJson(client, payments, new {
                    id = replacementId, receivedOn = "2026-12-10", amount = "600", euroPerUnit = "1.175",
                    rateDate = "2026-12-10", rateEvidence = "Synthetic", treatment = "turnover",
                    exclusionReason = (string?)null, bankReference = "Synthetic bank reference"
                }, ct);
                var result = await client.GetFromJsonAsync<JsonElement>(path, ct);
                Assert.True(Assert.Single(result.GetProperty("reports").EnumerateArray()).GetProperty("kprChanged").GetBoolean());
                var changed = await client.GetFromJsonAsync<JsonElement>(tracePath, ct);
                Assert.Equal(originalPaymentId, Assert.Single(changed.GetProperty("receiptIds").EnumerateArray()).GetGuid());
                var active = Assert.Single(changed.GetProperty("current").EnumerateArray(), e => e.GetProperty("included").GetBoolean());
                Assert.Equal(replacementId, active.GetProperty("id").GetGuid());
                Assert.Equal(705m, Amount(active, "euroAmount"));
                Assert.Equal(xml, await client.GetByteArrayAsync(reportPath + "/xml", ct));
            }

            await CheckTurnoverBook(http, invoiceId, originalPaymentId, ct);
            var after = await http.GetFromJsonAsync<JsonElement>(tracePath, ct);
            Assert.Equal(trace.GetProperty("book").GetRawText(), after.GetProperty("book").GetRawText());
            Assert.Contains(after.GetProperty("current").EnumerateArray(), e => e.GetProperty("id").GetGuid() == originalPaymentId &&
                e.GetProperty("reversal").ValueKind == JsonValueKind.Object);
            using var wrong = await http.GetAsync(tracePath.Replace("/2026/", "/2025/"), ct);
            Assert.Equal(HttpStatusCode.NotFound, wrong.StatusCode);
            using var undercountedCash = await Post(http, path + "/preview", facts with { cashEur = "64.99" }, ct);
            await CheckProblem(undercountedCash, HttpStatusCode.Conflict, "flatRateReconcile", ct);
            var revised = await PostForJson(http, path + "/preview", facts with { cashEur = "65", nonCashEur = "677.50" }, ct);
            Assert.Equal(65m, Amount(revised, "recordedCashEur"));
            Assert.Equal(677.50m, Amount(revised, "recordedNonCashEur"));
            Assert.Equal(3, revised.GetProperty("receiptIds").GetArrayLength());

            var afterCorrection = await http.GetFromJsonAsync<JsonElement>(path, ct);
            var previousReport = Assert.Single(afterCorrection.GetProperty("reports").EnumerateArray());
            Assert.True(previousReport.GetProperty("kprChanged").GetBoolean());
            Assert.Equal(hashOfXml, previousReport.GetProperty("xmlSha256").GetString());
            Assert.Equal(xml, await http.GetByteArrayAsync(reportPath + "/xml", ct));
            Assert.Equal(acknowledgement, await http.GetByteArrayAsync(reportPath + "/filing", ct));

            await using var currentDb = new CroLedgerDb(new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options);
            var downgrade = await Assert.ThrowsAsync<PostgresException>(() =>
                currentDb.GetService<IMigrator>().MigrateAsync("20261210124341_FlatRateTaxReports", ct));
            Assert.Contains("KPR history requires the current schema", downgrade.MessageText);
            // EF can commit newer Down steps before reaching the KPR guard. Bring the
            // schema back to the running API version before reading the preserved rows.
            await currentDb.Database.MigrateAsync(ct);
            var preserved = await http.GetFromJsonAsync<JsonElement>("/api/receipts/2026/kpr", ct);
            Assert.Equal(742.50m, Amount(preserved, "totalEur"));
        }
        finally
        {
            Directory.Delete(statePath, recursive: true);
        }
    }

    [Theory]
    [InlineData("TRANSFER")]
    [InlineData("TOPUP")]
    public async Task RevolutStatementRetriesPreserveOneReviewedGbpReceiptInKprAndPosd(string kind)
    {
        const string password = "Synthetic Revolut workflow administrator password";
        const string bankPath = "/api/receipts/revolut";
        const string bookPath = "/api/receipts/2026/kpr";
        const string taxPath = "/api/tax/flat-rate/2026";
        const string header = "Date completed (UTC),ID,Type,Payment currency,Amount,Fee,State,Description,Reference,Orig currency,Total amount,Fee currency";
        var customer = $"2026-12-09 23:30:01.1234567,SYN-UK,{kind},GBP,600.00,0.00,COMPLETED,\"Demo UK, software\",UK-REF,GBP,600.00,GBP";
        const string fee = "2026-12-10 08:04:00,SYN-FEE,FEE,GBP,-3.00,0.00,COMPLETED,Demo fee,,GBP,-3.00,GBP";
        const string transfer = "2026-12-10 08:05:00,SYN-INTERNAL,EXCHANGE,GBP,50.00,0.00,COMPLETED,Demo internal exchange,,EUR,50.00,GBP";
        const string netPayment = "2026-12-10 08:06:00,SYN-NET,TRANSFER,GBP,15.00,1.00,COMPLETED,Demo with fee,,GBP,14.00,GBP";
        const string pending = ",SYN-PENDING,TRANSFER,GBP,50.00,0.00,PENDING,Demo pending,,GBP,50.00,GBP";
        var csv = string.Join('\n', header, customer, fee, transfer, netPayment, pending);
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var connection = postgres.GetConnectionString();
        var statePath = Directory.CreateTempSubdirectory("croledger-revolut-").FullName;
        try
        {
            var clock = new TestClock(new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
            await using var app = new DemoApi(connection, statePath, clock);
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            Guid invoiceId;
            Guid otherInvoiceId;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var services = scope.ServiceProvider;
                var hash = new PasswordHasher<string>().HashPassword("admin", password);
                await services.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(hash, ct);
                var invoices = services.GetRequiredService<InvoicingService>();
                var draft = await invoices.CreateDemo(eu: false, ct);
                invoiceId = draft.Summary.Id;
                var adjusted = draft.Draft with { Lines = [draft.Draft.Lines.Single() with { Quantity = 6m }] };
                draft = await invoices.Update(invoiceId, new(draft.Version, adjusted), ct);
                await invoices.Issue(invoiceId, new(draft.Version), "admin", ct);
                var otherDraft = await invoices.CreateDemo(eu: false, ct);
                otherInvoiceId = otherDraft.Summary.Id;
                await invoices.Issue(otherInvoiceId, new(otherDraft.Version), "admin", ct);
            }

            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            var uncompleted = await PostForJson(http, bankPath + "/import", new { csv = string.Join('\n', header, pending) }, ct);
            Assert.Equal(1, uncompleted.GetProperty("skipped").GetInt32());
            Assert.Equal(JsonValueKind.Null, uncompleted.GetProperty("latestReceiptDate").ValueKind);
            var first = await PostForJson(http, bankPath + "/import", new { csv }, ct);
            Assert.Equal(4, first.GetProperty("imported").GetInt32());
            Assert.Equal(0, first.GetProperty("duplicates").GetInt32());
            Assert.Equal(1, first.GetProperty("skipped").GetInt32());
            var repeated = await PostForJson(http, bankPath + "/import", new { csv }, ct);
            Assert.Equal(0, repeated.GetProperty("imported").GetInt32());
            Assert.Equal(4, repeated.GetProperty("duplicates").GetInt32());

            const string fresh = "2026-12-10 09:00:00,SYN-FRESH,TRANSFER,GBP,1.00,0.00,COMPLETED,Demo fresh,,GBP,1.00,GBP";
            using var badImport = await Post(http, bankPath + "/import",
                new { csv = string.Join('\n', header, fresh, customer.Replace("600.00", "601.00")) }, ct);
            await CheckProblem(badImport, HttpStatusCode.Conflict, "revolutTransactionConflict", ct);
            if (kind == "TOPUP")
            {
                var file = new RevolutFileInput(new("synthetic.csv", System.Text.Encoding.UTF8.GetBytes(csv)), "Main");
                var preview = await PostForJson(http, bankPath + "/preview", file, ct);
                await PostForJson(http, bankPath + "/confirm", new ConfirmStatement(file,
                    preview.GetProperty("review").GetString()!, true), ct);
                var items = await http.GetFromJsonAsync<BankItem[]>(bankPath + "/review/2026", ct);
                var item = Assert.Single(items!, r => r.Line.BankId == "SYN-UK");
                var command = new BankReviewInput(item.Identity, "own", "Synthetic own account", null, true, null);
                var version = (await PostForJson(http, bankPath + "/review", command, ct)).GetGuid();
                var held = await http.GetFromJsonAsync<RevolutTransactionView[]>(bankPath + "/2026", ct);
                Assert.DoesNotContain(held!, r => r.EligibleForMatch);
                using var stale = await Post(http, bankPath + "/review", command, ct);
                await CheckProblem(stale, HttpStatusCode.Conflict, "bankReviewInvalid", ct);
                await PostForJson(http, bankPath + "/review", command with
                    { Version = version, Kind = "customer", Evidence = "Synthetic payer proof UK-REF" }, ct);
            }
            var rows = await http.GetFromJsonAsync<JsonElement>(bankPath + "/2026", ct);
            Assert.Equal(4, rows.GetArrayLength());
            var row = Assert.Single(rows.EnumerateArray(), row => row.GetProperty("eligibleForMatch").GetBoolean());
            Assert.Equal("Demo UK, software", row.GetProperty("description").GetString());
            Assert.Equal("2026-12-10", row.GetProperty("receivedOn").GetString());
            var path = bankPath + "/" + row.GetProperty("id").GetGuid();
            var before = await http.GetFromJsonAsync<JsonElement>(bookPath, ct);
            Assert.Empty(before.GetProperty("entries").EnumerateArray());

            var choices = await http.GetFromJsonAsync<JsonElement>(path + "/invoices", ct);
            Assert.Contains(choices.EnumerateArray(), choice => choice.GetProperty("id").GetGuid() == invoiceId);
            var match = new
            {
                invoiceId, euroPerUnit = "1.175", rateDate = "2026-12-10",
                rateEvidence = "Fictitious receipt-day rate", confirmedCustomerPayment = true
            };
            using var unconfirmed = await Post(http, path + "/match", match with { confirmedCustomerPayment = false }, ct);
            await CheckProblem(unconfirmed, HttpStatusCode.BadRequest, "revolutConfirm", ct);
            var charged = Assert.Single(rows.EnumerateArray(), row => row.GetProperty("transactionId").GetString() == "SYN-NET");
            using var needsReview = await Post(http, bankPath + "/" + charged.GetProperty("id").GetGuid() + "/match", match, ct);
            await CheckProblem(needsReview, HttpStatusCode.Conflict, "revolutReview", ct);

            var recorded = await Task.WhenAll(PostForJson(http, path + "/match", match, ct), PostForJson(http, path + "/match", match, ct));
            Assert.Equal(recorded[0].GetProperty("id").GetGuid(), recorded[1].GetProperty("id").GetGuid());
            Assert.Equal(705m, Amount(recorded[0], "euroAmount"));
            using var otherMatch = await Post(http, path + "/match", match with { invoiceId = otherInvoiceId }, ct);
            await CheckProblem(otherMatch, HttpStatusCode.Conflict, "revolutAlreadyMatched", ct);

            var invoice = await http.GetFromJsonAsync<JsonElement>("/api/invoices/" + invoiceId, ct);
            Assert.Equal("paid", invoice.GetProperty("summary").GetProperty("paymentStatus").GetString());
            var book = await http.GetFromJsonAsync<JsonElement>(bookPath, ct);
            Assert.Single(book.GetProperty("entries").EnumerateArray());
            Assert.Equal(0m, Amount(book, "cashEur"));
            Assert.Equal(705m, Amount(book, "nonCashEur"));
            var monitor = await http.GetFromJsonAsync<JsonElement>("/api/tax/limits/2026", ct);
            Assert.Equal(705m, Amount(monitor.GetProperty("receipts"), "totalEur"));
            Assert.Equal(1, monitor.GetProperty("receiptCount").GetInt32());
            Assert.Equal(0m, Amount(monitor.GetProperty("vat"), "totalEur"));
            Assert.Equal(1200m, Amount(Assert.Single(monitor.GetProperty("outstanding").EnumerateArray()), "amount"));
            Assert.Equal(2115m, Amount(monitor, "projectedEur"));
            var tax = await http.GetFromJsonAsync<JsonElement>(taxPath, ct);
            Assert.Equal(705m, Amount(tax, "recordedNonCashEur"));
            await using var currentDb = new CroLedgerDb(new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options);
            var downgrade = await Assert.ThrowsAsync<PostgresException>(() =>
                currentDb.GetService<IMigrator>().MigrateAsync("20261210164954_TurnoverBookReceipts", ct));
            Assert.Contains(kind == "TOPUP" ? "Bank review history requires the current schema"
                : "Revolut import history requires the current schema", downgrade.MessageText);
            await currentDb.Database.MigrateAsync(ct);
            clock.Now = new(2027, 1, 5, 12, 0, 0, TimeSpan.Zero);
            using var nextYearLogin = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, nextYearLogin.StatusCode);
            await CheckClosing(http, recorded[0].GetProperty("id").GetGuid(), ct);
            using var blockedImport = await Post(http, bankPath + "/import", new { csv = header + "\n" + fresh }, ct);
            await CheckProblem(blockedImport, HttpStatusCode.Conflict, "yearLocked", ct);
            var replay = await PostForJson(http, bankPath + "/import", new { csv }, ct);
            Assert.Equal(4, replay.GetProperty("duplicates").GetInt32());
            var paymentId = recorded[0].GetProperty("id").GetGuid();
            using var reversed = await Post(http, $"/api/invoices/{invoiceId}/payments/{paymentId}/reverse",
                new { id = Guid.NewGuid(), reference = "TEST-REV", reason = "Test reversal" }, ct);
            await CheckProblem(reversed, HttpStatusCode.Conflict, "yearLocked", ct);
            await PostForJson(http, $"/api/invoices/{otherInvoiceId}/payments", new { id = Guid.NewGuid(),
                receivedOn = "2027-01-05", amount = "10", euroPerUnit = "1.20", rateDate = "2027-01-05",
                rateEvidence = "Synthetic rate", treatment = "turnover", exclusionReason = (string?)null,
                bankReference = "Next year" }, ct);
            var prior = await http.GetFromJsonAsync<JsonElement>("/api/tax/close/2026", ct);
            var oldInvoice = Assert.Single(prior.GetProperty("data").GetProperty("invoices").EnumerateArray(),
                i => i.GetProperty("id").GetGuid() == otherInvoiceId);
            Assert.Equal(0m, Amount(oldInvoice, "paid"));
            Assert.Equal(705m, Amount(prior.GetProperty("data").GetProperty("book"), "totalEur"));
            Assert.Equal(12m, Amount(await http.GetFromJsonAsync<JsonElement>("/api/receipts/2027/kpr", ct), "totalEur"));
        }
        finally
        {
            Directory.Delete(statePath, recursive: true);
        }
    }

    [Fact]
    public async Task ReconcilesQuarterlyAdvancePaymentsAndPreservesSavedPosdAfterCorrection()
    {
        const string password = "Synthetic advances administrator password";
        const string tax = "/api/tax/flat-rate/2026";
        const string advances = tax + "/advances";
        const string quarter = advances + "/4";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var connection = postgres.GetConnectionString();
        await using (var preAdvanceDb = new CroLedgerDb(new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options))
            await preAdvanceDb.GetService<IMigrator>().MigrateAsync("20261210203557_RevolutGbpStatements", ct);

        var clock = new TestClock(new(2027, 1, 4, 22, 59, 0, TimeSpan.Zero));
        var statePath = Directory.CreateTempSubdirectory("croledger-advances-").FullName;
        try
        {
            await using var app = new DemoApi(connection, statePath, clock);
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            using var unauthenticated = await http.GetAsync(advances, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var adminHash = new PasswordHasher<string>().HashPassword("admin", password);
                await scope.ServiceProvider.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(adminHash, ct);
            }
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

            var calendar = await http.GetFromJsonAsync<JsonElement>(advances, ct);
            Assert.Equal("2026-03-31", calendar.GetProperty("quarters")[0].GetProperty("quarterEnd").GetString());
            Assert.Equal("2026-12-31", calendar.GetProperty("quarters")[3].GetProperty("quarterEnd").GetString());
            Assert.Equal(JsonValueKind.Null, calendar.GetProperty("quarters")[3].GetProperty("balanceEur").ValueKind);
            var nextYear = await http.GetFromJsonAsync<JsonElement>("/api/tax/flat-rate/2027/advances", ct);
            Assert.Equal("2027-09-30", nextYear.GetProperty("quarters")[2].GetProperty("quarterEnd").GetString());

            var assessment = new
            {
                id = Guid.NewGuid(), expectedVersion = 0, dueOn = "2026-12-31", amountEur = "50.85",
                evidence = "Synthetic original notice"
            };
            var first = await PostForJson(http, quarter + "/assessment", assessment, ct);
            var same = await PostForJson(http, quarter + "/assessment", assessment, ct);
            Assert.Equal(first.GetProperty("id").GetGuid(), same.GetProperty("id").GetGuid());
            var amended = assessment with { id = Guid.NewGuid(), expectedVersion = 1, dueOn = "2027-01-04", evidence = "Synthetic date confirmed on PKK" };
            await PostForJson(http, quarter + "/assessment", amended, ct);
            using var staleAssessment = await Post(http, quarter + "/assessment", amended with { id = Guid.NewGuid() }, ct);
            await CheckProblem(staleAssessment, HttpStatusCode.Conflict, "advanceAssessmentChanged", ct);
            await PostForJson(http, advances + "/3/assessment", assessment with
            { id = Guid.NewGuid(), dueOn = "2026-09-30", amountEur = "0", evidence = "Synthetic zero assessment" }, ct);
            var onDueDate = await http.GetFromJsonAsync<JsonElement>(advances, ct);
            Assert.Equal(0m, Amount(onDueDate.GetProperty("quarters")[2], "balanceEur"));
            Assert.False(onDueDate.GetProperty("quarters")[3].GetProperty("overdue").GetBoolean());
            Assert.Equal(2, onDueDate.GetProperty("quarters")[3].GetProperty("assessments").GetArrayLength());

            var payment = new
            {
                id = Guid.NewGuid(), paidOn = "2026-12-29", amountEur = "30.00",
                pkkReference = "PKK-SYN-1", bankReference = "BANK-SYN-1"
            };
            var duplicates = await Task.WhenAll(PostForJson(http, quarter + "/payments", payment, ct),
                PostForJson(http, quarter + "/payments", payment, ct));
            Assert.Equal(duplicates[0].GetProperty("id").GetGuid(), duplicates[1].GetProperty("id").GetGuid());
            using var duplicateReference = await Post(http, "/api/tax/flat-rate/2027/advances/1/payments",
                payment with { id = Guid.NewGuid(), pkkReference = "pkk-syn-1" }, ct);
            await CheckProblem(duplicateReference, HttpStatusCode.Conflict, "advanceDuplicatePkk", ct);
            clock.Now = new(2027, 1, 4, 23, 1, 0, TimeSpan.Zero);
            var partial = (await http.GetFromJsonAsync<JsonElement>(advances, ct)).GetProperty("quarters")[3];
            Assert.Equal(20.85m, Amount(partial, "balanceEur"));
            Assert.True(partial.GetProperty("overdue").GetBoolean());

            var secondPayment = payment with { id = Guid.NewGuid(), paidOn = "2027-01-04", amountEur = "20.85",
                pkkReference = "PKK-SYN-2", bankReference = "BANK-SYN-2" };
            await PostForJson(http, quarter + "/payments", secondPayment, ct);
            var paid = await http.GetFromJsonAsync<JsonElement>(advances, ct);
            Assert.Equal(50.85m, Amount(paid, "paidEur"));
            Assert.Equal(0m, Amount(paid.GetProperty("quarters")[3], "balanceEur"));

            var summary = (await http.GetFromJsonAsync<JsonElement>(tax, ct)).GetProperty("advancePayments");
            var facts = new
            {
                from = "2026-01-01", to = "2026-12-31", cashEur = "0", nonCashEur = "0", paidTaxEur = "50.85",
                relief = "none", kprEvidence = "Synthetic KPR", paymentEvidence = "Synthetic PKK", confirmed = true,
                advancePaymentsVersion = summary.GetProperty("version").GetString()
            };
            var filer = new
            {
                firstName = "Iva", lastName = "Primjer", town = "Zagreb", street = "Primjerna ulica",
                houseNumber = "1", activityName = "Testiranje", activityCode = "6201", activityAddress = "Primjerna ulica 1"
            };
            var report = new { id = Guid.NewGuid(), facts, filer };
            var saved = await PostForJson(http, tax + "/reports", report, ct);
            Assert.Equal(2, saved.GetProperty("preview").GetProperty("advancePaymentIds").GetArrayLength());
            var xmlPath = tax + "/reports/" + report.id + "/xml";
            var xml = await http.GetByteArrayAsync(xmlPath, ct);
            using var stream = new MemoryStream(xml);
            var root = XDocument.Load(stream).Root!;
            Assert.Equal("50.85", Value(root, "UkupniUplaceniPorezIPrirez"));
            Assert.Equal("152.55", Value(root, "RazlikaZaUplatu"));

            var correctPath = quarter + "/payments/" + secondPayment.id + "/correct";
            var correction = new { id = Guid.NewGuid(), reason = "Synthetic incorrect allocation" };
            await PostForJson(http, correctPath, correction, ct);
            await PostForJson(http, correctPath, correction, ct);
            using var staleReport = await Post(http, tax + "/reports", report with { id = Guid.NewGuid() }, ct);
            await CheckProblem(staleReport, HttpStatusCode.Conflict, "advancePaymentsChanged", ct);
            var updated = await http.GetFromJsonAsync<JsonElement>(tax, ct);
            Assert.Equal(30m, Amount(updated.GetProperty("advancePayments"), "amountEur"));
            Assert.True(updated.GetProperty("reports")[0].GetProperty("advancePaymentsChanged").GetBoolean());
            Assert.Equal(xml, await http.GetByteArrayAsync(xmlPath, ct));
            await PostForJson(http, tax + "/reports", report, ct);

            await using var currentDb = new CroLedgerDb(new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options);
            var downgrade = await Assert.ThrowsAsync<PostgresException>(() =>
                currentDb.GetService<IMigrator>().MigrateAsync("20261210203557_RevolutGbpStatements", ct));
            Assert.Contains("Flat-rate advance history requires the current schema", downgrade.MessageText);
        }
        finally
        {
            Directory.Delete(statePath, recursive: true);
        }
    }

    [Fact]
    public async Task RecordsPkkContributionVersionsAndPreservesIssuedGbpPaymentInstructions()
    {
        const string password = "Synthetic contribution workflow password";
        const string path = "/api/tax/contributions/2026";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var connection = postgres.GetConnectionString();
        await using (var prior = new CroLedgerDb(new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options))
            await prior.GetService<IMigrator>().MigrateAsync("20261212131239_FlatRateAdvanceLedger", ct);

        var clock = new TestClock(new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));
        var statePath = Directory.CreateTempSubdirectory("croledger-contributions-").FullName;
        try
        {
            await using var app = new DemoApi(connection, statePath, clock, "Local");
            using var http = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            using var unauthorized = await http.GetAsync(path, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
            await CheckGbpDocumentArchive(app.Services, password, ct);

            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            var view = await http.GetFromJsonAsync<JsonElement>(path, ct);
            Assert.Equal(797.20m, Amount(view, "fullMonthBasisEur"));
            var nextYear = await http.GetFromJsonAsync<JsonElement>("/api/tax/contributions/2027", ct);
            Assert.Equal(JsonValueKind.Null, nextYear.GetProperty("fullMonthBasisEur").ValueKind);

            var calculation = new { insurance = "mainActivity", month = 11, pension = "firstAndSecond", basisEur = "797.20" };
            using var unknown = await Post(http, path + "/preview", calculation, ct);
            await CheckProblem(unknown, HttpStatusCode.Conflict, "tradeInsurance", ct);
            var active = SyntheticPeriod();
            await PostForJson(http, "/api/tax/profile", new { id = Guid.NewGuid(), expectedVersion = 0,
                timeline = new { periods = new[] { active }, prior2026 = (object?)null }, reviewed = true }, ct);
            var estimate = await PostForJson(http, path + "/preview", calculation, ct);
            Assert.Equal(290.98m, Amount(estimate.GetProperty("amounts"), "total"));
            var facts = new
            {
                calculation, dueOn = "2026-12-15", evidence = "Synthetic contribution decision",
                assessed = new { pensionFirst = "119.58", pensionSecond = "39.86", health = "131.54" },
                settlement = new { asOf = "2026-12-10", reference = "SYN-PKK", paid = new { pensionFirst = "60", pensionSecond = "40", health = "0" } }
            };
            var input = new { id = Guid.NewGuid(), expectedVersion = 0, facts };
            var records = await Task.WhenAll(PostForJson(http, path + "/periods", input, ct),
                PostForJson(http, path + "/periods", input, ct));
            Assert.Equal(records[0].GetProperty("id").GetGuid(), records[1].GetProperty("id").GetGuid());
            Assert.Equal(59.58m, Amount(records[0].GetProperty("balance"), "pensionFirst"));
            Assert.Equal(-0.14m, Amount(records[0].GetProperty("balance"), "pensionSecond"));

            var updated = input with { id = Guid.NewGuid(), expectedVersion = 1, facts = facts with
            { settlement = facts.settlement with { asOf = "2026-12-12", paid = facts.assessed } } };
            var saved = await PostForJson(http, path + "/periods", updated, ct);
            Assert.Equal(0m, Amount(saved.GetProperty("balance"), "total"));
            using var stale = await Post(http, path + "/periods", updated with { id = Guid.NewGuid() }, ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "contributionVersionChanged", ct);
            var versions = (await http.GetFromJsonAsync<JsonElement>(path, ct)).GetProperty("periods");
            Assert.Equal(2, versions.GetArrayLength());
            Assert.Equal(59.58m, Amount(versions[1].GetProperty("balance"), "pensionFirst"));
            var posd = await http.GetFromJsonAsync<JsonElement>("/api/tax/flat-rate/2026", ct);
            Assert.Equal(JsonValueKind.Null, posd.GetProperty("advancePayments").ValueKind);

            await using var currentDb = new CroLedgerDb(new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options);
            var downgrade = await Assert.ThrowsAsync<PostgresException>(() =>
                currentDb.GetService<IMigrator>().MigrateAsync("20261212131239_FlatRateAdvanceLedger", ct));
            Assert.Contains("Trade profile history requires the current schema", downgrade.MessageText);
        }
        finally
        {
            Directory.Delete(statePath, recursive: true);
        }
    }

    private static object SyntheticPeriod(string from = "2026-01-01", string to = "2026-12-31",
        string regime = "flatRate", string insurance = "mainActivity") => new
    {
        from, to, regime, state = "active", insurance, joint = false, vatStatus = "outsideRegister",
        vatIdentifier = (string?)null, relief = "none", activities = "Software", units = "Office", residence = "Zagreb",
        evidence = "Synthetic RPO"
    };

    [Fact]
    public async Task TradeProfileRoutesDifferentPeriodsAndCalculates2027WithoutLegacyExport()
    {
        const string password = "Synthetic trade administrator password";
        const string path = "/api/tax/profile";
        const string tax = "/api/tax/flat-rate/2027";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var statePath = Directory.CreateTempSubdirectory("croledger-profile-").FullName;
        try
        {
            await using var app = new DemoApi(postgres.GetConnectionString(), statePath,
                new TestClock(new(2027, 1, 17, 12, 0, 0, TimeSpan.Zero)));
            using var http = app.CreateClient();
            await using (var scope = app.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<BusinessDirectory>()
                    .SetInitialAdminHash(new PasswordHasher<string>().HashPassword("admin", password), ct);
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            object Profile(int version, object[] periods, object? prior2026 = null) =>
                new { id = Guid.NewGuid(), expectedVersion = version, timeline = new { periods, prior2026 }, reviewed = true };
            var p = SyntheticPeriod();
            using var overlapping = await Post(http, path, Profile(0, [p, SyntheticPeriod("2026-12-31","2027-12-31")]), ct);
            await CheckProblem(overlapping, HttpStatusCode.Conflict, "tradeOverlap", ct);
            var first = Profile(0, [p, SyntheticPeriod("2027-01-01", "2027-12-31", "income")]);
            var saved = await Task.WhenAll(PostForJson(http, path, first, ct), PostForJson(http, path, first, ct));
            Assert.All(saved, r => Assert.Equal(1, r.GetInt32()));
            var facts = new { from = "2027-01-01", to = "2027-12-31", cashEur = "0", nonCashEur = "55000",
                paidTaxEur = "0", relief = "none", kprEvidence = "KPR", paymentEvidence = "PKK", confirmed = true };
            using var blocked = await Post(http, tax + "/preview", facts, ct);
            await CheckProblem(blocked, HttpStatusCode.Conflict, "tradeAnnual", ct);
            var calendar = await http.GetFromJsonAsync<JsonElement>("/api/tax/calendar/2027", ct);
            Assert.Empty(calendar.GetProperty("entries").EnumerateArray());
            using var stale = await Post(http, path, Profile(0, [p]), ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "tradeConflict", ct);
            var prior = new { source = "external", receiptsEur = "50000.01", evidence = "Synthetic filing" };
            await PostForJson(http, path, Profile(1, [p, SyntheticPeriod("2027-01-01", "2027-02-14"),
                SyntheticPeriod("2027-02-15", "2027-12-31", insurance: "otherActivity")], prior), ct);
            var preview = await PostForJson(http, tax + "/preview", facts, ct);
            Assert.False(preview.GetProperty("canSave").GetBoolean());
            Assert.Equal(3240m, Amount(preview.GetProperty("amounts"), "taxEur"));
            var filer = new
            {
                firstName = "Iva", lastName = "Primjer", town = "Zagreb", street = "Primjerna ulica",
                houseNumber = "1", activityName = "Testiranje", activityCode = "6201", activityAddress = "Primjerna ulica 1"
            };
            using var save = await Post(http, tax + "/reports", new { id = Guid.NewGuid(), facts, filer }, ct);
            await CheckProblem(save, HttpStatusCode.Conflict, "tradeEstimateOnly", ct);
            var afterSave = await http.GetFromJsonAsync<JsonElement>(tax, ct);
            Assert.Empty(afterSave.GetProperty("reports").EnumerateArray());

            var plan = await http.GetFromJsonAsync<JsonElement>("/api/tax/contributions/2027", ct);
            Assert.Equal(1083m, Amount(plan, "fullMonthBasisEur"));
            var expected = plan.GetProperty("expected");
            Assert.Equal(3, expected.GetArrayLength());
            Assert.Equal(541.5m, Amount(expected[1], "basisEur"));
            Assert.Equal(JsonValueKind.Null, expected[2].GetProperty("month").ValueKind);

            object[] fullYear = [p, SyntheticPeriod("2027-01-01", "2027-12-31")];
            await PostForJson(http, path, Profile(2, fullYear, prior with { receiptsEur = "50000.00" }), ct);
            plan = await http.GetFromJsonAsync<JsonElement>("/api/tax/contributions/2027", ct);
            Assert.Equal("external", plan.GetProperty("basis").GetProperty("source").GetString());
            Assert.Equal(974.70m, Amount(plan, "fullMonthBasisEur"));
            Assert.Empty(plan.GetProperty("periods").EnumerateArray());

            var noForm = new { source = "notRetrieved", receiptsEur = (string?)null, evidence = "Synthetic assessment" };
            using var unsupported = await Post(http, path, Profile(3, fullYear, noForm with { evidence = " " }), ct);
            await CheckProblem(unsupported, HttpStatusCode.BadRequest, "tradePriorInvalid", ct);
            await PostForJson(http, path, Profile(3, fullYear, noForm), ct);
            plan = await http.GetFromJsonAsync<JsonElement>("/api/tax/contributions/2027", ct);
            Assert.Equal("notRetrieved", plan.GetProperty("basis").GetProperty("source").GetString());
            Assert.Equal(866.4m, Amount(plan, "fullMonthBasisEur"));
            Assert.Equal(4, (await http.GetFromJsonAsync<JsonElement>(path, ct)).GetArrayLength());
        }
        finally
        {
            Directory.Delete(statePath, recursive: true);
        }
    }

    private static async Task CheckGbpDocumentArchive(IServiceProvider services, string password, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<BusinessDirectory>();
        var invoices = scope.ServiceProvider.GetRequiredService<InvoicingService>();
        var hash = new PasswordHasher<string>().HashPassword("admin", password);
        await directory.SetInitialAdminHash(hash, ct);
        var taxpayer = await directory.UpdateTaxpayer(new("Synthetic Studio", "Primjerna ulica 1, Zagreb", "11000000004",
            VatStatus.OutsideRegister, "studio@example.invalid", "", "", "GBP", 1, "GBP", "en", 30,
            GbpBank: new("Synthetic Studio", "00-00-00", "00001234")), ct);
        var customer = await directory.SaveCustomer(null, new("Fictitious London Ltd", "Example House, London", "GB", "GB",
            CustomerKind.Business, "SYNTHETIC", null, "GBP", "en", 30), ct);
        var date = new DateOnly(2026, 12, 12);
        var draft = await invoices.Create(new(customer.Id, "GBP", "en", date, 30, CroatianVatScope.OutsideScope, "GB",
            "Synthetic B2B classification", [new("Software services", "hour", 1m, 600m, 0m)],
            true, CrossBorderVatTreatment.NonEuReverseCharge, new(1.175m, date, "Synthetic rate"), GbpPaymentRoute: GbpPaymentRoute.Local), ct);
        Assert.Equal("2026-GBP-000001", draft.ProposedNumber);
        var preview = await invoices.PreviewNumber("gbp", 1, ct);
        Assert.Equal(draft.ProposedNumber, preview.Next);
        Assert.Null(preview.Previous);
        Assert.False(preview.Taken);
        Assert.Equal("2026-GBP-000024", (await invoices.PreviewNumber("GBP", 24, ct)).Next);
        await Assert.ThrowsAsync<RuleViolation>(() => invoices.PreviewNumber("GBP", 0, ct));
        var stale = await Assert.ThrowsAsync<RuleViolation>(() => invoices.Issue(draft.Summary.Id,
            new(draft.Version, "2026-GBP-000002"), "admin", ct));
        Assert.Equal("invoiceNumberChanged", stale.Code);
        var issue = new IssueInvoice(draft.Version, draft.ProposedNumber);
        var issued = await invoices.Issue(draft.Summary.Id, issue, "admin", ct);
        Assert.Equal(draft.ProposedNumber, issued.Summary.Number);
        var continued = await invoices.PreviewNumber("GBP", 24, ct);
        Assert.Equal(issued.Summary.Number, continued.Previous);
        Assert.Equal("2026-GBP-000002", continued.Next);
        Assert.Null(issued.ProposedNumber);
        Assert.Equal(issued.DocumentSha256, (await invoices.Issue(draft.Summary.Id, issue, "admin", ct)).DocumentSha256);
        var before = await invoices.GetPdf(issued.Summary.Id, ct);
        await directory.UpdateTaxpayer(taxpayer with { GbpBank = taxpayer.GbpBank! with { AccountNumber = "00005678" } }, ct);
        var after = await invoices.GetPdf(issued.Summary.Id, ct);
        Assert.Equal(before.Content, after.Content);
        Assert.Equal(issued.DocumentSha256, Convert.ToHexStringLower(SHA256.HashData(after.Content)));

        var command = new InvoicingService.Continuation(2026, "INV", "23-1-1", "24-1-1", true);
        await Assert.ThrowsAsync<RuleViolation>(() => invoices.ContinueSeries(command with { Series = "GBP" }, ct));
        await directory.UpdateTaxpayer(taxpayer with { Series = "INV" }, ct);
        await Assert.ThrowsAsync<RuleViolation>(() => invoices.ContinueSeries(command with { Year = 2025 }, ct));
        await Assert.ThrowsAsync<RuleViolation>(() => invoices.ContinueSeries(command with { Confirmed = false }, ct));
        await Assert.ThrowsAsync<RuleViolation>(() => invoices.ContinueSeries(command with { ExpectedNext = "25-1-1" }, ct));
        Assert.Equal("24-1-1", (await invoices.ContinueSeries(command, ct)).Next);
        await Assert.ThrowsAsync<RuleViolation>(() => invoices.ContinueSeries(command, ct));
        var manual = await invoices.Create(draft.Draft!, ct);
        Assert.Equal("24-1-1", manual.ProposedNumber);
        var actual = await invoices.Issue(manual.Summary.Id, new(manual.Version, "24-1-1"), "admin", ct);
        Assert.Equal("24-1-1", actual.Summary.Number);
        Assert.Equal("25-1-1", (await invoices.PreviewNumber("INV", 1, ct)).Next);
        await directory.UpdateTaxpayer(taxpayer, ct);
    }

    [Fact]
    public async Task TaxCalendarDistinguishesConfirmedDeadlinesPkkAndArchivedFilings()
    {
        const string password = "Synthetic tax calendar administrator password";
        const string path = "/api/tax/calendar/2026";
        const string tax = "/api/tax/flat-rate/2026";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var connection = postgres.GetConnectionString();
        await using (var prior = new CroLedgerDb(new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options))
            await prior.GetService<IMigrator>().MigrateAsync("20261212173116_FlatRateContributionLedger", ct);

        var clock = new TestClock(new(2027, 1, 4, 22, 59, 0, TimeSpan.Zero));
        var statePath = Directory.CreateTempSubdirectory("croledger-tax-calendar-").FullName;
        try
        {
            await using var app = new DemoApi(connection, statePath, clock);
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            using var unauthenticated = await http.GetAsync(path, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var adminHash = new PasswordHasher<string>().HashPassword("admin", password);
                await scope.ServiceProvider.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(adminHash, ct);
            }
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

            var initial = await http.GetFromJsonAsync<JsonElement>(path, ct);
            var unconfirmed = CalendarRow(initial, "posdFiling");
            Assert.Equal("toConfirm", unconfirmed.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, unconfirmed.GetProperty("dueOn").ValueKind);
            var provisional = CalendarRow(initial, "advance", 4);
            Assert.Equal("planned", provisional.GetProperty("status").GetString());
            Assert.Equal("2026-12-31", provisional.GetProperty("dueOn").GetString());

            var legacy = await http.GetFromJsonAsync<JsonElement>("/api/tax/calendar/2025", ct);
            Assert.Equal("2026-01-15", CalendarRow(legacy, "posdFiling").GetProperty("dueOn").GetString());
            var nextYear = await http.GetFromJsonAsync<JsonElement>("/api/tax/calendar/2027", ct);
            Assert.False(nextYear.GetProperty("hasPosdWorkflow").GetBoolean());
            Assert.Equal("2028-01-31", CalendarRow(nextYear, "posdFiling").GetProperty("dueOn").GetString());

            var deadline = new { id = Guid.NewGuid(), expectedVersion = 0, dueOn = "2027-01-15", evidence = "Synthetic first notice" };
            using var missingEvidence = await Post(http, path + "/posd-deadline", deadline with { evidence = " " }, ct);
            await CheckProblem(missingEvidence, HttpStatusCode.BadRequest, "calendarDeadlineEvidence", ct);
            var unchanged = await http.GetFromJsonAsync<JsonElement>(path, ct);
            Assert.Empty(unchanged.GetProperty("confirmedDeadlines").EnumerateArray());
            Assert.Equal("toConfirm", CalendarRow(unchanged, "posdFiling").GetProperty("status").GetString());

            var retries = await Task.WhenAll(PostForJson(http, path + "/posd-deadline", deadline, ct),
                PostForJson(http, path + "/posd-deadline", deadline, ct));
            Assert.Equal(retries[0].GetProperty("id").GetGuid(), retries[1].GetProperty("id").GetGuid());
            var amendment = deadline with { id = Guid.NewGuid(), expectedVersion = 1, dueOn = "2027-01-18", evidence = "Synthetic revision" };
            await PostForJson(http, path + "/posd-deadline", amendment, ct);
            using var stale = await Post(http, path + "/posd-deadline", amendment with { id = Guid.NewGuid() }, ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "calendarDeadlineChanged", ct);

            const string advances = tax + "/advances";
            var assessment = new { id = Guid.NewGuid(), expectedVersion = 0, dueOn = "2027-01-04", amountEur = "50.85", evidence = "Synthetic advance decision" };
            await PostForJson(http, advances + "/4/assessment", assessment, ct);
            await PostForJson(http, advances + "/1/assessment", assessment with
            { id = Guid.NewGuid(), dueOn = "2026-03-31", amountEur = "0" }, ct);
            await PostForJson(http, advances + "/4/payments", new
            {
                id = Guid.NewGuid(), paidOn = "2026-12-29", amountEur = "20.85", pkkReference = "CALENDAR-PKK-Q4"
            }, ct);

            const string periods = "/api/tax/contributions/2026/periods";
            var calculation = new { insurance = "mainActivity", month = 12, pension = "firstAndSecond", basisEur = "797.20" };
            var assessed = new { pensionFirst = "119.58", pensionSecond = "39.86", health = "131.54" };
            await PostForJson(http, periods, new
            {
                id = Guid.NewGuid(), expectedVersion = 0, facts = new
                {
                    calculation, assessed, dueOn = "2027-01-15", evidence = "Synthetic contributions",
                    settlement = new { asOf = "2026-12-30", reference = "CALENDAR-PKK-M12", paid = new { pensionFirst = "60", pensionSecond = "40", health = "131.54" } }
                }
            }, ct);
            await PostForJson(http, periods, new
            {
                id = Guid.NewGuid(), expectedVersion = 0, facts = new
                {
                    calculation = calculation with { month = 11 }, assessed, dueOn = "2026-12-15", evidence = "Synthetic unreconciled contributions"
                }
            }, ct);

            var today = await http.GetFromJsonAsync<JsonElement>(path, ct);
            var quarter = CalendarRow(today, "advance", 4);
            Assert.Equal("dueToday", quarter.GetProperty("status").GetString());
            Assert.Equal(20.85m, Amount(quarter, "paidEur"));
            Assert.Equal(30m, Amount(quarter, "outstandingEur"));
            Assert.Equal("settled", CalendarRow(today, "advance", 1).GetProperty("status").GetString());
            var contribution = CalendarRow(today, "monthlyContribution", 12);
            Assert.Equal(59.58m, Amount(contribution, "outstandingEur"));
            Assert.Equal(0m, Amount(contribution.GetProperty("outstandingContributions"), "pensionSecond"));
            Assert.Equal("toReconcile", CalendarRow(today, "monthlyContribution", 11).GetProperty("status").GetString());
            Assert.Equal("2027-01-18", CalendarRow(today, "posdFiling").GetProperty("dueOn").GetString());
            Assert.Equal("2027-01-15", today.GetProperty("confirmedDeadlines")[1].GetProperty("dueOn").GetString());

            clock.Now = new(2027, 1, 4, 23, 1, 0, TimeSpan.Zero);
            var tomorrow = await http.GetFromJsonAsync<JsonElement>(path, ct);
            Assert.Equal("overdue", CalendarRow(tomorrow, "advance", 4).GetProperty("status").GetString());

            var facts = new
            {
                from = "2026-01-01", to = "2026-12-31", cashEur = "0", nonCashEur = "0", paidTaxEur = "20.85",
                relief = "none", kprEvidence = "Synthetic turnover book", paymentEvidence = "Synthetic PKK", confirmed = true
            };
            var filer = new
            {
                firstName = "Iva", lastName = "Primjer", town = "Zagreb", street = "Primjerna ulica", houseNumber = "1",
                activityName = "Testiranje", activityCode = "6201", activityAddress = "Primjerna ulica 1, Zagreb"
            };
            var report = new { id = Guid.NewGuid(), facts, filer };
            await PostForJson(http, tax + "/reports", report, ct);
            var draftOnly = await http.GetFromJsonAsync<JsonElement>(path, ct);
            Assert.DoesNotContain(draftOnly.GetProperty("entries").EnumerateArray(), row => row.GetProperty("kind").GetString() == "posdDifference");
            var filing = new
            {
                filedOn = "2027-01-05", reference = "SYN-FILING-1",
                acknowledgement = new AttachmentInput("receipt.pdf", "%PDF-1.7\nSynthetic calendar acknowledgement"u8.ToArray())
            };
            await PostForJson(http, tax + "/reports/" + report.id + "/filing", filing, ct);
            var filedCalendar = await http.GetFromJsonAsync<JsonElement>(path, ct);
            Assert.Equal("filed", CalendarRow(filedCalendar, "posdFiling").GetProperty("status").GetString());
            var difference = CalendarRow(filedCalendar, "posdDifference");
            Assert.Equal("2027-01-05", difference.GetProperty("dueOn").GetString());
            Assert.Equal("toReconcile", difference.GetProperty("status").GetString());
            Assert.Equal(182.55m, Amount(difference, "assessedEur"));
            Assert.Equal(JsonValueKind.Null, difference.GetProperty("outstandingEur").ValueKind);

            report = report with { id = Guid.NewGuid() };
            await PostForJson(http, tax + "/reports", report, ct);
            await PostForJson(http, tax + "/reports/" + report.id + "/filing", filing with { reference = "SYN-FILING-2" }, ct);
            var multiple = CalendarRow(await http.GetFromJsonAsync<JsonElement>(path, ct), "posdDifference");
            Assert.Equal("reviewFilings", multiple.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, multiple.GetProperty("dueOn").ValueKind);

            await using var currentDb = new CroLedgerDb(new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options);
            var downgrade = await Assert.ThrowsAsync<PostgresException>(() =>
                currentDb.GetService<IMigrator>().MigrateAsync("20261212173116_FlatRateContributionLedger", ct));
            Assert.Contains("PO-SD deadline history requires the current schema", downgrade.MessageText);
        }
        finally
        {
            Directory.Delete(statePath, recursive: true);
        }
    }

    [Fact]
    public async Task AnnualDifferenceUsesPkkPaymentsWithoutChangingFiledReportOrQuarterlyAdvances()
    {
        const string tax = "/api/tax/flat-rate/2026";
        const string settlement = tax + "/settlement";
        const string calendar = "/api/tax/calendar/2026";
        const string priorMigration = "20261212181458_FlatRateTaxCalendar";
        const string password = "Synthetic annual difference administrator password";
        const string advanceReference = "SYN-ADVANCE-001";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var connection = postgres.GetConnectionString();
        var options = new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options;
        var advanceId = Guid.NewGuid();
        await using (var prior = new CroLedgerDb(options))
        {
            await prior.GetService<IMigrator>().MigrateAsync(priorMigration, ct);
            await prior.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "flat_rate_advance_payments"
                    ("Id", "Year", "Quarter", "PaidOn", "AmountEur", "PkkReference", "PkkReferenceKey", "RecordedAt", "RecordedBy")
                VALUES ({advanceId}, 2026, 1, DATE '2026-03-31', 50.85, {advanceReference}, {advanceReference},
                    TIMESTAMPTZ '2026-03-31 10:00:00+00', 'admin')
                """, ct);
        }

        var statePath = Directory.CreateTempSubdirectory("croledger-posd-settlement-").FullName;
        var clock = new TestClock(new(2027, 1, 18, 12, 0, 0, TimeSpan.Zero));
        try
        {
            await using var app = new DemoApi(connection, statePath, clock);
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            using var unauthenticated = await http.GetAsync(settlement, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var hash = new PasswordHasher<string>().HashPassword("admin", password);
                await scope.ServiceProvider.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(hash, ct);
            }
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

            var balances = (await http.GetFromJsonAsync<JsonElement>(tax, ct)).GetProperty("advancePayments");
            Assert.Equal(50.85m, Amount(balances, "amountEur"));
            Assert.Equal(advanceId, Assert.Single(balances.GetProperty("paymentIds").EnumerateArray()).GetGuid());
            var version = balances.GetProperty("version").GetString();
            var report = new
            {
                id = Guid.NewGuid(),
                facts = new
                {
                    from = "2026-01-01", to = "2026-12-31", cashEur = "0", nonCashEur = "0", paidTaxEur = "50.85",
                    relief = "none", kprEvidence = "Synthetic KPR", paymentEvidence = advanceReference,
                    confirmed = true, advancePaymentsVersion = version
                },
                filer = new
                {
                    firstName = "Iva", lastName = "Primjer", town = "Zagreb", street = "Primjerna ulica", houseNumber = "1",
                    activityName = "Testiranje", activityCode = "6201", activityAddress = "Primjerna ulica 1, Zagreb"
                }
            };
            await PostForJson(http, tax + "/reports", report, ct);
            var reportPath = tax + "/reports/" + report.id;
            var paymentPath = settlement + "/" + report.id + "/payments";
            var first = new { id = Guid.NewGuid(), paidOn = "2027-01-15", amountEur = "100", pkkReference = "SYN-ANNUAL-001" };
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>(settlement, ct)).GetProperty("filings").EnumerateArray());
            using var unfiled = await Post(http, paymentPath, first, ct);
            await CheckProblem(unfiled, HttpStatusCode.Conflict, "posdSettlementUnavailable", ct);

            var filing = new
            {
                filedOn = "2027-01-15", reference = "SYN-ANNUAL-FILING",
                acknowledgement = new AttachmentInput("receipt.pdf", "%PDF-1.7\nSynthetic settlement acknowledgement"u8.ToArray())
            };
            await PostForJson(http, reportPath + "/filing", filing, ct);
            var xml = await http.GetByteArrayAsync(reportPath + "/xml", ct);

            async Task<JsonElement> Difference() => CalendarRow(await http.GetFromJsonAsync<JsonElement>(calendar, ct), "posdDifference");

            var before = await Difference();
            Assert.Equal(152.55m, Amount(before, "assessedEur"));
            Assert.Equal("2027-01-15", before.GetProperty("dueOn").GetString());
            Assert.Equal("toReconcile", before.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, before.GetProperty("outstandingEur").ValueKind);

            using var alreadyAnAdvance = await Post(http, paymentPath, first with { pkkReference = " syn-advance-001 " }, ct);
            await CheckProblem(alreadyAnAdvance, HttpStatusCode.Conflict, "advanceDuplicatePkk", ct);
            await Task.WhenAll(PostForJson(http, paymentPath, first, ct), PostForJson(http, paymentPath, first, ct));
            using var duplicate = await Post(http, paymentPath, first with { id = Guid.NewGuid(), pkkReference = "syn-annual-001" }, ct);
            await CheckProblem(duplicate, HttpStatusCode.Conflict, "advanceDuplicatePkk", ct);
            using var wrongRetry = await Post(http, paymentPath, first with { amountEur = "99" }, ct);
            await CheckProblem(wrongRetry, HttpStatusCode.Conflict, "advanceIdConflict", ct);
            using var alreadyAnnual = await Post(http, tax + "/advances/4/payments", first with { id = Guid.NewGuid() }, ct);
            await CheckProblem(alreadyAnnual, HttpStatusCode.Conflict, "advanceDuplicatePkk", ct);

            var partial = await Difference();
            Assert.Equal(52.55m, Amount(partial, "outstandingEur"));
            Assert.Equal("overdue", partial.GetProperty("status").GetString());
            var second = first with { id = Guid.NewGuid(), paidOn = "2027-01-18", amountEur = "52.55", pkkReference = "SYN-ANNUAL-002" };
            await PostForJson(http, paymentPath, second, ct);
            var settled = await Difference();
            Assert.Equal(0m, Amount(settled, "outstandingEur"));
            Assert.Equal("settled", settled.GetProperty("status").GetString());

            var correction = new { id = Guid.NewGuid(), reason = "Synthetic correction of annual payment entry" };
            using var wrongLedger = await Post(http, tax + "/advances/4/payments/" + second.id + "/correct", correction, ct);
            await CheckProblem(wrongLedger, HttpStatusCode.NotFound, "advancePaymentNotFound", ct);
            var correctionPath = paymentPath + "/" + second.id + "/correct";
            await PostForJson(http, correctionPath, correction, ct);
            await PostForJson(http, correctionPath, correction, ct);
            Assert.Equal(52.55m, Amount(await Difference(), "outstandingEur"));
            await PostForJson(http, paymentPath, second with { id = Guid.NewGuid() }, ct);

            var completed = Assert.Single((await http.GetFromJsonAsync<JsonElement>(settlement, ct)).GetProperty("filings").EnumerateArray());
            var entries = completed.GetProperty("payments").EnumerateArray().ToArray();
            Assert.Equal(3, entries.Length);
            Assert.Equal(152.55m, Amount(completed, "paidEur"));
            Assert.Equal(correction.reason, Assert.Single(entries, row => row.GetProperty("id").GetGuid() == second.id)
                .GetProperty("correction").GetProperty("reason").GetString());

            var taxYear = await http.GetFromJsonAsync<JsonElement>(tax, ct);
            Assert.Equal(version, taxYear.GetProperty("advancePayments").GetProperty("version").GetString());
            Assert.Equal(50.85m, Amount(taxYear.GetProperty("advancePayments"), "amountEur"));
            var quarters = await http.GetFromJsonAsync<JsonElement>(tax + "/advances", ct);
            Assert.Equal(50.85m, Amount(quarters, "paidEur"));
            Assert.False(Assert.Single(taxYear.GetProperty("reports").EnumerateArray()).GetProperty("advancePaymentsChanged").GetBoolean());
            Assert.Equal(xml, await http.GetByteArrayAsync(reportPath + "/xml", ct));

            var amendment = report with { id = Guid.NewGuid() };
            await PostForJson(http, tax + "/reports", amendment, ct);
            await PostForJson(http, tax + "/reports/" + amendment.id + "/filing", filing with { reference = "SYN-ANNUAL-AMENDMENT" }, ct);
            using var ambiguous = await Post(http, paymentPath, first with { id = Guid.NewGuid(), pkkReference = "SYN-ANNUAL-003" }, ct);
            await CheckProblem(ambiguous, HttpStatusCode.Conflict, "posdSettlementReviewFilings", ct);
            await PostForJson(http, paymentPath, first, ct);
            var ambiguousCalendar = await Difference();
            Assert.Equal("reviewFilings", ambiguousCalendar.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, ambiguousCalendar.GetProperty("outstandingEur").ValueKind);

            await using var currentDb = new CroLedgerDb(options);
            var downgrade = await Assert.ThrowsAsync<PostgresException>(() => currentDb.GetService<IMigrator>().MigrateAsync(priorMigration, ct));
            Assert.Contains("PO-SD payment history requires the current schema", downgrade.MessageText);
        }
        finally
        {
            Directory.Delete(statePath, recursive: true);
        }
    }

    [Fact]
    public async Task ReconcilesConfirmedPkkCreditRefundAndReallocationWithoutDoubleCounting()
    {
        const string tax = "/api/tax/flat-rate/2026";
        const string calendar = "/api/tax/calendar/2026";
        const string priorMigration = "20261212203608_PosdDifferencePayments";
        const string password = "Synthetic PO-SD credit administrator password";
        const string advanceReference = "CREDIT-SYN-ADVANCE";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var connection = postgres.GetConnectionString();
        var options = new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options;
        var advanceId = Guid.NewGuid();
        await using (var prior = new CroLedgerDb(options))
        {
            await prior.GetService<IMigrator>().MigrateAsync(priorMigration, ct);
            await prior.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "flat_rate_advance_payments"
                    ("Id", "Year", "Quarter", "PaidOn", "AmountEur", "PkkReference", "PkkReferenceKey", "RecordedAt", "RecordedBy")
                VALUES ({advanceId}, 2026, 4, DATE '2026-12-30', 303.40, {advanceReference}, {advanceReference},
                    TIMESTAMPTZ '2026-12-30 10:00:00+00', 'admin')
                """, ct);
        }

        var statePath = Directory.CreateTempSubdirectory("croledger-posd-credit-").FullName;
        var clock = new TestClock(new(2027, 1, 22, 12, 0, 0, TimeSpan.Zero));
        try
        {
            await using var app = new DemoApi(connection, statePath, clock);
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var hash = new PasswordHasher<string>().HashPassword("admin", password);
                await scope.ServiceProvider.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(hash, ct);
            }
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

            var advances = (await http.GetFromJsonAsync<JsonElement>(tax, ct)).GetProperty("advancePayments");
            Assert.Equal(303.40m, Amount(advances, "amountEur"));
            Assert.Equal(advanceId, Assert.Single(advances.GetProperty("paymentIds").EnumerateArray()).GetGuid());
            var version = advances.GetProperty("version").GetString();
            var report = new
            {
                id = Guid.NewGuid(),
                facts = new
                {
                    from = "2026-01-01", to = "2026-12-31", cashEur = "0", nonCashEur = "0", paidTaxEur = "303.40",
                    relief = "none", kprEvidence = "Synthetic KPR", paymentEvidence = advanceReference, confirmed = true,
                    advancePaymentsVersion = version
                },
                filer = new
                {
                    firstName = "Iva", lastName = "Primjer", town = "Zagreb", street = "Primjerna ulica", houseNumber = "1",
                    activityName = "Testiranje", activityCode = "6201", activityAddress = "Primjerna ulica 1, Zagreb"
                }
            };
            const string settlement = tax + "/settlement";
            var reportPath = tax + "/reports/" + report.id;
            var openingPath = settlement + "/" + report.id + "/credit";
            var movementsPath = openingPath + "/movements";
            var opening = new { id = Guid.NewGuid(), expectedVersion = 0, asOf = "2027-01-16", amountEur = "80", evidence = "CREDIT-SYN-PKK" };
            var refund = new
            {
                id = Guid.NewGuid(), kind = "refund", bookedOn = "2027-01-19", amountEur = "30", pkkReference = "CREDIT-SYN-REFUND",
                destination = (string?)null, bankReference = (string?)"CREDIT-SYN-BANK"
            };
            await PostForJson(http, tax + "/reports", report, ct);
            using var unfiled = await Post(http, openingPath, opening, ct);
            await CheckProblem(unfiled, HttpStatusCode.Conflict, "posdCreditUnavailable", ct);
            var filing = new
            {
                filedOn = "2027-01-15", reference = "CREDIT-SYN-FILING",
                acknowledgement = new AttachmentInput("receipt.pdf", "%PDF-1.7\nSynthetic PKK credit filing"u8.ToArray())
            };
            await PostForJson(http, reportPath + "/filing", filing, ct);
            var xml = await http.GetByteArrayAsync(reportPath + "/xml", ct);
            async Task<JsonElement> Settlement() => Assert.Single(
                (await http.GetFromJsonAsync<JsonElement>(settlement, ct)).GetProperty("filings").EnumerateArray());
            async Task<JsonElement> CalendarCredit() =>
                CalendarRow(await http.GetFromJsonAsync<JsonElement>(calendar, ct), "posdCredit");

            var beforeCredit = await Settlement();
            Assert.Equal(100m, Amount(beforeCredit, "overpaidEur"));
            Assert.Equal(JsonValueKind.Null, beforeCredit.GetProperty("credit").ValueKind);
            var pending = await CalendarCredit();
            Assert.Equal("toReconcile", pending.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, pending.GetProperty("dueOn").ValueKind);
            Assert.Equal(JsonValueKind.Null, pending.GetProperty("creditRemainingEur").ValueKind);
            using var unconfirmed = await Post(http, movementsPath, refund, ct);
            await CheckProblem(unconfirmed, HttpStatusCode.Conflict, "posdCreditConfirmFirst", ct);
            await Task.WhenAll(PostForJson(http, openingPath, opening, ct), PostForJson(http, openingPath, opening, ct));
            using var stale = await Post(http, openingPath, opening with { id = Guid.NewGuid() }, ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "posdCreditChanged", ct);
            using var earlier = await Post(http, movementsPath, refund with { bookedOn = "2027-01-15" }, ct);
            await CheckProblem(earlier, HttpStatusCode.Conflict, "posdCreditMovementBeforeOpening", ct);
            using var duplicateAdvance = await Post(http, movementsPath, refund with { pkkReference = " credit-syn-advance " }, ct);
            await CheckProblem(duplicateAdvance, HttpStatusCode.Conflict, "advanceDuplicatePkk", ct);

            await Task.WhenAll(PostForJson(http, movementsPath, refund, ct), PostForJson(http, movementsPath, refund, ct));
            var reallocation = refund with
            {
                id = Guid.NewGuid(), kind = "reallocation", bookedOn = "2027-01-20", amountEur = "20",
                pkkReference = "CREDIT-SYN-REALLOCATION", destination = "Synthetic quarterly liability 2027 Q1", bankReference = null
            };
            using var missingDestination = await Post(http, movementsPath, reallocation with { destination = null }, ct);
            await CheckProblem(missingDestination, HttpStatusCode.BadRequest, "posdCreditDestination", ct);
            using var duplicateMovement = await Post(http, movementsPath, reallocation with { pkkReference = "credit-syn-refund" }, ct);
            await CheckProblem(duplicateMovement, HttpStatusCode.Conflict, "advanceDuplicatePkk", ct);
            await PostForJson(http, movementsPath, reallocation, ct);
            using var wasCredit = await Post(http, tax + "/advances/4/payments",
                new { id = Guid.NewGuid(), paidOn = refund.bookedOn, amountEur = "30", refund.pkkReference }, ct);
            await CheckProblem(wasCredit, HttpStatusCode.Conflict, "advanceDuplicatePkk", ct);

            var balance = (await Settlement()).GetProperty("credit");
            Assert.Equal(30m, Amount(balance, "remainingEur"));
            Assert.Single(balance.GetProperty("confirmations").EnumerateArray());
            Assert.Equal(2, balance.GetProperty("movements").GetArrayLength());
            Assert.Equal(reallocation.destination, Assert.Single(balance.GetProperty("movements").EnumerateArray(),
                row => row.GetProperty("kind").GetString() == "reallocation").GetProperty("destination").GetString());
            var open = await CalendarCredit();
            Assert.Equal(30m, Amount(open, "creditRemainingEur"));
            Assert.Equal("creditAvailable", open.GetProperty("status").GetString());

            using var overspend = await Post(http, movementsPath, refund with
            {
                id = Guid.NewGuid(), amountEur = "30.01", pkkReference = "CREDIT-SYN-EXCESS"
            }, ct);
            await CheckProblem(overspend, HttpStatusCode.Conflict, "posdCreditInsufficient", ct);
            var competing = refund with { id = Guid.NewGuid(), pkkReference = "CREDIT-SYN-COMPETING-1" };
            var other = competing with { id = Guid.NewGuid(), pkkReference = "CREDIT-SYN-COMPETING-2" };
            var responses = await Task.WhenAll(Post(http, movementsPath, competing, ct), Post(http, movementsPath, other, ct));
            using var response1 = responses[0];
            using var response2 = responses[1];
            var winner = Assert.Single(responses, response => response.IsSuccessStatusCode);
            await CheckProblem(Assert.Single(responses, response => !response.IsSuccessStatusCode),
                HttpStatusCode.Conflict, "posdCreditInsufficient", ct);
            Assert.Equal("creditCleared", (await CalendarCredit()).GetProperty("status").GetString());

            var correction = new { id = Guid.NewGuid(), reason = "Synthetic incorrect PKK allocation" };
            var winningId = (await winner.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
            using var wrongLedger = await Post(http, settlement + "/" + report.id + "/payments/" + winningId + "/correct", correction, ct);
            await CheckProblem(wrongLedger, HttpStatusCode.NotFound, "posdSettlementPaymentNotFound", ct);
            var correctionPath = movementsPath + "/" + winningId + "/correct";
            await PostForJson(http, correctionPath, correction, ct);
            await PostForJson(http, correctionPath, correction, ct);
            Assert.Equal(30m, Amount(await CalendarCredit(), "creditRemainingEur"));

            var revision = opening with { id = Guid.NewGuid(), expectedVersion = 1, amountEur = "82", evidence = "CREDIT-SYN-REVIEW" };
            using var invalidOpening = await Post(http, openingPath, revision with { amountEur = "49.99" }, ct);
            await CheckProblem(invalidOpening, HttpStatusCode.Conflict, "posdCreditOpeningConflictsWithMovements", ct);
            using var dateConflict = await Post(http, openingPath, revision with { asOf = "2027-01-20" }, ct);
            await CheckProblem(dateConflict, HttpStatusCode.Conflict, "posdCreditOpeningConflictsWithMovements", ct);
            await PostForJson(http, openingPath, revision, ct);
            balance = (await Settlement()).GetProperty("credit");
            Assert.Equal(32m, Amount(balance, "remainingEur"));
            Assert.Equal(opening.evidence, balance.GetProperty("confirmations")[1].GetProperty("evidence").GetString());
            Assert.Equal(correction.reason, Assert.Single(balance.GetProperty("movements").EnumerateArray(),
                row => row.GetProperty("id").GetGuid() == winningId).GetProperty("correction").GetProperty("reason").GetString());

            var taxYear = await http.GetFromJsonAsync<JsonElement>(tax, ct);
            Assert.Equal(version, taxYear.GetProperty("advancePayments").GetProperty("version").GetString());
            Assert.Equal(303.40m, Amount(taxYear.GetProperty("advancePayments"), "amountEur"));
            Assert.False(Assert.Single(taxYear.GetProperty("reports").EnumerateArray()).GetProperty("advancePaymentsChanged").GetBoolean());
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>("/api/receipts/2026/kpr", ct)).GetProperty("entries").EnumerateArray());
            Assert.Equal(xml, await http.GetByteArrayAsync(reportPath + "/xml", ct));

            var amendment = report with { id = Guid.NewGuid() };
            await PostForJson(http, tax + "/reports", amendment, ct);
            await PostForJson(http, tax + "/reports/" + amendment.id + "/filing", filing with { reference = "CREDIT-SYN-AMEND" }, ct);
            using var ambiguous = await Post(http, movementsPath, competing with
            {
                id = Guid.NewGuid(), pkkReference = "CREDIT-SYN-AMBIGUOUS"
            }, ct);
            await CheckProblem(ambiguous, HttpStatusCode.Conflict, "posdSettlementReviewFilings", ct);
            var review = await http.GetFromJsonAsync<JsonElement>(calendar, ct);
            Assert.Equal("reviewFilings", CalendarRow(review, "posdDifference").GetProperty("status").GetString());
            Assert.DoesNotContain(review.GetProperty("entries").EnumerateArray(), row => row.GetProperty("kind").GetString() == "posdCredit");
            var filedReports = (await http.GetFromJsonAsync<JsonElement>(settlement, ct)).GetProperty("filings");
            Assert.Equal(32m, Amount(Assert.Single(filedReports.EnumerateArray(), row => row.GetProperty("reportId").GetGuid() == report.id)
                .GetProperty("credit"), "remainingEur"));

            await using var currentDb = new CroLedgerDb(options);
            var downgrade = await Assert.ThrowsAsync<PostgresException>(() => currentDb.GetService<IMigrator>().MigrateAsync(priorMigration, ct));
            Assert.Contains("PO-SD credit history requires the current schema", downgrade.MessageText);
        }
        finally
        {
            Directory.Delete(statePath, recursive: true);
        }
    }

    [Fact]
    public async Task UsesTheReviewedPosdFilingUntilAnAdditionalSubmissionRequiresReview()
    {
        const string tax = "/api/tax/flat-rate/2026";
        const string settlement = tax + "/settlement";
        const string reviewPath = settlement + "/filing-review";
        const string calendar = "/api/tax/calendar/2026";
        const string password = "Synthetic filing review administrator password";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var connection = postgres.GetConnectionString();
        var statePath = Directory.CreateTempSubdirectory("croledger-posd-filing-review-").FullName;
        var clock = new TestClock(new(2027, 1, 23, 12, 0, 0, TimeSpan.Zero));
        try
        {
            await using var app = new DemoApi(connection, statePath, clock);
            using var http = app.CreateClient(new() { AllowAutoRedirect = false });
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var hash = new PasswordHasher<string>().HashPassword("admin", password);
                await scope.ServiceProvider.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(hash, ct);
            }
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

            var acknowledgement = "%PDF-1.7\nSynthetic PO-SD filing review evidence"u8.ToArray();
            async Task Save(Guid id, string paidTaxEur) =>
                await PostForJson(http, tax + "/reports", new
                {
                    id,
                    facts = new
                    {
                        from = "2026-01-01", to = "2026-12-31", cashEur = "0", nonCashEur = "0", paidTaxEur, relief = "none",
                        kprEvidence = "Synthetic reviewed KPR", paymentEvidence = "Synthetic quarterly payments", confirmed = true
                    },
                    filer = new
                    {
                        firstName = "Iva", lastName = "Primjer", town = "Zagreb", street = "Primjerna ulica", houseNumber = "1",
                        activityName = "Testiranje", activityCode = "6201", activityAddress = "Primjerna ulica 1, Zagreb"
                    }
                }, ct);

            async Task File(Guid id, string filedOn, string reference) =>
                await PostForJson(http, tax + "/reports/" + id + "/filing", new
                {
                    filedOn, reference, acknowledgement = new AttachmentInput("receipt.pdf", acknowledgement)
                }, ct);

            Task<JsonElement> Year() => http.GetFromJsonAsync<JsonElement>(settlement, ct);
            async Task<JsonElement> Difference() => CalendarRow(await http.GetFromJsonAsync<JsonElement>(calendar, ct), "posdDifference");

            var original = Guid.NewGuid();
            await Save(original, "50.85");
            await File(original, "2027-01-15", "FILING-ORIGINAL");
            var originalXml = await http.GetByteArrayAsync(tax + "/reports/" + original + "/xml", ct);
            Assert.Equal(152.55m, Amount(await Difference(), "assessedEur"));
            var oldPayment = new { id = Guid.NewGuid(), paidOn = "2027-01-16", amountEur = "30", pkkReference = "FILING-OLD-PKK" };
            await PostForJson(http, settlement + "/" + original + "/payments", oldPayment, ct);

            var amendment = Guid.NewGuid();
            await Save(amendment, "100.85");
            await File(amendment, "2027-01-20", "FILING-AMENDMENT");
            var amendmentXml = await http.GetByteArrayAsync(tax + "/reports/" + amendment + "/xml", ct);
            var priorBasis = await http.GetFromJsonAsync<JsonElement>("/api/tax/contributions/2027", ct);
            Assert.Equal("review", priorBasis.GetProperty("basis").GetProperty("source").GetString());
            var payment = oldPayment with { id = Guid.NewGuid(), paidOn = "2027-01-21", amountEur = "40", pkkReference = "FILING-NEW-PKK" };
            var amendmentPayments = settlement + "/" + amendment + "/payments";
            Assert.Equal("reviewFilings", (await Difference()).GetProperty("status").GetString());
            using var ambiguous = await Post(http, amendmentPayments, payment, ct);
            await CheckProblem(ambiguous, HttpStatusCode.Conflict, "posdSettlementReviewFilings", ct);

            var review = new
            {
                id = Guid.NewGuid(), expectedVersion = 0, reportId = amendment, reviewedReportIds = new[] { original, amendment },
                confirmedOn = "2027-01-21", evidence = "Synthetic ePorezna processing reference", dueOn = (string?)null
            };
            using var early = await Post(http, reviewPath, review with { confirmedOn = "2027-01-19" }, ct);
            await CheckProblem(early, HttpStatusCode.BadRequest, "posdFilingReviewDate", ct);
            await Task.WhenAll(PostForJson(http, reviewPath, review, ct),
                PostForJson(http, reviewPath, review with { reviewedReportIds = new[] { amendment, original } }, ct));
            var selected = await Year();
            Assert.Equal(amendment, selected.GetProperty("applicableReportId").GetGuid());
            Assert.Single(selected.GetProperty("filingReviews").EnumerateArray());
            var assessed = await Difference();
            Assert.Equal(102.55m, Amount(assessed, "assessedEur"));
            Assert.Equal(JsonValueKind.Null, assessed.GetProperty("dueOn").ValueKind);
            Assert.Equal(JsonValueKind.Null, assessed.GetProperty("outstandingEur").ValueKind);
            using var inactive = await Post(http, settlement + "/" + original + "/payments", payment, ct);
            await CheckProblem(inactive, HttpStatusCode.Conflict, "posdFilingNotSelected", ct);
            await PostForJson(http, amendmentPayments, payment, ct);
            var unpaid = await Difference();
            Assert.Equal(62.55m, Amount(unpaid, "outstandingEur"));
            Assert.Equal("toConfirm", unpaid.GetProperty("status").GetString());

            var withDue = review with { id = Guid.NewGuid(), expectedVersion = 1, dueOn = "2027-01-15", evidence = "Synthetic PKK deadline" };
            await PostForJson(http, reviewPath, withDue, ct);
            var selectedBasis = await http.GetFromJsonAsync<JsonElement>("/api/tax/contributions/2027", ct);
            Assert.Equal(amendment, selectedBasis.GetProperty("basis").GetProperty("reportId").GetGuid());
            Assert.Equal(866.40m, Amount(selectedBasis, "fullMonthBasisEur"));
            var confirmed = await Difference();
            Assert.Equal("2027-01-15", confirmed.GetProperty("dueOn").GetString());
            Assert.Equal("confirmed", confirmed.GetProperty("dateBasis").GetString());
            Assert.Equal("overdue", confirmed.GetProperty("status").GetString());
            Assert.Equal(62.55m, Amount(confirmed, "outstandingEur"));

            var later = Guid.NewGuid();
            await Save(later, "223.40");
            Assert.Equal(amendment, (await Year()).GetProperty("applicableReportId").GetGuid());
            await File(later, "2027-01-22", "FILING-LATER");
            var needsReview = await Year();
            Assert.Equal(JsonValueKind.Null, needsReview.GetProperty("applicableReportId").ValueKind);
            Assert.Equal(2, needsReview.GetProperty("filingReviews").GetArrayLength());
            Assert.Equal("reviewFilings", (await Difference()).GetProperty("status").GetString());
            using var stale = await Post(http, reviewPath, withDue with { id = Guid.NewGuid(), expectedVersion = 2 }, ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "posdFilingReviewFilingsChanged", ct);

            var newReview = review with
            {
                id = Guid.NewGuid(), expectedVersion = 2, reportId = later, reviewedReportIds = new[] { original, amendment, later },
                confirmedOn = "2027-01-23", evidence = "Synthetic later PKK reconciliation"
            };
            await PostForJson(http, reviewPath, newReview, ct);
            await PostForJson(http, settlement + "/" + later + "/credit", new
            {
                id = Guid.NewGuid(), expectedVersion = 0, asOf = "2027-01-23", amountEur = "20", evidence = newReview.evidence
            }, ct);
            var creditCalendar = await http.GetFromJsonAsync<JsonElement>(calendar, ct);
            Assert.Equal(20m, Amount(CalendarRow(creditCalendar, "posdCredit"), "creditRemainingEur"));
            Assert.DoesNotContain(creditCalendar.GetProperty("entries").EnumerateArray(),
                row => row.GetProperty("kind").GetString() == "posdDifference");

            var filedReports = (await Year()).GetProperty("filings").EnumerateArray().ToArray();
            Assert.Equal(30m, Amount(Assert.Single(filedReports, row => row.GetProperty("reportId").GetGuid() == original), "paidEur"));
            Assert.Equal(40m, Amount(Assert.Single(filedReports, row => row.GetProperty("reportId").GetGuid() == amendment), "paidEur"));
            Assert.Equal(originalXml, await http.GetByteArrayAsync(tax + "/reports/" + original + "/xml", ct));
            Assert.Equal(amendmentXml, await http.GetByteArrayAsync(tax + "/reports/" + amendment + "/xml", ct));
            Assert.Equal(acknowledgement, await http.GetByteArrayAsync(tax + "/reports/" + original + "/filing", ct));

            var options = new DbContextOptionsBuilder<CroLedgerDb>().UseNpgsql(connection).Options;
            await using var currentDb = new CroLedgerDb(options);
            var downgrade = await Assert.ThrowsAsync<PostgresException>(() =>
                currentDb.GetService<IMigrator>().MigrateAsync("20261212232432_PosdCreditSettlement", ct));
            Assert.Contains("PO-SD filing review history requires the current schema", downgrade.MessageText);
        }
        finally
        {
            Directory.Delete(statePath, recursive: true);
        }
    }

    private static JsonElement CalendarRow(JsonElement calendar, string kind, int? period = null) =>
        Assert.Single(calendar.GetProperty("entries").EnumerateArray(), row => row.GetProperty("kind").GetString() == kind &&
            (period is null || row.GetProperty("period").GetInt32() == period));

    private static async Task CheckClosing(HttpClient http, Guid receipt, CancellationToken ct)
    {
        const string path = "/api/tax/close/2026";
        const string tax = "/api/tax/flat-rate/2026";
        var filer = new { firstName = "Iva", lastName = "Primjer", town = "Zagreb", street = "Primjerna ulica",
            houseNumber = "1", activityName = "Razvoj", activityCode = "6201", activityAddress = "Primjerna 1" };
        var facts = new { from = "2026-01-01", to = "2026-12-31", cashEur = "0", nonCashEur = "705",
            paidTaxEur = "0", relief = "none", kprEvidence = "KPR", paymentEvidence = "PKK", confirmed = true };
        var reportId = Guid.NewGuid();
        await PostForJson(http, tax + "/reports", new { id = reportId, facts, filer }, ct);
        var original = await http.GetByteArrayAsync(tax + "/reports/" + reportId + "/xml", ct);
        var filing = new { filedOn = "2027-01-04", reference = "Synthetic portal",
            acknowledgement = new AttachmentInput("receipt.pdf", "%PDF-1.7\nSynthetic acknowledgement"u8.ToArray()) };
        using var submitted = await Post(http, tax + "/reports/" + reportId + "/filing", filing, ct);
        submitted.EnsureSuccessStatusCode();
        var correction = await PostForJson(http, tax + "/reports", new { id = Guid.NewGuid(), facts, filer, correctsId = reportId }, ct);
        Assert.Equal(reportId, correction.GetProperty("correctsId").GetGuid());
        Assert.Equal(original, await http.GetByteArrayAsync(tax + "/reports/" + reportId + "/xml", ct));
        var initial = await http.GetFromJsonAsync<JsonElement>(path, ct);
        var summary = initial.GetProperty("reconciliation");
        Assert.Equal(705m, Amount(summary, "linkedEur") + Amount(summary, "otherNonCashEur"));
        Assert.All(summary.GetProperty("reports").EnumerateArray(), r =>
        {
            Assert.Equal(0m, Amount(r, "nonCashDelta"));
            Assert.Empty(r.GetProperty("onlyReport").EnumerateArray());
            Assert.Empty(r.GetProperty("onlyBook").EnumerateArray());
        });
        var source = initial.GetProperty("source").GetString();
        var bankNotes = initial.GetProperty("issues").EnumerateArray().Where(i => i.GetProperty("code").GetString() == "bankUnmatched")
            .ToDictionary(i => i.GetProperty("item").GetGuid(), _ => "Synthetic non-business transfer");
        Assert.Equal(2, bankNotes.Count);
        var review = new { filer, units = new[] { new { name = "A", address = "A 1" }, new { name = "B", address = "B 2" } },
            assignments = new Dictionary<Guid, int> { [receipt] = 1 }, bankNotes, bankEur = "700", cashEur = "0", pkkEur = "0.01",
            domesticEur = "0", bankEvidence = "Statement", pkkEvidence = "PKK", vatEvidence = "Service register",
            vatChangeOn = (string?)null, reportId, importResult = "pending", checkResult = "pending", portalEvidence = "" };
        var input = new { id = Guid.NewGuid(), version = 0, source, action = "review", review };
        await PostForJson(http, path, input, ct);
        var mismatch = await http.GetFromJsonAsync<JsonElement>(path, ct);
        var issues = mismatch.GetProperty("issues").EnumerateArray().ToDictionary(i => i.GetProperty("code").GetString()!);
        Assert.Equal(-5m, Amount(issues["bankDelta"], "difference"));
        Assert.Equal(0.01m, Amount(issues["pkkDelta"], "difference"));
        using var rejected = await Post(http, path, new { id = Guid.NewGuid(), version = 1, source, action = "close" }, ct);
        await CheckProblem(rejected, HttpStatusCode.Conflict, "reviewStale", ct);
        var corrected = input with { id = Guid.NewGuid(), version = 1, review = review with { bankEur = "705", pkkEur = "0" } };
        await PostForJson(http, path, corrected, ct);
        var command = new { id = Guid.NewGuid(), version = 2, source, action = "close" };
        var retries = await Task.WhenAll(PostForJson(http, path, command, ct), PostForJson(http, path, command, ct));
        Assert.All(retries, value => Assert.Equal(3, value.GetInt32()));
        var archive = await http.GetByteArrayAsync(path + "/archive/3", ct);
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(archive));
        Assert.NotNull(zip.GetEntry("KPR/KPR-2.pdf"));
        Assert.NotNull(zip.GetEntry($"PO-SD/{reportId}.xml"));
        Assert.NotNull(zip.GetEntry($"PO-SD/{reportId}-ack.pdf"));
        Assert.Equal(2, zip.Entries.Count(e => e.FullName.StartsWith("invoices/") && e.Name.EndsWith(".pdf")));
        using var blocked = await Post(http, tax + "/reports", new { id = Guid.NewGuid(), facts, filer }, ct);
        await CheckProblem(blocked, HttpStatusCode.Conflict, "yearLocked", ct);
        var historical = new AttachmentInput("cutover.json", ClifSchema.Example);
        var proposal = await PostForJson(http, "/api/imports/preview", historical, ct);
        var batch = await PostForJson(http, "/api/imports/confirm",
            new ImportConfirmation(historical, proposal.GetProperty("review").GetString()!, true), ct);
        var importPath = "/api/imports/" + batch.GetProperty("batchId").GetGuid();
        var transfer = await http.GetFromJsonAsync<JsonElement>(importPath + "/transfer", ct);
        var identity = transfer.GetProperty("rows")[0].GetProperty("identity").GetString()!;
        using var lockedTransfer = await Post(http, importPath + "/apply",
            new ApplyImport(Guid.NewGuid(), transfer.GetProperty("source").GetString()!, new(2026, 1, 1),
                [new(identity, "Synthetic opening", [])], null, false, true), ct);
        await CheckProblem(lockedTransfer, HttpStatusCode.Conflict, "yearLocked", ct);
        Assert.Equal(archive, await http.GetByteArrayAsync(path + "/archive/3", ct));
        var reopen = new { id = Guid.NewGuid(), version = 3, source, action = "reopen", reason = "" };
        using var empty = await Post(http, path, reopen, ct);
        await CheckProblem(empty, HttpStatusCode.BadRequest, "reopenReason", ct);
        await PostForJson(http, path, reopen with { reason = "Test correction" }, ct);
        await PostForJson(http, path, corrected with { id = Guid.NewGuid(), version = 4 }, ct);
        await PostForJson(http, tax + "/reports", new { id = Guid.NewGuid(), facts, filer }, ct);
        using var stale = await Post(http, path, command with { id = Guid.NewGuid(), version = 5 }, ct);
        await CheckProblem(stale, HttpStatusCode.Conflict, "reviewStale", ct);
        var latest = await http.GetFromJsonAsync<JsonElement>(path, ct);
        var freshSource = latest.GetProperty("source").GetString();
        await PostForJson(http, path, corrected with { id = Guid.NewGuid(), version = 5, source = freshSource }, ct);
        await PostForJson(http, path, command with { id = Guid.NewGuid(), version = 6, source = freshSource }, ct);
        Assert.Equal(archive, await http.GetByteArrayAsync(path + "/archive/3", ct));
    }

    private static async Task CheckTurnoverBook(HttpClient http, Guid invoiceId, Guid originalPaymentId, CancellationToken ct)
    {
        const string standalone = "/api/receipts/standalone";
        const string bookPath = "/api/receipts/2026/kpr";
        var cash = new
        {
            id = Guid.NewGuid(), receivedOn = "2026-12-10", channel = "cash", currency = "EUR", amount = "100",
            documentNumber = "CASH-001", description = "Synthetic cash receipt", reference = "cash-001",
            treatment = "turnover", exclusionReason = (string?)null, euroPerUnit = (string?)null, rateDate = (string?)null,
            rateEvidence = (string?)null
        };
        var firstCash = await PostForJson(http, standalone, cash, ct);
        var repeatedCash = await PostForJson(http, standalone, cash, ct);
        Assert.Equal(firstCash.GetProperty("id").GetGuid(), repeatedCash.GetProperty("id").GetGuid());
        using var duplicate = await Post(http, standalone, cash with { id = Guid.NewGuid() }, ct);
        await CheckProblem(duplicate, HttpStatusCode.Conflict, "kprDuplicateReference", ct);
        using var duplicateBank = await Post(http, standalone, cash with
        {
            id = Guid.NewGuid(), channel = "nonCash", reference = "Synthetic bank reference"
        }, ct);
        await CheckProblem(duplicateBank, HttpStatusCode.Conflict, "kprDuplicateReference", ct);

        var external = cash with
        {
            id = Guid.NewGuid(), channel = "nonCash", receivedOn = "2026-12-09", currency = "USD",
            documentNumber = "EXT-USD", reference = "external-usd", euroPerUnit = "0.9", rateDate = "2026-12-09",
            rateEvidence = "Synthetic USD rate"
        };
        var converted = await PostForJson(http, standalone, external, ct);
        Assert.Equal(90m, Amount(converted, "euroAmount"));
        await PostForJson(http, standalone, cash with
        {
            id = Guid.NewGuid(), reference = "excluded-cash", amount = "12", treatment = "excluded",
            exclusionReason = "Synthetic non-turnover transfer"
        }, ct);

        var bank = new
        {
            id = originalPaymentId, receivedOn = "2026-12-10", amount = "600", euroPerUnit = "1.175", rateDate = "2026-12-10",
            rateEvidence = "Synthetic exchange rate", treatment = "turnover", exclusionReason = (string?)null,
            bankReference = "Synthetic bank reference"
        };
        var invoicePath = "/api/invoices/" + invoiceId;
        using var linkedDuplicate = await Post(http, invoicePath + "/payments", bank with
        {
            id = Guid.NewGuid(), bankReference = "external-usd", amount = "10"
        }, ct);
        await CheckProblem(linkedDuplicate, HttpStatusCode.Conflict, "kprDuplicateReference", ct);

        var initial = await http.GetFromJsonAsync<JsonElement>(bookPath, ct);
        Assert.Equal(100m, Amount(initial, "cashEur"));
        Assert.Equal(795m, Amount(initial, "nonCashEur"));
        Assert.Equal(895m, Amount(initial, "totalEur"));
        Assert.Equal(2, initial.GetProperty("days").GetArrayLength());

        var correction = new { id = Guid.NewGuid(), reference = "COR-BANK", reason = "Synthetic incorrect amount" };
        var bankReversal = invoicePath + "/payments/" + originalPaymentId + "/reverse";
        using var reversed = await Post(http, bankReversal, correction, ct);
        Assert.Equal(HttpStatusCode.NoContent, reversed.StatusCode);
        using var reversalRetry = await Post(http, bankReversal, correction, ct);
        Assert.Equal(HttpStatusCode.NoContent, reversalRetry.StatusCode);
        using var newReversal = await Post(http, bankReversal, correction with { id = Guid.NewGuid() }, ct);
        await CheckProblem(newReversal, HttpStatusCode.Conflict, "kprAlreadyCorrected", ct);
        var invoice = await http.GetFromJsonAsync<JsonElement>(invoicePath, ct);
        Assert.Equal(0m, Amount(invoice.GetProperty("summary"), "paid"));
        var oldPayment = await PostForJson(http, invoicePath + "/payments", bank, ct);
        Assert.Equal("COR-BANK", oldPayment.GetProperty("reversal").GetProperty("reference").GetString());
        var replacement = await PostForJson(http, invoicePath + "/payments", bank with { id = Guid.NewGuid(), amount = "500" }, ct);
        Assert.Equal(587.50m, Amount(replacement, "euroAmount"));

        using var cashReversal = await Post(http, standalone + "/" + cash.id + "/reverse",
            correction with { id = Guid.NewGuid(), reference = "COR-CASH" }, ct);
        Assert.Equal(HttpStatusCode.NoContent, cashReversal.StatusCode);
        await PostForJson(http, standalone, cash with { id = Guid.NewGuid(), amount = "65" }, ct);

        var updated = await http.GetFromJsonAsync<JsonElement>(bookPath, ct);
        Assert.Equal(65m, Amount(updated, "cashEur"));
        Assert.Equal(677.50m, Amount(updated, "nonCashEur"));
        Assert.Equal(742.50m, Amount(updated, "totalEur"));
        Assert.Equal(6, updated.GetProperty("entries").GetArrayLength());
        var laterYear = await http.GetFromJsonAsync<JsonElement>("/api/receipts/2027/kpr", ct);
        Assert.Empty(laterYear.GetProperty("entries").EnumerateArray());
        var annual = await http.GetFromJsonAsync<JsonElement>("/api/receipts/2026", ct);
        Assert.Equal(742.50m, Amount(annual, "recordedTurnoverEur"));

        var csv = await http.GetStringAsync(bookPath + "/export", ct);
        Assert.StartsWith("redni_broj,datum,temeljnica,opis,gotovina_i_cekovi_eur,bezgotovinski_eur,ukupno_eur", csv);
        Assert.Contains(",\"0\",\"-705.00\",\"-705.00\",", csv);
        Assert.Contains(",\"-100.00\",\"0\",\"-100.00\",", csv);
        Assert.Contains(originalPaymentId.ToString(), csv);
        Assert.Contains("COR-CASH", csv);
        Assert.DoesNotContain("excluded-cash", csv);
    }

    private static async Task<JsonElement> PostForJson(HttpClient http, string path, object payload, CancellationToken ct)
    {
        using var response = await Post(http, path, payload, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private static decimal Amount(JsonElement value, string property) =>
        decimal.Parse(value.GetProperty(property).GetString()!, System.Globalization.CultureInfo.InvariantCulture);

    private static string Value(XElement root, string name) => Assert.Single(root.Descendants(root.Name.Namespace + name)).Value;

    private static async Task<HttpResponseMessage> Post(HttpClient client, string path, object payload, CancellationToken ct)
    {
        var session = await client.GetFromJsonAsync<JsonElement>("/api/session", ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
        request.Headers.Add("X-CroLedger-CSRF", session.GetProperty("csrf").GetString());
        return await client.SendAsync(request, ct);
    }

    private static async Task CheckProblem(HttpResponseMessage response, HttpStatusCode status, string code, CancellationToken ct)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(code, problem.GetProperty("code").GetString());
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class DemoApi(string connection, string statePath, TimeProvider clock, string mode = "Demo") : WebApplicationFactory<Program>
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CroLedger:Mode"] = mode, ["CroLedger:StatePath"] = statePath, ["ConnectionStrings:CroLedger"] = connection
            }));
            return base.CreateHost(builder);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton(clock)));
    }
}
