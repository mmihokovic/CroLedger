using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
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
    public async Task RevolutArchivesReconcileAndPreserveOverlappingEvidence()
    {
        const string path = "/api/receipts/revolut";
        const string password = "Synthetic statement administrator password";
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
            using var denied = await http.GetAsync(path + "/archive?page=1", ct);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
            using var login = await Post(http, "/api/session/login", new { password }, ct);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            var before = await http.GetStringAsync("/api/receipts/2026/kpr", ct);
            Task<JsonElement> Preview(RevolutFileInput input) => PostForJson(http, path + "/preview", input, ct);
            async Task<Guid> Confirm(RevolutFileInput input, JsonElement preview) =>
                (await PostForJson(http, path + "/confirm", new ConfirmStatement(input,
                    preview.GetProperty("review").GetString()!, true), ct)).GetGuid();
            var pdf = new RevolutFileInput(new("statement.pdf", SyntheticStatement()), "Main");
            var first = await Preview(pdf);
            Assert.Equal(3, first.GetProperty("added").GetInt32());
            Assert.Equal(2, first.GetProperty("balances").GetArrayLength());
            var invalid = pdf with { File = new("bad.pdf", SyntheticStatement(true)) };
            using var broken = await Post(http, path + "/preview", invalid, ct);
            await CheckProblem(broken, HttpStatusCode.BadRequest, "statementBalance", ct);
            using var unconfirmed = await Post(http, path + "/confirm", new ConfirmStatement(pdf, "", false), ct);
            await CheckProblem(unconfirmed, HttpStatusCode.BadRequest, "statementConfirm", ct);
            var id = await Confirm(pdf, first);
            Assert.Equal(id, await Confirm(pdf, first));
            Assert.Equal(pdf.File.Content, await http.GetByteArrayAsync($"{path}/archive/{id}/original", ct));
            using var renamed = await Post(http, path + "/preview", pdf with { Account = "Other" }, ct);
            await CheckProblem(renamed, HttpStatusCode.Conflict, "statementAccountConflict", ct);
            var repeat = await Preview(pdf);
            Assert.Equal(3, repeat.GetProperty("duplicates").GetInt32());
            var overlapping = pdf with { File = new("more.pdf", SyntheticStatement(extended: true)) };
            var more = await Preview(overlapping);
            Assert.Equal(1, more.GetProperty("added").GetInt32());
            Assert.Equal(3, more.GetProperty("duplicates").GetInt32());
            await Confirm(overlapping, more);
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>(path + "/2026", ct)).EnumerateArray());
            var close = await http.GetFromJsonAsync<JsonElement>("/api/tax/close/2026", ct);
            Assert.Equal(2, close.GetProperty("issues").EnumerateArray().Count(i => i.GetProperty("code").ValueEquals("bankUnmatched")));
            Assert.Equal(0m, Amount(close.GetProperty("reconciliation"), "linkedEur"));
            var credits = (await http.GetFromJsonAsync<JsonElement>(path + "/pdf/2026", ct)).EnumerateArray().ToArray();
            Assert.Equal(2, credits.Length);
            var promote = new { identity = credits[0].GetProperty("identity").GetString(), receivedOn = "2026-01-03", confirmed = true };
            using var invalidDate = await Post(http, path + "/pdf", promote with { receivedOn = "2026-01-04" }, ct);
            await CheckProblem(invalidDate, HttpStatusCode.BadRequest, "receivedOn", ct);
            var selected = await PostForJson(http, path + "/pdf", promote, ct);
            Assert.Equal(selected.GetGuid(), (await PostForJson(http, path + "/pdf", promote, ct)).GetGuid());
            var afterPromotion = await http.GetFromJsonAsync<JsonElement>("/api/tax/close/2026", ct);
            Assert.Equal(2, afterPromotion.GetProperty("data").GetProperty("bank").GetArrayLength());
            Assert.NotEqual(close.GetProperty("source").GetString(), afterPromotion.GetProperty("source").GetString());
            const string text = """
                Date completed (UTC);Transaction ID;Type;Currency;Amount;Fee;Total amount;Balance;State;Description
                2026-01-02;A;TRANSFER;GBP;100;0;100;100;COMPLETED;"Synthetic; client"
                2026-01-02;B;TRANSFER;GBP;100;0;100;200;COMPLETED;Second
                2026-01-03;C;TRANSFER;GBP;10;1;9;209;COMPLETED;With fee
                2026-01-03;D;EXCHANGE;EUR;3;0;3;3;COMPLETED;Exchange
                ;E;TRANSFER;GBP;10;0;10;;PENDING;Skip
                """;
            RevolutFileInput Csv(string value) => new(new("example.csv", Encoding.UTF8.GetBytes(value)), "Main");
            var csv = Csv(text);
            var csvReview = await Preview(csv);
            Assert.Equal(1, csvReview.GetProperty("skipped").GetInt32());
            Assert.Equal(3, csvReview.GetProperty("linked").GetInt32());
            Assert.Equal(2, csvReview.GetProperty("rows").EnumerateArray().Count(r => r.GetProperty("status").GetString() == "overlap"));
            using var stale = await Post(http, path + "/confirm", new ConfirmStatement(csv, "old", true), ct);
            await CheckProblem(stale, HttpStatusCode.Conflict, "statementChanged", ct);
            using var badCsv = await Post(http, path + "/preview", Csv(text.Replace("9;209", "9;210")), ct);
            await CheckProblem(badCsv, HttpStatusCode.BadRequest, "statementBalance", ct);
            var csvId = await Confirm(csv, csvReview);
            Assert.Equal(0, (await Preview(csv)).GetProperty("added").GetInt32());
            Assert.Equal(csv.File.Content, await http.GetByteArrayAsync($"{path}/archive/{csvId}/original", ct));
            var saved = await http.GetFromJsonAsync<JsonElement>($"{path}/archive/{csvId}", ct);
            Assert.Equal(4, saved.GetProperty("rows").GetArrayLength());
            var rows = await http.GetFromJsonAsync<JsonElement>(path + "/2026", ct);
            Assert.Equal(4, rows.GetArrayLength());
            var remaining = Assert.Single((await http.GetFromJsonAsync<JsonElement>(path + "/pdf/2026", ct)).EnumerateArray());
            Assert.True(remaining.GetProperty("overlap").GetBoolean());
            using var overlap = await Post(http, path + "/pdf", promote with { identity = remaining.GetProperty("identity").GetString() }, ct);
            await CheckProblem(overlap, HttpStatusCode.Conflict, "pdfOverlap", ct);
            Assert.Equal(2, rows.EnumerateArray().Count(r => r.GetProperty("eligibleForMatch").GetBoolean()));
            using var conflict = await Post(http, path + "/preview", Csv(text.Replace("10;1;9;209", "11;1;10;210")), ct);
            await CheckProblem(conflict, HttpStatusCode.Conflict, "revolutTransactionConflict", ct);
            Assert.Equal(before, await http.GetStringAsync("/api/receipts/2026/kpr", ct));
        }
        finally { Directory.Delete(statePath, recursive: true); }
    }

    private static byte[] SyntheticStatement(bool broken = false, bool extended = false)
    {
        _ = new InvoicePdf();
        using var pdf = new PdfSharp.Pdf.PdfDocument();
        foreach (var gbp in new[] { true, false })
        {
            var page = pdf.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            using var gfx = PdfSharp.Drawing.XGraphics.FromPdfPage(page);
            var font = new PdfSharp.Drawing.XFont("Noto Sans", 8);
            void Draw(string value, int x, int y) => gfx.DrawString(value, font, PdfSharp.Drawing.XBrushes.Black, x, y);
            var unit = gbp ? "£" : "€";
            Draw("Početni saldo", 46, 120); Draw(unit + (gbp ? "0.00" : "10.00"), 205, 120);
            Draw("Prihodi", 46, 140); Draw(unit + (gbp ? "200.00" : "0.00"), 205, 140);
            Draw("Izdatci", 46, 160); Draw("- " + unit + (gbp ? extended ? "5.00" : "0.00" : "3.00"), 205, 160);
            Draw("Završni saldo", 46, 180); Draw(unit + (gbp ? extended ? "195.00" : "200.00" : "7.00"), 205, 180);
            Draw("Datum: (UTC)", 46, 210); Draw("Izdatci", 340, 210); Draw("Prihodi", 430, 210); Draw("Saldo", 525, 210);
            void Row(int y, string date, string type, string amount, string balance, bool credit)
            {
                Draw(date, 48, y); Draw(type, 115, y); Draw("Synthetic", 175, y);
                Draw(unit + amount, credit ? 435 : 350, y); Draw(unit + balance, 520, y);
            }
            if (gbp)
            {
                if (extended) Row(230, "3 sij 2026", "FEE", "5.00", "195.00", false);
                Row(250, "2 sij 2026", "MOA", "100.00", "200.00", true);
                Row(270, "2 sij 2026", "MOA", "100.00", broken ? "99.00" : "100.00", true);
            }
            else Row(250, "2 sij 2026", "EXO", "3.00", "7.00", false);
        }
        using var stream = new MemoryStream();
        pdf.Save(stream, false);
        return stream.ToArray();
    }
}
