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
    public async Task TradeLimitsUseEffectiveReceiptsAndIndependentReviewedSupplies()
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

            var first = new { id = Guid.NewGuid(), receivedOn = "2026-09-10", channel = "nonCash", currency = "EUR",
                amount = "59800.00", documentNumber = "1", description = "Services", reference = "EU-1", treatment = "turnover" };
            await PostForJson(http, entry, first, ct);
            var near = await Read();
            Assert.Equal("near", near.GetProperty("receipts").GetProperty("status").GetString());
            var gbp = new { id = Guid.NewGuid(), receivedOn = "2026-10-14", channel = "nonCash", currency = "GBP",
                amount = "250", euroPerUnit = "1.20", rateEvidence = "Synthetic", rateDate = "2026-10-14",
                documentNumber = "2", description = "UK services", reference = "GB-1", treatment = "turnover" };
            await PostForJson(http, entry, gbp, ct);
            await PostForJson(http, entry, gbp, ct);
            await PostForJson(http, entry, new { id = Guid.NewGuid(), receivedOn = first.receivedOn, channel = "nonCash",
                currency = "EUR", amount = "500", documentNumber = "X", description = "Transfer", reference = "X",
                treatment = "excluded", exclusionReason = "Own transfer" }, ct);
            var crossed = await Read();
            Assert.Equal("flat", crossed.GetProperty("scope").GetString());
            Assert.Equal("2026-10-14", crossed.GetProperty("receipts").GetProperty("exceededOn").GetString());
            Assert.Equal(100m, Amount(crossed.GetProperty("receipts"), "excessEur"));
            Assert.Equal(gbp.id, Assert.Single(crossed.GetProperty("crossingDay").EnumerateArray()).GetProperty("id").GetGuid());
            Assert.Equal(0m, Amount(crossed.GetProperty("vat"), "totalEur"));
            var backdated = first with { id = Guid.NewGuid(), reference = "late", receivedOn = "2026-09-11", amount = "201.00" };
            await PostForJson(http, entry, backdated, ct);
            Assert.Equal("2026-09-11", (await Read()).GetProperty("receipts").GetProperty("exceededOn").GetString());
            foreach (var id in new[] { backdated.id, gbp.id })
            {
                using var reversed = await Post(http, entry + "/" + id + "/reverse",
                    new { id = Guid.NewGuid(), reference = "REVERSE-" + id, reason = "Synthetic correction" }, ct);
                Assert.Equal(HttpStatusCode.NoContent, reversed.StatusCode);
            }
            Assert.Equal("near", (await Read()).GetProperty("receipts").GetProperty("status").GetString());

            var line = new { number = "INV1", source = "manual-INV1", date = "2026-11-03",
                treatment = "include", amountEur = "60000.01", note = "" };
            var review = new { id = Guid.NewGuid(), expectedVersion = 0, source = crossed.GetProperty("source").GetString(),
                through = "2026-12-18", evidence = "Synthetic supply register", lines = new[] { line }, reviewed = true };
            using var duplicate = await Post(http, path + "/supplies", review with { lines = new[] { line, line } }, ct);
            await CheckProblem(duplicate, HttpStatusCode.BadRequest, "monitorInvalid", ct);
            await PostForJson(http, path + "/supplies", review, ct);
            await PostForJson(http, path + "/supplies", review, ct);
            using var stale = await Post(http, path + "/supplies", review with { id = Guid.NewGuid() }, ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "monitorStale", ct);
            var vat = await Read();
            Assert.True(vat.GetProperty("complete").GetBoolean());
            Assert.Equal("2026-11-03", vat.GetProperty("vat").GetProperty("exceededOn").GetString());
            Assert.Equal(59800m, Amount(vat.GetProperty("receipts"), "totalEur"));
            Assert.Equal(1, vat.GetProperty("version").GetInt32());
            await CheckTradeSale(http, "/api/trade/fiscalisation", ct);
            var revised = await Read();
            Assert.False(revised.GetProperty("complete").GetBoolean());
            Assert.Equal(2, revised.GetProperty("lines").EnumerateArray().Count(l => l.GetProperty("treatment").GetString() == "pending"));
            Assert.Equal(60000.01m, Amount(revised.GetProperty("vat"), "totalEur"));
            Assert.Equal(60010.51m, Amount(revised, "provisionalEur"));
            var newReview = review with { id = Guid.NewGuid(), expectedVersion = 1 };
            using var changed = await Post(http, path + "/supplies", newReview, ct);
            await CheckProblem(changed, HttpStatusCode.Conflict, "monitorStale", ct);
            var source = revised.GetProperty("source").GetString();
            using var omitted = await Post(http, path + "/supplies", newReview with { source = source }, ct);
            await CheckProblem(omitted, HttpStatusCode.BadRequest, "monitorInvalid", ct);
            var confirmed = revised.GetProperty("lines").EnumerateArray()
                .Select(l => new { source = l.GetProperty("source").GetString(), number = l.GetProperty("number").GetString(),
                    date = l.GetProperty("date").GetString(), amountEur = l.GetProperty("amountEur").GetString(),
                    treatment = Amount(l, "amountEur") < 0 ? "adjustment" : "include", note = "Synthetic evidence" }).ToArray();
            await PostForJson(http, path + "/supplies", new { id = Guid.NewGuid(), expectedVersion = 1, source,
                review.through, review.evidence, lines = confirmed, reviewed = true }, ct);
            Assert.True((await Read()).GetProperty("complete").GetBoolean());
            clock.Now = clock.Now.AddMinutes(2);
            Assert.False((await Read()).GetProperty("complete").GetBoolean());
        }
        finally { Directory.Delete(statePath, recursive: true); }
    }
}
