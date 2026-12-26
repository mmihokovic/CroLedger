using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

internal sealed class BankDecision
{
    public Guid Id { get; init; }
    public required string Identity { get; init; }
    public required string Currency { get; init; }
    public required string BankId { get; init; }
    public required string Kind { get; init; }
    public string? Pair { get; init; }
    public required string Evidence { get; init; }
    public required string Actor { get; init; }
    public DateTimeOffset SavedAt { get; init; }
    public DateTimeOffset? Superseded { get; set; }
}

public sealed partial class CroLedgerDb
{
    internal DbSet<BankDecision> BankDecisions => Set<BankDecision>();
    internal IQueryable<BankDecision> CurrentDecisions => BankDecisions.Where(d => d.Superseded == null);
}

public sealed record BankReviewInput(string Identity, string Kind, string Evidence, string? Pair, bool Confirmed, Guid? Version, Guid? PairVersion = null);
public sealed record BankItem(string Identity, string Account, StatementLine Line, Guid? Version,
    string? Kind, string? Evidence, string? Pair, Guid? RefundInvoiceId);

public sealed partial class RevolutStatements
{
    public async Task<List<BankItem>> ReviewItems(int year, CancellationToken ct)
    {
        if (year is < 2000 or > 2099) throw new RuleViolation("receiptYear");
        var owner = await directory.RequireObrtProfile(ct);
        var rows = await (from e in db.StatementEntries.AsNoTracking()
                          join a in db.Statements on e.ArchiveId equals a.Id
                          join d in db.CurrentDecisions on e.Identity equals d.Identity into decisions
                          from d in decisions.DefaultIfEmpty()
                          where e.Format == "csv" && a.Oib == owner.Oib && e.On.Year >= year - 1 && e.On.Year <= year
                          orderby e.On descending, e.Identity
                          select new { e.Identity, e.Account, e.Data, Decision = d,
                              Refund = db.ActiveAdjustments.Where(a => a.Entry == e.Identity)
                                  .Select(a => (Guid?)a.InvoiceId).FirstOrDefault() }).ToListAsync(ct);
        return rows.Select(e => new BankItem(e.Identity, e.Account, BusinessDirectory.FromJson<StatementLine>(e.Data),
            e.Decision?.Id, e.Decision?.Kind, e.Decision?.Evidence, e.Decision?.Pair, e.Refund))
            .Where(item => item.Line.Date.Year == year).ToList();
    }

    public async Task<Guid> ReviewBank(BankReviewInput input, string actor, CancellationToken ct)
    {
        static RuleViolation Invalid() => new("bankReviewInvalid", 409);
        if (!input.Confirmed || input.Kind is not ("customer" or "own" or "exchange" or "review") ||
            input.Pair == input.Identity || input.Pair != null && input.Kind is not ("own" or "exchange")) throw Invalid();
        var evidence = Validation.Require(input.Evidence, 250, "bankReviewInvalid");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var owner = await directory.RequireObrtProfile(ct);
        async Task<(StatementEntry Entry, StatementLine Line, BankDecision? Current)> Load(string key)
        {
            var entry = await db.StatementEntries.SingleOrDefaultAsync(e => e.Identity == key && e.Format == "csv" &&
                db.Statements.Any(a => a.Id == e.ArchiveId && a.Oib == owner.Oib), ct) ?? throw Invalid();
            var line = BusinessDirectory.FromJson<StatementLine>(entry.Data);
            if (line.BankId == null || await db.ActiveAdjustments.AnyAsync(a => a.Entry == key, ct)) throw Invalid();
            await db.RequireOpenYear(line.Date.Year, ct);
            if (line.Currency == "GBP")
            {
                var bank = await db.RevolutTransactions.SingleAsync(t => t.TransactionId == line.BankId, ct);
                await db.CheckBankAllocation(bank.Id, ct, reviewing: true);
            }
            return (entry, line, await db.CurrentDecisions.SingleOrDefaultAsync(d => d.Identity == key, ct));
        }
        var (entry, line, current) = await Load(input.Identity);
        if (current?.Id != input.Version || current?.Pair != null && input.Kind != "review") throw Invalid();
        if (input.Kind == "customer" && (line.Currency != "GBP" || line.Amount is not > 0 ||
            line.Type is not ("TRANSFER" or "TOPUP") || line.OriginalCurrency is not (null or "GBP"))) throw Invalid();
        if (input.Kind == "exchange" && line.Type != "EXCHANGE" ||
            input.Kind == "own" && line.Type is not ("TRANSFER" or "TOPUP")) throw Invalid();

        var now = clock.Now.ToUniversalTime();
        Guid Add(string identity, StatementLine row, string? pair)
        {
            var id = Guid.CreateVersion7();
            db.BankDecisions.Add(new() { Id = id, Identity = identity, Currency = row.Currency, BankId = row.BankId!,
                Kind = input.Kind, Pair = pair, Evidence = evidence, Actor = actor, SavedAt = now });
            return id;
        }
        if (current != null) current.Superseded = now;
        var other = input.Pair ?? current?.Pair;
        if (other != null)
        {
            var (peer, opposite, prior) = await Load(other);
            if (current?.Pair != null)
            {
                if (prior?.Pair != input.Identity) throw Invalid();
            }
            else
            {
                if (prior?.Id != input.PairVersion || prior?.Pair != null || prior != null && prior.Kind != "review" && prior.Kind != input.Kind) throw Invalid();
                if (line.Date.Year != opposite.Date.Year) throw Invalid();
                if (input.Kind == "exchange" ? line.BankId != opposite.BankId || !ExchangePair(line, opposite) :
                    entry.Account == peer.Account || line.Currency != opposite.Currency ||
                    opposite.Type is not ("TRANSFER" or "TOPUP") || line.Amount is null or 0 || line.Amount != -opposite.Amount)
                    throw Invalid();
            }
            if (prior != null) prior.Superseded = now;
            await db.SaveChangesAsync(ct);
            Add(other, opposite, input.Pair == null ? null : input.Identity);
        }
        else if (current != null) await db.SaveChangesAsync(ct);
        var version = Add(input.Identity, line, input.Pair);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return version;
    }
}
