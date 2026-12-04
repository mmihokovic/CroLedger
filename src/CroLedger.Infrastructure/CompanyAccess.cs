using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record CompanyCredentials(Guid Id, string Username, string PasswordHash);

public sealed class CompanyAccess(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock)
{
    public async Task<IReadOnlyList<CompanyUserView>> Users(CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return await db.CompanyUsers.OrderBy(row => row.Username)
            .Select(row => new CompanyUserView(row.Id, row.Username, row.RevokedAt == null)).ToListAsync(ct);
    }

    public static string Username(string? input)
    {
        var username = input?.Trim().ToLowerInvariant();
        if (username is null or "admin" || username.Length is < 3 or > 40 ||
            !username.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-'))
            throw new RuleViolation("companyUsername");
        return username;
    }

    public async Task<CompanyUserView> Create(string username, string hash, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        if (await db.CompanyUsers.AnyAsync(row => row.Username == username, ct))
            throw new RuleViolation("companyUserExists", 409);
        var user = new CompanyUser { Id = Guid.CreateVersion7(), Username = username, PasswordHash = hash };
        db.CompanyUsers.Add(user);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(user.Id, user.Username, true);
    }

    public async Task Revoke(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var user = await db.CompanyUsers.FindAsync([id], ct) ?? throw new RuleViolation("companyUserNotFound", 404);
        user.RevokedAt ??= clock.Now;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public Task<CompanyCredentials?> Find(string username, CancellationToken ct) =>
        db.CompanyUsers.Where(row => row.Username == username && row.RevokedAt == null)
            .Select(row => new CompanyCredentials(row.Id, row.Username, row.PasswordHash)).SingleOrDefaultAsync(ct);

    public Task<bool> IsActive(Guid id, CancellationToken ct) =>
        db.CompanyUsers.AnyAsync(row => row.Id == id && row.RevokedAt == null, ct);
}
