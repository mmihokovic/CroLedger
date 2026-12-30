using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using CroLedger.Api;
using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

if (args is ["--healthcheck"])
{
    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
    try
    {
        return (await client.GetAsync("http://127.0.0.1:8080/health")).IsSuccessStatusCode ? 0 : 1;
    }
    catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
    {
        return 1;
    }
}

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.SingleLine = true);
var mode = builder.Configuration["CroLedger:Mode"] switch
{
    "Demo" => new InstallationMode(true),
    "CompanyDemo" => new InstallationMode(true, TaxpayerForm.Jdoo),
    "Local" => new InstallationMode(false),
    _ => throw new InvalidOperationException("Set CroLedger:Mode to Demo, CompanyDemo or Local.")
};
var statePath = Path.GetFullPath(builder.Configuration["CroLedger:StatePath"] ?? ".local/state");
var connection = builder.Configuration.GetConnectionString("CroLedger")
    ?? throw new InvalidOperationException("ConnectionStrings:CroLedger is required.");
var mcp = ReadOnlyMcp.Load(builder.Configuration, mode);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 2 * 1024 * 1024);
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.AddDbContext<CroLedgerDb>(options => options.UseNpgsql(connection));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(mode);
builder.Services.AddSingleton<BusinessClock>();
builder.Services.AddSingleton<IInvoicePdf, InvoicePdf>();
builder.Services.AddScoped<BusinessDirectory>();
builder.Services.AddScoped<InvoicingService>();
builder.Services.AddScoped<ReceiptService>();
builder.Services.AddScoped<RevolutStatements>();
builder.Services.AddSingleton<TradeSearchCache>();
builder.Services.AddHttpClient<TradeRegister>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
    client.MaxResponseContentBufferSize = 1_000_000;
}).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false, UseCookies = false
});
builder.Services.AddHttpClient<RegistryLookup>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
    client.MaxResponseContentBufferSize = 1024 * 1024;
}).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false, UseCookies = false
});
builder.Services.AddHttpClient<HnbRates>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(6);
    client.MaxResponseContentBufferSize = 32768;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddScoped<FlatRateAdvances>();
builder.Services.AddScoped<FlatRateTaxPayments>();
builder.Services.AddScoped<FlatRateContributions>();
builder.Services.AddScoped<FlatRateTaxReports>();
builder.Services.AddScoped<TradeClosing>();
builder.Services.AddScoped<TurnoverMonitor>();
builder.Services.AddScoped<TradeHandovers>();
builder.Services.AddScoped<TradeConversions>();
builder.Services.AddScoped<FlatRateTaxCalendar>();
builder.Services.AddScoped<CompanyLedger>();
builder.Services.AddScoped<ElectronicInvoicing>();
builder.Services.AddScoped<TradeSales>();
builder.Services.AddScoped<ImportReview>();
builder.Services.AddScoped<ImportTransfer>();
builder.Services.AddScoped<CompanyAccess>();
builder.Services.AddSingleton(new SetupCode(statePath));
builder.Services.AddDataProtection().SetApplicationName("CroLedger")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(statePath, "keys")));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "croledger-session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = mode.IsDemo ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;
    options.Events.OnValidatePrincipal = async context =>
    {
        var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (id == SessionEndpoints.Admin)
            return;
        if (!Guid.TryParse(id, out var member) || !await context.HttpContext.RequestServices
            .GetRequiredService<CompanyAccess>().IsActive(member, context.HttpContext.RequestAborted))
            context.RejectPrincipal();
    };
});
builder.Services.AddAuthorizationBuilder().AddPolicy(SessionEndpoints.AdministratorPolicy,
    policy => policy.RequireClaim(ClaimTypes.NameIdentifier, SessionEndpoints.Admin));
mcp?.Register(builder.Services);
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CroLedger-CSRF";
    options.Cookie.Name = "croledger-csrf";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = mode.IsDemo ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("registry", _ => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        "installation", _ => new() { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy("admin-auth", _ => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        "installation", _ => new() { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.RespectNullableAnnotations = true;
    options.SerializerOptions.RespectRequiredConstructorParameters = true;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
    options.SerializerOptions.Converters.Add(new DecimalStringConverter());
});
builder.Services.AddOpenApi();

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var directory = scope.ServiceProvider.GetRequiredService<BusinessDirectory>();
    await directory.Initialize(app.Lifetime.ApplicationStopping);
    if (await directory.IsSetupRequired(app.Lifetime.ApplicationStopping))
        app.Services.GetRequiredService<SetupCode>().Ensure();
}

app.Use(async (context, next) =>
{
    try
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        context.Response.Headers["Content-Security-Policy"] =
            "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
        if (!mode.IsDemo && !context.Request.IsHttps && context.Request.Path != "/health")
            throw new RuleViolation("httpsRequired");
        if (context.Request.Path.StartsWithSegments("/api"))
            context.Response.Headers.CacheControl = "no-store";
        await next(context);
    }
    catch (RuleViolation error)
    {
        await Problems.Send(context, error.Code, error.Status);
    }
    catch (AntiforgeryValidationException)
    {
        await Problems.Send(context, "invalidCsrf", 400);
    }
    catch (BadHttpRequestException error)
    {
        await Problems.Send(context, "invalidRequest", error.StatusCode);
    }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
    {
        context.Abort();
    }
    catch (Exception error)
    {
        app.Logger.LogError("Request {RequestId} failed with {ExceptionType}.", context.TraceIdentifier, error.GetType().Name);
        if (context.Response.HasStarted)
            context.Abort();
        else
            await Problems.Send(context, "unexpectedError", 500);
    }
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
mcp?.Map(app);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api") &&
        !HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
    {
        await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context);
    }
    await next(context);
});

app.MapGet("/health", async (CroLedgerDb db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok() : Results.StatusCode(503));
app.MapOpenApi().RequireAuthorization();
app.MapSessions();
app.MapBusiness();
app.MapTax();
app.MapCompany();
app.MapTradeFiscalisation();
app.MapImports();
app.Map("/api/{**path}", () => Results.NotFound()).RequireAuthorization();
if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? "wwwroot", "index.html")))
    app.MapFallbackToFile("index.html");

await app.RunAsync();
return 0;

public partial class Program;

internal sealed class DecimalStringConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String &&
            decimal.TryParse(reader.GetString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var value))
            return value;
        throw new JsonException("Use a decimal string with a period as the separator.");
    }

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
}

internal static class Problems
{
    public static Task Send(HttpContext context, string code, int status) =>
        Results.Problem(statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code })
            .ExecuteAsync(context);
}
