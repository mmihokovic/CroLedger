using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CroCrap.Domain;
using CroCrap.Infrastructure;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace CroCrap.Api;

internal static class SessionEndpoints
{
    private const string Admin = "admin";
    private static readonly PasswordHasher<string> PasswordHasher = new();

    public static void MapSessions(this WebApplication app)
    {
        var route = app.MapGroup("/api/session");
        route.MapGet("", async (HttpContext http, IAntiforgery antiforgery, BusinessDirectory directory,
            InstallationMode mode, BusinessClock clock, CancellationToken ct) =>
        {
            var csrf = antiforgery.GetAndStoreTokens(http).RequestToken!;
            return new SessionState(http.User.Identity?.IsAuthenticated == true,
                await directory.IsSetupRequired(ct), mode.IsDemo, csrf, clock.Today);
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
            await SignIn(http);
            return Results.NoContent();
        }).RequireRateLimiting("admin-auth");
        route.MapPost("/login", async (LoginRequest input, HttpContext http, BusinessDirectory directory, CancellationToken ct) =>
        {
            var hash = await directory.AdminHash(ct);
            if (hash is null || input.Password.Length is < 14 or > 128 ||
                PasswordHasher.VerifyHashedPassword(Admin, hash, input.Password) == PasswordVerificationResult.Failed)
                throw new RuleViolation("wrongPassword", 401);
            await SignIn(http);
            return Results.NoContent();
        }).RequireRateLimiting("admin-auth");
        route.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).RequireAuthorization();
    }

    private static Task SignIn(HttpContext http) =>
        http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Admin), new Claim(ClaimTypes.Name, Admin)],
                CookieAuthenticationDefaults.AuthenticationScheme)));

    private sealed record SetupRequest(string SetupCode, string Password);
    private sealed record LoginRequest(string Password);
    private sealed record SessionState(bool SignedIn, bool SetupRequired, bool IsDemo, string Csrf, DateOnly Today);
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
