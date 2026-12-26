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
            // A fresh row preceding a conflict must not be persisted, even on direct confirmation.
            const string header = "Completed Date (UTC),ID,Type,Payment currency,Amount,Fee,Total amount,Fee currency,Description";
            const string fresh = "2025-12-31T23:00:00Z,F,TRANSFER,GBP,+12.50,-0.50,12.00,GBP,";
            var mixed = Csv($"{header}\n{fresh}\n2026-01-02,A,TRANSFER,GBP,101,0,101,,");
            using var refused = await Post(http, path + "/confirm", new ConfirmStatement(mixed,
                csvReview.GetProperty("review").GetString()!, true), ct);
            await CheckProblem(refused, HttpStatusCode.Conflict, "revolutTransactionConflict", ct);
            var valid = Csv($"{header}\n{fresh}");
            var reviewed = await Preview(valid);
            Assert.Equal(1, reviewed.GetProperty("added").GetInt32());
            Assert.Equal(1, reviewed.GetProperty("linked").GetInt32());
            var line = reviewed.GetProperty("rows")[0].GetProperty("line");
            Assert.Equal("2026-01-01", line.GetProperty("date").GetString());
            Assert.Equal(12m, Amount(line, "net"));
            foreach (var alias in new[] { "Transaction ID", "Date completed (UTC)", "Currency", "ID" })
            {
                using var ambiguous = await Post(http, path + "/preview", Csv($"{header},{alias}\n{fresh},extra"), ct);
                await CheckProblem(ambiguous, HttpStatusCode.BadRequest, "revolutCsv", ct);
            }
            foreach (var (bad, error) in new[]
            {
                (fresh.Replace("12.50", "12,50"), "revolutCsv"),
                (fresh.Replace("-0.50", ""), "revolutCsv"),
                (fresh.Replace("12.00,GBP", "12.00,EUR"), "revolutGbp"),
                (fresh.Replace("12.00", "12.50"), "statementBalance"),
                (fresh.Replace("00Z", "00+01:00"), "revolutDate")
            })
            {
                using var rejected = await Post(http, path + "/preview", Csv($"{header}\n{bad}"), ct);
                await CheckProblem(rejected, HttpStatusCode.BadRequest, error, ct);
            }
            const string fullExport = """
                Date started (UTC),Date completed (UTC),Date started (Europe/Zagreb),Date completed (Europe/Zagreb),ID,Type,State,Description,Reference,Payer,Card number,Card label,Card state,Orig currency,Orig amount,Payment currency,Amount,Total amount,Exchange rate,Fee,Fee currency,Balance,Account,International account number,Beneficiary account number,Beneficiary sort code or routing number,Beneficiary IBAN,Beneficiary BIC,Beneficiary name,MCC,Related transaction id,Spend program,Sender account,Sender name,Card references
                2026-01-04,2026-01-04,2026-01-04,2026-01-04,00000000-0000-4000-8000-000000000001,CARD_PAYMENT,COMPLETED,"Demo, sample",,,,,,BAM,9.00,GBP,-4.00,-4.10,,-0.10,GBP,25.90,Demo GBP,,,,,,,,,,,,
                2026-01-03,2026-01-03,2026-01-03,2026-01-03,00000000-0000-4000-8000-000000000002,EXCHANGE,COMPLETED,"Demo, sample",,,,,,EUR,12.00,GBP,-10.00,-10.00,,-0.20,EUR,30.00,Demo GBP,,,,,,,,,,,,
                2026-01-03,2026-01-03,2026-01-03,2026-01-03,00000000-0000-4000-8000-000000000002,EXCHANGE,COMPLETED,"Demo, sample",,,,,,GBP,10.00,EUR,12.00,11.80,,-0.20,EUR,11.80,Demo EUR,,,,,,,,,,,,
                2026-01-02,2026-01-02,2026-01-02,2026-01-02,00000000-0000-4000-8000-000000000003,TOPUP,COMPLETED,"Demo, sample",,,,,,GBP,40.00,GBP,40.00,40.00,,0.00,GBP,40.00,Demo GBP,,,,,,,,,,,,
                """;
            var sample = await Preview(Csv(fullExport));
            Assert.Equal(4, sample.GetProperty("rows").GetArrayLength());
            var balances = sample.GetProperty("balances").EnumerateArray().ToArray();
            Assert.Equal(25.90m, Amount(balances[0], "closing"));
            Assert.Equal(11.80m, Amount(balances[1], "closing"));

            const string exchangeHeader = "Date completed (UTC),Date completed (Europe/Zagreb),ID,Type,Orig currency,Payment currency,Amount,Fee,Fee currency,Total amount,Balance";
            const string debit = "2025-12-31,2026-01-01,FX,EXCHANGE,EUR,GBP,-100,-1,EUR,-100,109";
            const string credit = "2025-12-31,2026-01-01,FX,EXCHANGE,GBP,EUR,120,-1,EUR,119,122";
            var combined = Csv($"{exchangeHeader}\n{debit}\n{credit}");
            var fx = await Preview(combined);
            Assert.Equal(2, fx.GetProperty("added").GetInt32());
            Assert.Equal(1, fx.GetProperty("linked").GetInt32());
            var legs = fx.GetProperty("rows");
            Assert.Equal(0m, Amount(legs[0].GetProperty("line"), "fee"));
            Assert.Equal(-1m, Amount(legs[1].GetProperty("line"), "fee"));
            await Confirm(combined, fx);
            var reversed = Csv($"{exchangeHeader}\n{credit}\n{debit}");
            var replay = await Preview(reversed);
            Assert.Equal(2, replay.GetProperty("duplicates").GetInt32());
            Assert.Equal(0, replay.GetProperty("linked").GetInt32());
            await Confirm(reversed, replay);
            var registered = (await http.GetFromJsonAsync<JsonElement>(path + "/2026", ct)).EnumerateArray();
            var exchange = Assert.Single(registered, r => r.GetProperty("transactionId").ValueEquals("FX"));
            Assert.False(exchange.GetProperty("eligibleForMatch").GetBoolean());
            Assert.Equal("2026-01-01", exchange.GetProperty("receivedOn").GetString());
            foreach (var changed in new[] { credit.Replace("120,-1,EUR,119", "121,-1,EUR,120"),
                credit.Replace("EXCHANGE", "TRANSFER"), credit.Replace("2026-01-01", "2025-12-31") })
            {
                using var collision = await Post(http, path + "/preview", Csv($"{exchangeHeader}\n{changed}"), ct);
                await CheckProblem(collision, HttpStatusCode.Conflict, "revolutTransactionConflict", ct);
            }
            using var missing = await Post(http, path + "/preview", Csv($"{exchangeHeader}\n{debit}"), ct);
            await CheckProblem(missing, HttpStatusCode.BadRequest, "revolutGbp", ct);
            var items = (await http.GetFromJsonAsync<BankItem[]>(path + "/review/2026", ct))!;
            var left = Assert.Single(items, r => r.Line.BankId == "FX" && r.Line.Currency == "GBP");
            var right = Assert.Single(items, r => r.Line.BankId == "FX" && r.Line.Currency == "EUR");
            var command = new BankReviewInput(left.Identity, "exchange", "Synthetic FX receipt", right.Identity, true, null);
            var pairId = (await PostForJson(http, path + "/review", command, ct)).GetGuid();
            var paired = (await http.GetFromJsonAsync<BankItem[]>(path + "/review/2026", ct))!;
            Assert.Contains(paired, r => r.Identity == right.Identity && r.Pair == left.Identity);
            await PostForJson(http, path + "/review", command with { Version = pairId, Kind = "review", Pair = null }, ct);
            var amounts = Csv("Date completed (UTC),ID,Type,Payment currency,Amount,Fee,Total amount\n" +
                "2026-02-01,GROSS,TRANSFER,GBP,4000,1,3999\n2026-02-02,PART,TRANSFER,GBP,3999,0,3999");
            await Confirm(amounts, await Preview(amounts));
            var gbp = (await http.GetFromJsonAsync<RevolutTransactionView[]>(path + "/2026", ct))!;
            var gross = Assert.Single(gbp, r => r.TransactionId == "GROSS");
            var part = Assert.Single(gbp, r => r.TransactionId == "PART");
            Assert.Equal(gross.TotalGbp, part.TotalGbp);
            Assert.Equal(4000m, gross.AmountGbp);
            Assert.False(gross.EligibleForMatch);
            Assert.True(part.EligibleForMatch);
            var otherAccount = Csv("Date completed (UTC),ID,Type,Payment currency,Amount,Fee,Total amount\n" +
                "2026-02-02,SELF,TRANSFER,GBP,-3999,0,-3999") with { Account = "Reserve" };
            await Confirm(otherAccount, await Preview(otherAccount));
            var transfers = (await http.GetFromJsonAsync<BankItem[]>(path + "/review/2026", ct))!;
            var incoming = Assert.Single(transfers, i => i.Line.BankId == "PART");
            var outgoing = Assert.Single(transfers, i => i.Line.BankId == "SELF");
            await PostForJson(http, path + "/review", new BankReviewInput(incoming.Identity, "own",
                "Synthetic internal bank transfer", outgoing.Identity, true, null), ct);
            var held = (await http.GetFromJsonAsync<RevolutTransactionView[]>(path + "/2026", ct))!;
            Assert.False(Assert.Single(held, r => r.TransactionId == "PART").EligibleForMatch);
            var day = new DateOnly(2026, 1, 1);
            RevolutFileInput Bank(string data, int offset) => new(new("test.mt940",
                System.Text.Encoding.UTF8.GetBytes(":20:TEST\n:25:TESTGBP\n:28C:1/1\n" + data)),
                "TESTGBP", day.AddDays(offset), day.AddDays(offset + 9));
            var later = Bank(":60F:C260111GBP5100,00\n:61:260114D50,00NTRFTEST//B\n:62F:C260120GBP5050,00", 10);
            var earlier = Bank(":60F:C260101GBP5000,00\n:61:260103C100,00NTRFTEST//A\n:62F:C260110GBP5100,00", 0);
            await Confirm(later, await Preview(later));
            await Confirm(earlier, await Preview(earlier));
            Assert.Equal(1, (await Preview(earlier)).GetProperty("duplicates").GetInt32());
            using var invalidDates = await Post(http, path + "/preview", earlier with { From = null }, ct);
            await CheckProblem(invalidDates, HttpStatusCode.BadRequest, "coverageInvalid", ct);
            using var result = JsonDocument.Parse(await http.GetStringAsync(path + "/coverage?account=MT940:TESTGBP&currency=GBP", ct));
            var check = result.RootElement.GetProperty("check");
            Assert.Equal(0, check.GetProperty("issues").GetArrayLength());
            Assert.Equal(5050m, decimal.Parse(check.GetProperty("expected").ToString(), System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(1, result.RootElement.GetProperty("unlinked").GetInt32());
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
