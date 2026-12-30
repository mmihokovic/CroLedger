using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace CroLedger.Api;

internal static class SessionEndpoints
{
    internal const string Admin = "admin";
    internal const string AdministratorPolicy = "administrator";
    private static readonly PasswordHasher<string> PasswordHasher = new();

    public static void MapSessions(this WebApplication app)
    {
        var route = app.MapGroup("/api/session");
        route.MapGet("", async (HttpContext http, IAntiforgery antiforgery, BusinessDirectory directory,
            InstallationMode mode, BusinessClock clock, TradeRegister registry, CancellationToken ct) =>
        {
            var csrf = antiforgery.GetAndStoreTokens(http).RequestToken!;
            var signedIn = http.User.Identity?.IsAuthenticated == true;
            var profile = signedIn ? await directory.GetTaxpayer(ct) : null;
            return new SessionState(signedIn, await directory.IsSetupRequired(ct), mode.IsDemo, csrf, clock.Today,
                profile?.Form ?? TaxpayerForm.Obrt, http.User.FindFirstValue(ClaimTypes.NameIdentifier) == Admin,
                signedIn && profile is null && http.User.FindFirstValue(ClaimTypes.NameIdentifier) == Admin && registry.Enabled);
        });
        route.MapPost("/setup", async (SetupRequest input, HttpContext http, SetupCode code,
            BusinessDirectory directory, CancellationToken ct) =>
        {
            if (!await directory.IsSetupRequired(ct))
                throw new RuleViolation("alreadySetUp", 409);
            if (!code.Matches(input.SetupCode))
                throw new RuleViolation("wrongSetupCode", 401);
            if (input.Password.Length is < 14 or > 128 || string.IsNullOrWhiteSpace(input.Password))
                throw new RuleViolation("passwordLength");
            await directory.SetInitialAdminHash(PasswordHasher.HashPassword(Admin, input.Password), ct);
            await SignIn(http, Admin, Admin);
            return Results.NoContent();
        }).RequireRateLimiting("admin-auth");
        route.MapPost("/login", async (LoginRequest input, HttpContext http, BusinessDirectory directory,
            CompanyAccess access, CancellationToken ct) =>
        {
            var username = input.Username?.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(username))
                username = Admin;
            if (input.Password.Length is < 14 or > 128 || username.Length > 40)
                throw new RuleViolation("wrongPassword", 401);
            var member = username == Admin ? null : await access.Find(username, ct);
            var hash = username == Admin ? await directory.AdminHash(ct) : member?.PasswordHash;
            if (hash is null || PasswordHasher.VerifyHashedPassword(username, hash, input.Password) == PasswordVerificationResult.Failed)
                throw new RuleViolation("wrongPassword", 401);
            await SignIn(http, member?.Id.ToString() ?? Admin, username);
            return Results.NoContent();
        }).RequireRateLimiting("admin-auth");
        route.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).RequireAuthorization();
    }

    public static void MapCompanyUsers(this RouteGroupBuilder api)
    {
        var route = api.MapGroup("/users").RequireAuthorization(AdministratorPolicy);
        route.MapGet("", (CompanyAccess access, CancellationToken ct) => access.Users(ct));
        route.MapPost("", (CompanyUserInput input, CompanyAccess access, CancellationToken ct) =>
        {
            if (input.Password.Length is < 14 or > 128 || string.IsNullOrWhiteSpace(input.Password))
                throw new RuleViolation("passwordLength");
            var username = CompanyAccess.Username(input.Username);
            return access.Create(username, PasswordHasher.HashPassword(username, input.Password), ct);
        });
        route.MapPost("/{id:guid}/revoke", async (Guid id, CompanyAccess access, CancellationToken ct) =>
        {
            await access.Revoke(id, ct);
            return Results.NoContent();
        });
    }

    private static Task SignIn(HttpContext http, string id, string username) =>
        http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, id), new Claim(ClaimTypes.Name, username)],
                CookieAuthenticationDefaults.AuthenticationScheme)));

    private sealed record SetupRequest(string SetupCode, string Password);
    private sealed record LoginRequest(string Password, string? Username = null);
    private sealed record SessionState(bool SignedIn, bool SetupRequired, bool IsDemo, string Csrf, DateOnly Today,
        TaxpayerForm Form, bool IsAdmin, bool TradeRegisterEnabled);
}

internal sealed class SetupCode(string stateDirectory)
{
    private readonly string _path = Path.Combine(stateDirectory, "setup-code");
    private byte[]? _value;

    public void Ensure()
    {
        Directory.CreateDirectory(stateDirectory);
        if (!File.Exists(_path))
        {
            var options = new FileStreamOptions { Access = FileAccess.Write, Mode = FileMode.CreateNew };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using var stream = new FileStream(_path, options);
            using var writer = new StreamWriter(stream);
            writer.WriteLine(RandomNumberGenerator.GetHexString(32));
        }
        var code = File.ReadAllText(_path).Trim();
        if (code.Length != 32 || !code.All(Uri.IsHexDigit))
            throw new InvalidOperationException("The administrator setup code file is malformed.");
        _value = Encoding.ASCII.GetBytes(code);
    }

    public bool Matches(string input)
    {
        if (input.Length > 64)
            return false;
        return _value is not null &&
            CryptographicOperations.FixedTimeEquals(_value, Encoding.UTF8.GetBytes(input.Trim().ToUpperInvariant()));
    }
}
