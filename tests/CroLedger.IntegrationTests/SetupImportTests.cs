using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

namespace CroLedger.IntegrationTests;

public sealed partial class FlatRateTaxReportTests
{
    [Fact]
    public async Task SetupJsonRequiresFreshReviewAndPersistsOneProfile()
    {
        const string path = "/api/setup-import";
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var statePath = Directory.CreateTempSubdirectory("setup-import-").FullName;
        try
        {
            var clock = new TestClock(new(2026, 12, 12, 11, 0, 0, TimeSpan.Zero));
            await using var factory = new DemoApi(postgres.GetConnectionString(), statePath, clock, "Local");
            var portal = new TradeRegisterTests.Portal();
            await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddHttpClient<CroLedger.Api.TradeRegister>().ConfigurePrimaryHttpMessageHandler(() => portal)));
            using var http = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            using var denied = await Post(http,path + "/preview",new { json="{}" },ct);
            Assert.Equal(HttpStatusCode.Unauthorized,denied.StatusCode);
            var password = Guid.NewGuid().ToString();
            await using (var scope = app.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(
                    new PasswordHasher<string>().HashPassword("admin",password),ct);
            using var login = await Post(http,"/api/session/login",new { password },ct);
            login.EnsureSuccessStatusCode();
            const string owner = "/api/registry/owner";
            using var invalid = await Post(http,owner,new { oib="00000000011" },ct);
            Assert.Equal(HttpStatusCode.BadRequest,invalid.StatusCode);
            var request = new { oib="00000000010" };
            var choice = new { request.oib, search=Guid.NewGuid(), mbo="12345678" };
            using var disabledSearch = await Post(http,owner+"/search",request,ct);
            using var disabledSelection = await Post(http,owner+"/select",choice,ct);
            Assert.Equal(HttpStatusCode.ServiceUnavailable,disabledSearch.StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable,disabledSelection.StatusCode);
            var config = app.Services.GetRequiredService<IConfiguration>();
            const string enabled = "CroLedger:TradeRegister:Enabled";
            Assert.Equal(0,portal.Calls);
            config[enabled]="true";
            var session = await http.GetFromJsonAsync<JsonElement>("/api/session",ct);
            Assert.True(session.GetProperty("tradeRegisterEnabled").GetBoolean());
            var results = await PostForJson(http,owner+"/search",request,ct);
            var active = results.GetProperty("matches")[0];
            var selectedTrade = await PostForJson(http,owner+"/select",new { request.oib,
                search=results.GetProperty("search").GetGuid(), mbo=active.GetProperty("mbo").GetString() },ct);
            Assert.Equal("Example trade",selectedTrade.GetProperty("name").GetString());
            Assert.Equal(4,portal.Calls);
            Assert.False(selectedTrade.TryGetProperty("oib",out _));
            config[enabled]="false";
            using var offline = await Post(http,owner,request,ct);
            Assert.Equal(HttpStatusCode.ServiceUnavailable,offline.StatusCode);
            var folder = Directory.CreateDirectory(Path.Combine(statePath,"trade-register")).FullName;
            await File.WriteAllTextAsync(Path.Combine(folder,"one.txt"),RegistryTests.Extract,ct);
            var match = await PostForJson(http,owner,request,ct);
            Assert.Equal("Test obrt",match.GetProperty("entries")[0].GetProperty("name").GetString());
            var none = await PostForJson(http,owner,new { oib="11000000004" },ct);
            Assert.Equal(0,none.GetProperty("entries").GetArrayLength());
            await File.WriteAllTextAsync(Path.Combine(folder,"two.txt"),RegistryTests.Extract.Replace("12345678","12345679"),ct);
            Assert.Equal(2,(await PostForJson(http,owner,request,ct)).GetProperty("entries").GetArrayLength());
            var upload = new { request.oib, text = RegistryTests.Certificate };
            var certificate = await PostForJson(http, owner, upload, ct);
            Assert.True(Assert.Single(certificate.GetProperty("entries").EnumerateArray()).GetProperty("certificate").GetBoolean());
            using var ambiguous = await Post(http, owner, new { request.oib, upload.text, files = new[] { "AA==" } }, ct);
            Assert.Equal(HttpStatusCode.BadRequest, ambiguous.StatusCode);
            await File.WriteAllTextAsync(Path.Combine(folder, "one.txt"), RegistryTests.Certificate, ct);
            var local = await PostForJson(http, owner, request, ct);
            Assert.True(local.GetProperty("entries")[0].GetProperty("certificate").GetBoolean());
            Assert.Equal(JsonValueKind.Null, (await http.GetFromJsonAsync<JsonElement>("/api/taxpayer", ct)).ValueKind);
            var json = Encoding.UTF8.GetString(await http.GetByteArrayAsync(path+"/example",ct));
            Task<JsonElement> Preview(string content) => PostForJson(http,path+"/preview",new { json=content },ct);
            Task<JsonElement> Apply(string content,JsonElement result) => PostForJson(http,path+"/apply",
                new { json=content,review=result.GetProperty("review").GetString(),confirmed=true },ct);
            var incomplete = await Preview(json.Replace("Example Studio",""));
            Assert.NotEmpty(incomplete.GetProperty("errors").EnumerateArray());
            var preview = await Preview(json);
            Assert.Empty(preview.GetProperty("errors").EnumerateArray());
            Assert.Equal("null",await http.GetStringAsync("/api/taxpayer",ct));
            var review = preview.GetProperty("review").GetString();
            using var cancelled = await Post(http,path+"/apply",new { json,review,confirmed=false },ct);
            await CheckProblem(cancelled,HttpStatusCode.Conflict,"setupChanged",ct);
            using var altered = await Post(http,path+"/apply",
                new { json=json.Replace("Example Studio","Altered Studio"),review,confirmed=true },ct);
            await CheckProblem(altered,HttpStatusCode.Conflict,"setupChanged",ct);
            Assert.True((await Apply(json,preview)).GetProperty("applied").GetBoolean());
            using var savedSearch = await Post(http,owner+"/search",request,ct);
            using var savedSelection = await Post(http,owner+"/select",choice,ct);
            Assert.Equal(HttpStatusCode.Conflict,savedSearch.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,savedSelection.StatusCode);
            using var existing = await Post(http,owner,request,ct);
            Assert.Equal(HttpStatusCode.Conflict,existing.StatusCode);
            await Apply(json,await Preview(json));
            await using var issuing = app.Services.CreateAsyncScope();
            var directory = issuing.ServiceProvider.GetRequiredService<BusinessDirectory>();
            var invoices = issuing.ServiceProvider.GetRequiredService<InvoicingService>();
            var customer = await directory.SaveCustomer(null,new("Fictitious London Ltd","Example House, London","GB","GB",
                CustomerKind.Business,"SYNTHETIC",null,"GBP","en",30),ct);
            var choices = await http.GetFromJsonAsync<JsonElement>("/api/payment-accounts",ct);
            var firstKey = choices[0].GetProperty("id").GetString();
            Assert.DoesNotContain("00001234",choices.GetRawText());
            var date = new DateOnly(2026,12,12);
            var draft = await invoices.Create(new(customer.Id,"GBP","en",date,30,CroatianVatScope.OutsideScope,"GB",
                "Synthetic B2B classification",[new("Services","hour",1m,600m,0m)],true,
                CrossBorderVatTreatment.NonEuReverseCharge,new(1.175m,date,"Synthetic rate"),GbpPaymentRoute:GbpPaymentRoute.Local),ct);
            Assert.Equal("2026-INV-000001",draft.ProposedNumber);
            var overdue = await invoices.Create(draft.Draft with { DueDate=date },ct);
            var problem = await Assert.ThrowsAsync<RuleViolation>(()=>invoices.Issue(overdue.Summary.Id,new(overdue.Version),"admin",ct));
            Assert.Equal("futureDue",problem.Code);
            draft = await invoices.Update(draft.Summary.Id,new(draft.Version,draft.Draft with
                { DueDate=new DateOnly(2027,1,7), PaymentAccount=firstKey }),ct);
            var issued = await invoices.Issue(draft.Summary.Id,new(draft.Version,draft.ProposedNumber),"admin",ct);
            Assert.Equal(new DateOnly(2027,1,7),issued.Summary.DueDate);
            var pdf = await invoices.GetPdf(issued.Summary.Id,ct);
            var update = JsonNode.Parse(json)!.AsObject();
            update["scope"]="banks";
            update["business"]=new JsonObject { ["oib"]="11000000004" };
            update.Remove("tax");
            update.Remove("sources");
            update["accounts"]![0]!["accountNumber"]="00005678";
            var extra = update["accounts"]![0]!.DeepClone();
            extra["primary"]="no";
            extra["route"]="local";
            extra["iban"]=extra["bic"]=null;
            extra["accountNumber"]="00004321";
            update["accounts"]!.AsArray().Add(extra);
            var bank = update.ToJsonString();
            var before = await Preview(bank);
            await Apply(bank,before);
            using var stale = await Post(http,path+"/apply",
                new { json=bank,review=before.GetProperty("review").GetString(),confirmed=true },ct);
            await CheckProblem(stale,HttpStatusCode.Conflict,"setupChanged",ct);
            await Apply(bank,await Preview(bank));
            var options = await http.GetFromJsonAsync<JsonElement>("/api/payment-accounts",ct);
            Assert.Equal(2,options.GetArrayLength());
            var secondary = options[1].GetProperty("id").GetString();
            await using var fresh = app.Services.CreateAsyncScope();
            var other = fresh.ServiceProvider.GetRequiredService<InvoicingService>();
            var clients = fresh.ServiceProvider.GetRequiredService<BusinessDirectory>();
            var secondCustomer = await clients.SaveCustomer(null,customer.Details with { Name="Second Ltd", GbpAccount=secondary },ct);
            var expired = await other.Create(draft.Draft,ct);
            var unavailable = await Assert.ThrowsAsync<RuleViolation>(()=>other.Issue(expired.Summary.Id,new(expired.Version),"admin",ct));
            Assert.Equal("bankChanged",unavailable.Code);
            var alternative = await other.Create(draft.Draft with { CustomerId=secondCustomer.Id,PaymentAccount=null,DueDate=null },ct);
            var selected = await other.Issue(alternative.Summary.Id,new(alternative.Version),"admin",ct);
            Assert.Equal(secondary,selected.Draft.PaymentAccount);
            var secondPdf = await other.GetPdf(selected.Summary.Id,ct);
            using (var document = UglyToad.PdfPig.PdfDocument.Open(secondPdf.Content))
            {
                var text = string.Concat(document.GetPages().Select(p=>p.Text));
                Assert.Contains("00004321",text);
                Assert.DoesNotContain("00005678",text);
            }
            var preferenceOverride = await other.Create(alternative.Draft with
                { PaymentAccount=options[0].GetProperty("id").GetString() },ct);
            var overridden = await other.Issue(preferenceOverride.Summary.Id,new(preferenceOverride.Version),"admin",ct);
            Assert.Equal(options[0].GetProperty("id").GetString(),overridden.Draft.PaymentAccount);
            extra["active"]="no";
            var disabled = update.ToJsonString();
            await Apply(disabled,await Preview(disabled));
            Assert.Single((await http.GetFromJsonAsync<JsonElement>("/api/payment-accounts",ct)).EnumerateArray());
            Assert.Equal(secondPdf.Content,(await other.GetPdf(selected.Summary.Id,ct)).Content);
            Assert.Equal(date.AddDays(30),selected.Summary.DueDate);
            Assert.Single((await http.GetFromJsonAsync<JsonElement>("/api/tax/profile",ct)).EnumerateArray());
            Assert.Equal(pdf.Content,(await invoices.GetPdf(issued.Summary.Id,ct)).Content);
            var saved = await http.GetFromJsonAsync<JsonElement>("/api/taxpayer",ct);
            Assert.Equal("00005678",saved.GetProperty("gbpBank").GetProperty("accountNumber").GetString());
            Assert.Equal("Example Studio",saved.GetProperty("name").GetString());
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>("/api/receipts/2026/kpr",ct)).GetProperty("entries").EnumerateArray());
            Assert.Empty((await http.GetFromJsonAsync<JsonElement>("/api/tax/flat-rate/2026",ct)).GetProperty("reports").EnumerateArray());
        }
        finally { Directory.Delete(statePath,recursive:true); }
    }
}
