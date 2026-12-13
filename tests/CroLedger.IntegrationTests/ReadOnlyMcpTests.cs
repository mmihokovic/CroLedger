using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.Client;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace CroLedger.IntegrationTests;

public sealed class ReadOnlyMcpTests
{
    private const string Owner = "demo-owner";
    private const string Bookkeeper = "demo-bookkeeper";
    private const string Password = "CroLedger synthetic account password";
    private const string Issuer = "https://issuer.croledger.invalid";
    private const string ReadScope = "croledger.read";

    [Fact]
    public async Task ReadsExistingDemoRecordsAndEnforcesMcpScope()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.7-bookworm").Build();
        await postgres.StartAsync(ct);
        var obrtDatabase = await CreateDatabase(postgres, "obrt_demo", ct);
        var companyDatabase = await CreateDatabase(postgres, "company_demo", ct);
        using var rsa = RSA.Create(2048);
        var signingKey = new RsaSecurityKey(rsa) { KeyId = "synthetic" };
        var obrt = new DemoSettings("Demo", obrtDatabase, new("http://127.0.0.1:8131/mcp"), Guid.NewGuid());
        var company = new DemoSettings("CompanyDemo", companyDatabase, new("http://127.0.0.1:8132/mcp"), Guid.NewGuid());

        try
        {
            Guid bookkeeperId;
            await using (var ordinary = new DemoApi(company, signingKey, enabled: false))
            {
                using var ordinaryHttp = CreateHttp(ordinary, company);
                using var off = await ordinaryHttp.PostAsJsonAsync("/mcp", new { }, ct);
                Assert.Equal(HttpStatusCode.NotFound, off.StatusCode);

                await using var scope = ordinary.Services.CreateAsyncScope();
                await SetUpOwner(scope.ServiceProvider, ct);
                var member = await scope.ServiceProvider.GetRequiredService<CompanyAccess>().Create(
                    Bookkeeper, HashPassword(Bookkeeper), ct);
                bookkeeperId = member.Id;
                var date = scope.ServiceProvider.GetRequiredService<BusinessClock>().Today;
                await scope.ServiceProvider.GetRequiredService<CompanyLedger>().Open(new(date, "MCP demo opening",
                    [new("1000", 1m, 0m), new("9000", 0m, 1m)]), "admin", ct);
                var invoices = scope.ServiceProvider.GetRequiredService<InvoicingService>();
                var draft = await invoices.CreateDemo(eu: true, ct);
                await invoices.Issue(draft.Summary.Id, new(draft.Version), "admin", ct);
            }

            await using var obrtApi = new DemoApi(obrt, signingKey);
            using var obrtHttp = CreateHttp(obrtApi, obrt);
            await AssertStatus(obrtHttp, Token(signingKey, obrt, Owner), HttpStatusCode.Forbidden, ct);
            DateOnly today;
            await using (var scope = obrtApi.Services.CreateAsyncScope())
            {
                var services = scope.ServiceProvider;
                await SetUpOwner(services, ct);
                today = services.GetRequiredService<BusinessClock>().Today;
                var invoices = services.GetRequiredService<InvoicingService>();
                var draft = await invoices.CreateDemo(eu: false, ct);
                await invoices.Issue(draft.Summary.Id, new(draft.Version), "admin", ct);
                var receipts = services.GetRequiredService<ReceiptService>();
                await receipts.Record(draft.Summary.Id, new(Guid.NewGuid(), today, 600m, 1.175m, today,
                    "Synthetic conversion rate", ReceiptTreatment.Turnover, null, "MCP demo payment"), ct);
                await receipts.SetThreshold(today.Year, new(60_000m), ct);
            }

            await using var companyApi = new DemoApi(company, signingKey, bookkeeperId: bookkeeperId);
            using var companyHttp = CreateHttp(companyApi, company);
            var obrtToken = Token(signingKey, obrt, Owner);
            var memberToken = Token(signingKey, company, Bookkeeper);

            using var challenge = await RequestWithoutTool(obrtHttp, null, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, challenge.StatusCode);
            Assert.Equal("Bearer", Assert.Single(challenge.Headers.WwwAuthenticate).Scheme);
            Assert.Contains(new Uri(obrt.Resource, "/.well-known/oauth-protected-resource/mcp").AbsoluteUri,
                Assert.Single(challenge.Headers.WwwAuthenticate).Parameter);
            var metadata = await obrtHttp.GetFromJsonAsync<JsonElement>("/.well-known/oauth-protected-resource/mcp", ct);
            Assert.Equal(obrt.Resource.AbsoluteUri, metadata.GetProperty("resource").GetString());
            Assert.Equal(Issuer, Assert.Single(metadata.GetProperty("authorization_servers").EnumerateArray()).GetString());
            Assert.Equal(ReadScope, Assert.Single(metadata.GetProperty("scopes_supported").EnumerateArray()).GetString());

            await AssertStatus(obrtHttp, Token(signingKey, obrt, Owner, expired: true), HttpStatusCode.Unauthorized, ct);
            await AssertStatus(obrtHttp, Token(signingKey, obrt, Owner, type: "JWT"), HttpStatusCode.Unauthorized, ct);
            await AssertStatus(obrtHttp, Token(signingKey, obrt, Owner, issuer: "https://other.invalid"), HttpStatusCode.Unauthorized, ct);
            using var insufficient = await RequestWithoutTool(obrtHttp, Token(signingKey, obrt, Owner, scope: "unrelated.read"), ct);
            Assert.Equal(HttpStatusCode.Forbidden, insufficient.StatusCode);
            Assert.Contains("insufficient_scope", Assert.Single(insufficient.Headers.WwwAuthenticate).Parameter);
            await AssertStatus(obrtHttp, Token(signingKey, obrt, Bookkeeper), HttpStatusCode.Forbidden, ct);
            await AssertStatus(companyHttp, obrtToken, HttpStatusCode.Unauthorized, ct);
            using var crossOrigin = await RequestWithoutTool(obrtHttp, obrtToken, ct, origin: "https://other.invalid");
            Assert.Equal(HttpStatusCode.Forbidden, crossOrigin.StatusCode);

            await using var obrtMcp = await Connect(obrtHttp, obrt, obrtToken, ct);
            await using var companyMcp = await Connect(companyHttp, company, memberToken, ct);
            var tools = await obrtMcp.ListToolsAsync(cancellationToken: ct);
            Assert.Equal(["get_open_invoice_totals", "get_turnover", "list_my_businesses"],
                tools.Select(tool => tool.Name).Order(StringComparer.Ordinal));
            Assert.All(tools, tool => Assert.True(tool.ProtocolTool.Annotations?.ReadOnlyHint));

            var businesses = await Read(obrtMcp, "list_my_businesses", null, ct);
            var business = Assert.Single(businesses.GetProperty("businesses").EnumerateArray());
            Assert.Equal(obrt.BusinessId, business.GetProperty("id").GetGuid());
            Assert.Equal("obrt", business.GetProperty("form").GetString());
            Assert.Equal(3, business.EnumerateObject().Count());
            Assert.True(businesses.GetProperty("demo").GetBoolean());
            var companyBusinesses = await Read(companyMcp, "list_my_businesses", null, ct);
            Assert.Equal(company.BusinessId, Assert.Single(companyBusinesses.GetProperty("businesses").EnumerateArray())
                .GetProperty("id").GetGuid());
            var otherBusiness = await obrtMcp.CallToolAsync("get_open_invoice_totals",
                new Dictionary<string, object?> { ["businessId"] = company.BusinessId }, cancellationToken: ct);
            Assert.True(otherBusiness.IsError);

            await SignIn(obrtHttp, ct);
            using var ordinaryRead = await obrtHttp.GetAsync($"/api/receipts/{today.Year}", ct);
            ordinaryRead.EnsureSuccessStatusCode();
            var ordinaryTurnover = await ordinaryRead.Content.ReadFromJsonAsync<JsonElement>(ct);
            var turnover = await Read(obrtMcp, "get_turnover",
                new Dictionary<string, object?> { ["businessId"] = obrt.BusinessId, ["year"] = today.Year }, ct);
            Assert.Equal(ordinaryTurnover.GetProperty("recordedTurnoverEur").GetString(),
                turnover.GetProperty("recordedTurnoverEur").GetString());
            Assert.Equal(ordinaryTurnover.GetProperty("thresholdEur").GetString(),
                turnover.GetProperty("recordedThresholdEur").GetString());
            Assert.Equal(705m, ParseAmount(turnover.GetProperty("recordedTurnoverEur")));
            Assert.Equal(59_295m, ParseAmount(turnover.GetProperty("differenceToRecordedThresholdEur")));
            Assert.False(turnover.TryGetProperty("payments", out _));

            var balances = await Read(companyMcp, "get_open_invoice_totals",
                new Dictionary<string, object?> { ["businessId"] = company.BusinessId }, ct);
            await SignIn(companyHttp, ct);
            var rows = await companyHttp.GetFromJsonAsync<JsonElement>("/api/company/items", ct);
            var expected = Assert.Single(rows.EnumerateArray());
            var actual = Assert.Single(balances.GetProperty("balances").EnumerateArray());
            Assert.Equal("receivable", actual.GetProperty("direction").GetString());
            Assert.Equal(expected.GetProperty("currency").GetString(), actual.GetProperty("currency").GetString());
            Assert.Equal(expected.GetProperty("openAmount").GetString(), actual.GetProperty("amount").GetString());
            Assert.Equal(3, actual.EnumerateObject().Count());

            using var revoke = await Post(companyHttp, $"/api/company/users/{bookkeeperId}/revoke", new { }, ct);
            Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
            await AssertStatus(companyHttp, memberToken, HttpStatusCode.Forbidden, ct);
            await AssertStatus(companyHttp, null, HttpStatusCode.Unauthorized, ct);
        }
        finally
        {
            Directory.Delete(obrt.StatePath, recursive: true);
            Directory.Delete(company.StatePath, recursive: true);
        }
    }

    private static async Task<string> CreateDatabase(PostgreSqlContainer postgres, string name, CancellationToken ct)
    {
        var settings = new NpgsqlConnectionStringBuilder(postgres.GetConnectionString());
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        using var builder = new NpgsqlCommandBuilder();
        command.CommandText = "CREATE DATABASE " + builder.QuoteIdentifier(name);
        await command.ExecuteNonQueryAsync(ct);
        settings.Database = name;
        return settings.ConnectionString;
    }

    private static string HashPassword(string name) => new PasswordHasher<string>().HashPassword(name, Password);

    private static Task SetUpOwner(IServiceProvider services, CancellationToken ct) =>
        services.GetRequiredService<BusinessDirectory>().SetInitialAdminHash(HashPassword("admin"), ct);

    private static HttpClient CreateHttp(DemoApi factory, DemoSettings demo) =>
        factory.CreateClient(new() { BaseAddress = new Uri(demo.Resource, "/"), AllowAutoRedirect = false });

    private static async Task SignIn(HttpClient client, CancellationToken ct)
    {
        using var response = await Post(client, "/api/session/login", new { password = Password }, ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> Post(HttpClient client, string path, object data, CancellationToken ct)
    {
        var session = await client.GetFromJsonAsync<JsonElement>("/api/session", ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(data) };
        request.Headers.Add("X-CroLedger-CSRF", session.GetProperty("csrf").GetString());
        return await client.SendAsync(request, ct);
    }

    private static async Task AssertStatus(HttpClient client, string? token, HttpStatusCode expected, CancellationToken ct)
    {
        using var response = await RequestWithoutTool(client, token, ct);
        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> RequestWithoutTool(HttpClient client, string? token,
        CancellationToken ct, string? origin = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = JsonContent.Create(new { }) };
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (origin is not null)
            request.Headers.Add("Origin", origin);
        return await client.SendAsync(request, ct);
    }

    private static Task<McpClient> Connect(HttpClient http, DemoSettings demo, string token, CancellationToken ct) =>
        McpClient.CreateAsync(new HttpClientTransport(new()
        {
            Endpoint = demo.Resource,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + token }
        }, http, ownsHttpClient: false), cancellationToken: ct);

    private static async Task<JsonElement> Read(McpClient client, string tool, Dictionary<string, object?>? args, CancellationToken ct)
    {
        var result = await client.CallToolAsync(tool, args, cancellationToken: ct);
        Assert.False(result.IsError is true, JsonSerializer.Serialize(result.Content));
        return Assert.IsType<JsonElement>(result.StructuredContent);
    }

    private static decimal ParseAmount(JsonElement value) =>
        decimal.Parse(value.GetString()!, System.Globalization.CultureInfo.InvariantCulture);

    private static string Token(RsaSecurityKey key, DemoSettings demo, string subject, string scope = ReadScope, bool expired = false,
        string type = "at+jwt", string issuer = Issuer)
    {
        var now = DateTime.UtcNow;
        return new JwtSecurityTokenHandler().CreateEncodedJwt(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = demo.Resource.AbsoluteUri,
            Subject = new ClaimsIdentity([new Claim("sub", subject), new Claim("scope", scope)]),
            IssuedAt = now.AddMinutes(-3),
            NotBefore = now.AddMinutes(-3),
            Expires = expired ? now.AddMinutes(-1) : now.AddMinutes(2),
            TokenType = type,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256)
        });
    }

    private sealed record DemoSettings(string Mode, string Connection, Uri Resource, Guid BusinessId)
    {
        public string StatePath { get; } = Directory.CreateTempSubdirectory("croledger-mcp-").FullName;
    }

    private sealed class DemoApi(DemoSettings demo, RsaSecurityKey signingKey, bool enabled = true, Guid? bookkeeperId = null)
        : WebApplicationFactory<Program>
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            var configuration = new Dictionary<string, string?>
            {
                ["CroLedger:Mode"] = demo.Mode,
                ["CroLedger:StatePath"] = demo.StatePath,
                ["ConnectionStrings:CroLedger"] = demo.Connection,
                ["CroLedger:Mcp:Enabled"] = enabled.ToString(),
                ["CroLedger:Mcp:Resource"] = demo.Resource.AbsoluteUri,
                ["CroLedger:Mcp:Authority"] = Issuer,
                ["CroLedger:Mcp:BusinessId"] = demo.BusinessId.ToString(),
                ["CroLedger:Mcp:Users:0:Subject"] = Owner,
                ["CroLedger:Mcp:Users:0:UserId"] = "admin"
            };
            if (bookkeeperId is { } member)
            {
                configuration["CroLedger:Mcp:Users:1:Subject"] = Bookkeeper;
                configuration["CroLedger:Mcp:Users:1:UserId"] = member.ToString();
            }
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(configuration));
            return base.CreateHost(builder);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IStartupFilter, LoopbackTestConnection>();
                var discovery = new OpenIdConnectConfiguration { Issuer = Issuer };
                discovery.SigningKeys.Add(signingKey);
                services.PostConfigure<JwtBearerOptions>("CroLedgerMcpBearer", options =>
                    options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(discovery));
            });
        }
    }

    private sealed class LoopbackTestConnection : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((http, proceed) =>
            {
                http.Connection.RemoteIpAddress = IPAddress.Loopback;
                return proceed(http);
            });
            next(app);
        };
    }
}
