using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Security.Claims;
using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Server;

namespace CroLedger.Api;

internal sealed record ReadOnlyMcp(Uri Resource, Uri Authority, Guid BusinessId, IReadOnlyDictionary<string, string> Users)
{
    internal const string Path = "/mcp";
    internal const string MetadataPath = "/.well-known/oauth-protected-resource/mcp";
    internal const string BearerScheme = "CroLedgerMcpBearer";
    private const string Scope = "croledger.read";
    private const string Policy = "CroLedgerMcpRead";

    internal static ReadOnlyMcp? Load(IConfiguration configuration, InstallationMode mode)
    {
        var section = configuration.GetSection("CroLedger:Mcp");
        if (!section.GetValue<bool>("Enabled"))
            return null;

        if (!mode.IsDemo)
            throw new InvalidOperationException("The read-only MCP preview requires Demo or CompanyDemo mode.");
        if (!Uri.TryCreate(section["Resource"], UriKind.Absolute, out var resource) ||
            resource.Scheme is not ("http" or "https") || !resource.IsLoopback ||
            resource.AbsolutePath != Path || !HasOnlyPublicAddressParts(resource))
            throw new InvalidOperationException("CroLedger:Mcp:Resource must be a loopback HTTP(S) URL ending in /mcp.");
        if (!Uri.TryCreate(section["Authority"]?.Trim(), UriKind.Absolute, out var authority) ||
            authority.Scheme != Uri.UriSchemeHttps || !HasOnlyPublicAddressParts(authority))
            throw new InvalidOperationException("CroLedger:Mcp:Authority must be an HTTPS issuer URL.");
        if (!Guid.TryParse(section["BusinessId"], out var businessId) || businessId == Guid.Empty)
            throw new InvalidOperationException("CroLedger:Mcp:BusinessId must be a non-empty installation-specific GUID.");

        var users = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var grant in section.GetSection("Users").GetChildren())
        {
            var subject = grant["Subject"];
            var userId = grant["UserId"];
            if (string.IsNullOrWhiteSpace(subject) ||
                userId is null || (userId != SessionEndpoints.Admin && !Guid.TryParse(userId, out _)) ||
                !users.TryAdd(subject, userId))
                throw new InvalidOperationException("Each CroLedger:Mcp:Users grant requires a unique subject and a local user ID.");
        }
        if (users.Count == 0)
            throw new InvalidOperationException("Configure at least one CroLedger:Mcp:Users grant.");

        return new(resource, authority, businessId, users);
    }

    internal void Register(IServiceCollection services)
    {
        var metadata = new Uri(Resource, MetadataPath);
        services.AddSingleton(this);
        services.AddAuthentication()
            .AddJwtBearer(BearerScheme, options =>
            {
                options.Authority = Authority.OriginalString;
                options.MapInboundClaims = false;
                options.IncludeErrorDetails = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = Authority.OriginalString,
                    ValidAudience = Resource.AbsoluteUri,
                    IgnoreTrailingSlashWhenValidatingAudience = false,
                    ValidateIssuerSigningKey = true,
                    ValidTypes = ["at+jwt", "application/at+jwt"],
                    ClockSkew = TimeSpan.Zero
                };
                options.Events = new()
                {
                    OnForbidden = context =>
                    {
                        if (!HasReadScope(context.HttpContext.User))
                            context.Response.Headers.WWWAuthenticate =
                                $"Bearer error=\"insufficient_scope\", scope=\"{Scope}\", resource_metadata=\"{metadata.AbsoluteUri}\"";
                        return Task.CompletedTask;
                    }
                };
            })
            .AddMcp(options =>
            {
                options.ForwardAuthenticate = BearerScheme;
                options.ForwardForbid = BearerScheme;
                options.ResourceMetadataUri = metadata;
                options.ResourceMetadata = new()
                {
                    Resource = Resource.AbsoluteUri,
                    AuthorizationServers = { Authority.OriginalString },
                    ScopesSupported = [Scope]
                };
            });
        services.AddAuthorizationBuilder().AddPolicy(Policy, policy => policy
            .AddAuthenticationSchemes(McpAuthenticationDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context => context.Resource is HttpContext http
                ? CanRead(context.User, http)
                : Task.FromResult(false)));
        services.AddMcpServer(options =>
            {
                options.ServerInfo = new() { Name = "CroLedger", Version = "0.1.0" };
            })
            .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
            .WithTools<McpReadTools>();
    }

    internal void Map(WebApplication app)
    {
        var origin = Resource.GetLeftPart(UriPartial.Authority);
        app.Use(async (http, next) =>
        {
            if (http.Request.Path.StartsWithSegments(Path) || http.Request.Path.Equals(MetadataPath))
            {
                http.Response.Headers.CacheControl = "no-store";
                var remote = http.Connection.RemoteIpAddress;
                var requestOrigin = $"{http.Request.Scheme}://{http.Request.Host.ToUriComponent()}";
                var suppliedOrigin = http.Request.Headers.Origin;
                if (remote is null || !IPAddress.IsLoopback(remote) ||
                    !string.Equals(requestOrigin, origin, StringComparison.OrdinalIgnoreCase) ||
                    (suppliedOrigin.Count > 0 && !string.Equals(suppliedOrigin.ToString(), origin, StringComparison.OrdinalIgnoreCase)))
                {
                    http.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
            }
            await next(http);
        });
        app.MapMcp(Path).RequireAuthorization(Policy);
    }

    private async Task<bool> CanRead(ClaimsPrincipal principal, HttpContext http)
    {
        var subject = principal.FindFirstValue("sub");
        if (subject is null || !Users.TryGetValue(subject, out var userId) || !HasReadScope(principal) ||
            principal.FindFirstValue("iss") != Authority.OriginalString)
            return false;

        return userId == SessionEndpoints.Admin
            ? !await http.RequestServices.GetRequiredService<BusinessDirectory>().IsSetupRequired(http.RequestAborted)
            : await http.RequestServices.GetRequiredService<CompanyAccess>().IsActive(Guid.Parse(userId), http.RequestAborted);
    }

    private static bool HasReadScope(ClaimsPrincipal principal) => principal.FindAll("scope").Any(claim => claim.Value
        .Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(Scope, StringComparer.Ordinal));

    private static bool HasOnlyPublicAddressParts(Uri uri) =>
        uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;
}

[McpServerToolType]
internal sealed class McpReadTools(ReadOnlyMcp settings, BusinessDirectory directory, ReceiptService receipts, CompanyLedger books)
{
    [McpServerTool(Name = "list_my_businesses", Title = "Moja poslovanja / My businesses",
        ReadOnly = true, Destructive = false, OpenWorld = false, UseStructuredContent = true)]
    [Description("List the synthetic businesses available to this authorised CroLedger user.")]
    public async Task<BusinessList> ListMyBusinesses(CancellationToken ct)
    {
        var taxpayer = await GetBusiness(settings.BusinessId, ct);
        return new(true, [new(settings.BusinessId, taxpayer.Name, FormName(taxpayer.Form))]);
    }

    [McpServerTool(Name = "get_turnover", Title = "Evidentirani promet / Recorded turnover",
        ReadOnly = true, Destructive = false, OpenWorld = false, UseStructuredContent = true)]
    [Description("Read annual recorded receipts included in the sole-trader turnover and the threshold entered in CroLedger, if present.")]
    public async Task<Turnover> GetTurnover(
        [Description("Business ID returned by list_my_businesses.")] Guid businessId,
        [Description("Year of receipt, from 2000 to 2099.")] int year, CancellationToken ct)
    {
        var taxpayer = await GetBusiness(businessId, ct);
        if (taxpayer.Form != TaxpayerForm.Obrt || year is < 2000 or > 2099)
            throw new McpException("Choose a sole-trader business and a year from 2000 to 2099.");

        var annual = await receipts.Annual(year, ct);
        return new(true, businessId, year, Amount(annual.RecordedTurnoverEur),
            annual.ThresholdEur is { } threshold ? Amount(threshold) : null,
            annual.ThresholdEur is { } recorded ? Amount(recorded - annual.RecordedTurnoverEur) : null);
    }

    [McpServerTool(Name = "get_open_invoice_totals", Title = "Otvoreni računi / Open invoice totals",
        ReadOnly = true, Destructive = false, OpenWorld = false, UseStructuredContent = true)]
    [Description("Read outstanding invoice totals by original currency.")]
    public async Task<OpenInvoiceTotals> GetOpenInvoiceTotals(
        [Description("Business ID returned by list_my_businesses.")] Guid businessId, CancellationToken ct)
    {
        var taxpayer = await GetBusiness(businessId, ct);
        if (taxpayer.Form == TaxpayerForm.Obrt)
        {
            var dashboard = await receipts.Dashboard(ct);
            return new(true, businessId, dashboard.Balances
                .Select(balance => new OpenInvoiceTotal("receivable", balance.Currency, Amount(balance.Outstanding))).ToList());
        }

        var items = await books.Items(includeSettled: false, ct);
        var totals = items.GroupBy(item => (item.Kind, item.Currency))
            .OrderBy(group => group.Key.Kind).ThenBy(group => group.Key.Currency, StringComparer.Ordinal)
            .Select(group => new OpenInvoiceTotal(group.Key.Kind == OpenItemKind.Receivable ? "receivable" : "payable",
                group.Key.Currency, Amount(group.Sum(item => item.OpenAmount)))).ToList();
        return new(true, businessId, totals);
    }

    private async Task<TaxpayerDetails> GetBusiness(Guid businessId, CancellationToken ct)
    {
        if (businessId != settings.BusinessId)
            throw new McpException("Business unavailable.");
        return await directory.GetTaxpayer(ct) ?? throw new McpException("Business unavailable.");
    }

    private static string FormName(TaxpayerForm form) => form == TaxpayerForm.Jdoo ? "jdoo" : "obrt";
    private static string Amount(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    public sealed record BusinessList(bool Demo, IReadOnlyList<Business> Businesses);
    public sealed record Business(Guid Id, string Name, string Form);
    public sealed record Turnover(bool Demo, Guid BusinessId, int Year, string RecordedTurnoverEur,
        string? RecordedThresholdEur, string? DifferenceToRecordedThresholdEur);
    public sealed record OpenInvoiceTotals(bool Demo, Guid BusinessId, IReadOnlyList<OpenInvoiceTotal> Balances);
    public sealed record OpenInvoiceTotal(string Direction, string Currency, string Amount);
}
