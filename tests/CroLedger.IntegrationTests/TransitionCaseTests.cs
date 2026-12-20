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
    public async Task TransitionCaseTracksSeparateDatedFilingsAndKeepsCorrections()
    {
        const string path = "/api/tax/limits/2026";
        const string entry = "/api/receipts/standalone";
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
            using var denied = await http.GetAsync(path, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            Task<JsonElement> Read() => http.GetFromJsonAsync<JsonElement>(path, ct);
            var baseline = await Read();
            Assert.False(baseline.GetProperty("complete").GetBoolean());
            Assert.Equal(0m, Amount(baseline.GetProperty("receipts"), "totalEur"));
            await PostForJson(http, "/api/tax/profile", new { id = Guid.NewGuid(), expectedVersion = 0,
                timeline = new { periods = new[] { SyntheticPeriod() }, prior2026 = (object?)null }, reviewed = true }, ct);

            const string changes = path + "/transition";
            async Task<JsonElement> Case() => (await Read()).GetProperty("transition");
            static JsonElement TaskRow(JsonElement c, string key) =>
                Assert.Single(c.GetProperty("tasks").EnumerateArray(), r => r.GetProperty("key").GetString() == key);
            static object Command(JsonElement c, string task, string action, string? due = null, string on = "2026-12-18") =>
                new { id = Guid.NewGuid(), expectedVersion = c.GetProperty("version").GetInt32(),
                    source = c.GetProperty("source").GetString(), task, action, on, confirmedDue = due,
                    evidence = action == "acknowledge" ? "" : "Synthetic " + action };
            var initial = await Case();
            Assert.Empty(initial.GetProperty("tasks").EnumerateArray());
            var payment = new { id = Guid.NewGuid(), receivedOn = "2026-10-14", channel = "nonCash", currency = "GBP",
                amount = "50001", euroPerUnit = "1.20", rateEvidence = "Synthetic", rateDate = "2026-10-14",
                documentNumber = "UK-1", description = "Software", reference = "TEST1", treatment = "turnover" };
            await PostForJson(http, entry, payment, ct);
            await PostForJson(http, entry, payment, ct);
            var alert = await Case();
            Assert.Equal(1, alert.GetProperty("version").GetInt32());
            Assert.Equal("late", TaskRow(alert, "rpo").GetProperty("timing").GetString());
            Assert.Equal("2026-11-01", alert.GetProperty("facts").GetProperty("schedule").GetProperty("booksFrom").GetString());
            Assert.Equal(1.2m, Amount(alert.GetProperty("facts").GetProperty("receipts"), "excessEur"));
            var ack = Command(alert, "case", "acknowledge");
            await Task.WhenAll(PostForJson(http, changes, ack, ct), PostForJson(http, changes, ack, ct));
            Assert.True((await Case()).GetProperty("acknowledged").GetBoolean());
            Assert.Equal("late", TaskRow(await Case(), "rpo").GetProperty("timing").GetString());
            using var stale = await Post(http, changes, Command(alert, "rpo", "review", "2026-10-22"), ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "caseStale", ct);
            using var jump = await Post(http, changes, Command(await Case(), "rpo", "decide", "2026-10-22"), ct);
            await CheckProblem(jump, HttpStatusCode.BadRequest, "caseInvalid", ct);
            foreach (var action in new[] { "review", "file", "receive", "decide" })
            {
                await PostForJson(http, changes, Command(await Case(), "rpo", action, "2026-10-22"), ct);
                Assert.Equal(action, TaskRow(await Case(), "rpo").GetProperty("stage").GetString());
            }
            // A December VAT registration cannot change an October receipt-based decision.
            await PostForJson(http, changes, Command(await Case(), "case", "register", on: "2026-12-01"), ct);
            var retained = TaskRow(await Case(), "rpo");
            Assert.Equal("decide", retained.GetProperty("stage").GetString());
            Assert.Equal("2026-10-22", retained.GetProperty("confirmedDue").GetString());
            Assert.False(retained.GetProperty("correction").GetBoolean());
            await PostForJson(http, changes, Command(await Case(), "case", "remove"), ct);
            Assert.Equal("decide", TaskRow(await Case(), "rpo").GetProperty("stage").GetString());
            using var reversed = await Post(http, entry + "/" + payment.id + "/reverse",
                new { id = Guid.NewGuid(), reference = "TEST-REV", reason = "Synthetic reversal" }, ct);
            Assert.Equal(HttpStatusCode.NoContent, reversed.StatusCode);
            var corrected = await Case();
            Assert.True(TaskRow(corrected, "rpo").GetProperty("correction").GetBoolean());
            Assert.Equal(9, corrected.GetProperty("history").GetArrayLength());
            await PostForJson(http, changes, Command(corrected, "rpo", "resolve"), ct);
            Assert.Empty((await Case()).GetProperty("tasks").EnumerateArray());
            await PostForJson(http, changes, Command(await Case(), "case", "register", on: "2026-12-18"), ct);
            var registered = await Case();
            Assert.Equal("2026-12-28", TaskRow(registered, "rpo").GetProperty("dates").GetProperty("proposedDue").GetString());
            Assert.Single(registered.GetProperty("tasks").EnumerateArray());
            await PostForJson(http, changes, Command(registered, "case", "remove"), ct);
            var line = new { number = "INV1", source = "manual-INV1", date = "2026-11-03",
                treatment = "include", amountEur = "60000.01", note = "" };
            await PostForJson(http, path + "/supplies", new { id = Guid.NewGuid(), expectedVersion = 0,
                source = (await Read()).GetProperty("source").GetString(), through = "2026-12-18",
                evidence = "Synthetic", reviewed = true, lines = new[] { line } }, ct);
            var dual = await Case();
            Assert.Equal("2026-11-03", TaskRow(dual, "ppdv").GetProperty("dates").GetProperty("trigger").GetString());
            Assert.Equal("2026-11-04", TaskRow(dual, "rpo").GetProperty("dates").GetProperty("trigger").GetString());
            await PostForJson(http, changes, Command(dual, "ppdv", "review", "2026-11-11"), ct);
            Assert.Equal("open", TaskRow(await Case(), "rpo").GetProperty("stage").GetString());
            await PostForJson(http, changes, Command(await Case(), "ppdv", "amend"), ct);
            Assert.Equal("open", TaskRow(await Case(), "ppdv").GetProperty("stage").GetString());
            await PostForJson(http, changes, Command(await Case(), "rpo", "review", "2026-11-12"), ct);
            await PostForJson(http, changes, Command(await Case(), "rpo", "file", "2026-11-12"), ct);
            await PostForJson(http, changes, Command(await Case(), "case", "register", on: "2026-09-10"), ct);
            var earlier = TaskRow(await Case(), "rpo");
            Assert.True(earlier.GetProperty("correction").GetBoolean());
            Assert.Equal("2026-09-10", earlier.GetProperty("dates").GetProperty("trigger").GetString());
            Assert.Equal(JsonValueKind.Null, earlier.GetProperty("confirmedDue").ValueKind);
            var historical = (await Case()).GetProperty("history").EnumerateArray().Single(r =>
                r.GetProperty("action").GetString() == "decide");
            Assert.Equal("2026-11-01", historical.GetProperty("facts").GetProperty("schedule").GetProperty("booksFrom").GetString());
        }
        finally { Directory.Delete(statePath, recursive: true); }
    }
}
