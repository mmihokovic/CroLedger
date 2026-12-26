using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record RevolutFileInput(AttachmentInput File, string Account, DateOnly? From = null, DateOnly? To = null);
public sealed record ConfirmStatement(RevolutFileInput Input, string Review, bool Confirmed);
public sealed record ReviewedLine(StatementLine Line, string Status);
public sealed record StatementPreview(string Digest, string Account, string Format, List<StatementBalance> Balances,
    List<ReviewedLine> Rows, int Skipped, int Added, int Duplicates, int Linked, string Review, DateOnly? From = null, DateOnly? To = null);
public sealed record StatementFile(Guid Id, string Name, string Account, string Digest, DateTimeOffset SavedAt, string Actor);

public sealed partial class RevolutStatements
{
    private static RuleViolation Conflict() => new("revolutTransactionConflict", 409);
    private static string Hash(object value) => ClifReader.Digest(JsonSerializer.SerializeToUtf8Bytes(value));
    private static string MoneyText(decimal? value) => value?.ToString("0.00", CultureInfo.InvariantCulture) ?? "";
    private static DateOnly BankDay(StatementLine r) => r.Completed.HasValue
        ? DateOnly.FromDateTime(r.Completed.Value.UtcDateTime) : r.Date;

    private (string Account, string Digest, string Format, ParsedStatement Parsed) Extract(RevolutFileInput input, CancellationToken ct)
    {
        if (input?.File is not { Content.Length: > 0 and <= 1_000_000, Name.Length: > 0 and <= 200 } file ||
            file.Name.Any(c => char.IsControl(c) || c is '/' or '\\' or ':')) throw new RuleViolation("statementFile");
        var account = Validation.Require(input.Account, 80, "statementAccount").ToUpperInvariant();
        var format = Path.GetExtension(file.Name).TrimStart('.').ToLowerInvariant();
        ParsedStatement parsed;
        try
        {
            parsed = format switch
            {
                "mt940" => Mt940.Read(new UTF8Encoding(false, true).GetString(file.Content), account),
                "pdf" => RevolutPdf.Read(file.Content, ct),
                "csv" => ParseCsv(new UTF8Encoding(false, true).GetString(file.Content), clock.Now),
                _ => throw new RuleViolation("statementFile")
            };
        }
        catch (DecoderFallbackException) { throw new RuleViolation("revolutCsv"); }
        if (parsed.Lines.Any(r => r.Date.Year < 2000 || r.Date > clock.Today)) throw new RuleViolation("revolutDate");
        if (input.From.HasValue != input.To.HasValue || input.From > input.To || input.From?.Year < 2000 ||
            input.To > clock.Today || parsed.Lines.Any(r => BankDay(r) < input.From || BankDay(r) > input.To) ||
            format == "mt940" && (input.From != parsed.From || input.To != parsed.To))
            throw new RuleViolation("coverageInvalid");
        if (format == "mt940") account = "MT940:" + account;
        else if (account.StartsWith("MT940:", StringComparison.Ordinal)) throw new RuleViolation("statementAccount");
        parsed = parsed with { From = input.From, To = input.To };
        return (account, ClifReader.Digest(file.Content), format, parsed);
    }

    public async Task<StatementPreview> Preview(RevolutFileInput input, CancellationToken ct)
    {
        await directory.RequireObrt(ct);
        var source = Extract(input, ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        return (await Inspect(source, Guid.Empty, "", ct)).Preview;
    }

    private async Task<(StatementPreview Preview, List<StatementEntry> Entries, List<RevolutTransaction> Gbp)> Inspect(
        (string Account, string Digest, string Format, ParsedStatement Parsed) source, Guid archive, string actor, CancellationToken ct)
    {
        var (account, digest, format, parsed) = source;
        if (await db.Statements.AnyAsync(s => s.Digest == digest && s.Account != account, ct))
            throw new RuleViolation("statementAccountConflict", 409);
        var rows = new List<ReviewedLine>();
        var fresh = new List<StatementEntry>();
        var gbp = new List<RevolutTransaction>();
        var ids = parsed.Lines.Where(r => r.BankId != null).Select(r => r.BankId!).ToArray();
        var known = await db.RevolutTransactions.AsNoTracking().Where(r => ids.Contains(r.TransactionId))
            .ToDictionaryAsync(r => r.TransactionId, ct);
        var from = parsed.Lines.Select(BankDay).DefaultIfEmpty(clock.Today).Min();
        var to = parsed.Lines.Select(BankDay).DefaultIfEmpty(clock.Today).Max();
        var existingGbp = new HashSet<(DateOnly Day, decimal Amount)>();
        if (format == "pdf" && parsed.Lines.Any(r => r.Currency == "GBP"))
        {
            var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var priorGbp = await db.RevolutTransactions.AsNoTracking().Where(r => r.CompletedAt >= start && r.CompletedAt < end)
                .Select(r => new { r.CompletedAt, r.AmountGbp, r.TotalGbp, r.FeeGbp }).ToListAsync(ct);
            foreach (var row in priorGbp)
                existingGbp.Add((DateOnly.FromDateTime(row.CompletedAt.UtcDateTime),
                    row.TotalGbp ?? row.AmountGbp - Math.Abs(row.FeeGbp)));
        }
        // Preserve the original bank key for the first leg, including archives created before O05.9.
        static string SecondLeg(string id) => Hash(new { id, leg = 2 });
        string BankKey(string id) => format == "mt940" ? Hash(new { format, account, id }) : Hash(new { id });
        var bankKeys = ids.SelectMany(id => new[] { BankKey(id), SecondLeg(id) }).ToArray();
        var prior = await db.StatementEntries.AsNoTracking().Where(e => bankKeys.Contains(e.Identity) ||
            e.Account == account && e.On >= from && e.On <= to).ToListAsync(ct);
        var keys = prior.ToDictionary(e => e.Identity);
        var days = prior.ToLookup(e => (e.Currency, e.On, e.Format));
        var occurrences = new Dictionary<string, int>();
        var incoming = parsed.Lines.ToLookup(r => (r.Currency, Day: BankDay(r)));
        foreach (var group in incoming)
        {
            if (format != "pdf") continue;
            var saved = days[(group.Key.Currency, group.Key.Day, "pdf")];
            if (saved.Any() && saved.Count() != group.Count()) throw new RuleViolation("statementOverlap", 409);
        }
        foreach (var line in parsed.Lines)
        {
            var day = BankDay(line);
            var fingerprint = Hash(new { account, day, line.Currency, line.Type, net = MoneyText(line.Net),
                balance = format == "pdf" ? MoneyText(line.Balance) : null, line.Completed, amount = MoneyText(line.Amount),
                fee = MoneyText(line.Fee), line.OriginalCurrency, description = format == "pdf" ? line.Description : null });
            var index = occurrences.GetValueOrDefault(fingerprint);
            occurrences[fingerprint] = index + 1;
            var key = line.BankId is { } id ? BankKey(id) : Hash(new { fingerprint, index });
            if (line.BankId != null && keys.TryGetValue(key, out var first) && first.Currency != line.Currency)
            {
                if (first.Account != account || !ExchangePair(BusinessDirectory.FromJson<StatementLine>(first.Data), line))
                    throw Conflict();
                key = SecondLeg(line.BankId);
            }
            var status = "new";
            if (keys.TryGetValue(key, out var existing))
            {
                if (existing.Fingerprint != fingerprint ||
                    line.BankId != null && BusinessDirectory.FromJson<StatementLine>(existing.Data).Date != line.Date ||
                    existing.Balance != null && line.Balance != null && existing.Balance != line.Balance) throw Conflict();
                status = "duplicate";
            }
            else
            {
                if (format == "pdf" && days[(line.Currency, day, "pdf")].Any())
                    throw new RuleViolation("statementOverlap", 409);
                // Keep both pieces of evidence when one format has no provider ID.
                // PDF admission requires separate confirmation of identity and local date.
                var other = days[(line.Currency, day, format == "pdf" ? "csv" : "pdf")];
                if (other.Any(e => e.Net == line.Net) ||
                    line.Currency == "GBP" && existingGbp.Contains((day, line.Net))) status = "overlap";
                var entry = new StatementEntry { ArchiveId = archive, Identity = key, Fingerprint = fingerprint,
                    Account = account, Currency = line.Currency, Format = format, On = day, Net = line.Net,
                    Balance = line.Balance, Data = JsonSerializer.Serialize(line) };
                fresh.Add(entry);
                keys.Add(key, entry);
            }
            if (format != "mt940" && line.BankId is { } bankId)
            {
                if (!known.TryGetValue(bankId, out var previous))
                {
                    if (line.Currency == "GBP") gbp.Add(GbpRow(line, digest, actor, clock.Now));
                }
                else if (line.Currency == "GBP")
                {
                    if (!SameTransaction(previous, GbpRow(line, digest, actor, clock.Now))) throw Conflict();
                    status = "duplicate";
                }
                else
                {
                    // Legacy GBP imports may have no statement entry to compare against.
                    var sterling = new StatementLine(0, previous.ReceivedOn, "GBP", previous.Type, "",
                        previous.TotalGbp ?? previous.AmountGbp - Math.Abs(previous.FeeGbp), null,
                        Completed: previous.CompletedAt, OriginalCurrency: previous.OriginalCurrency);
                    if (!ExchangePair(sterling, line)) throw Conflict();
                }
            }
            rows.Add(new(line, status));
        }
        foreach (var year in rows.Where(r => r.Status != "duplicate").Select(r => r.Line.Date.Year).Distinct())
            await db.RequireOpenYear(year, ct);
        var review = Hash(new { account, digest, parsed.From, parsed.To, rows, linked = gbp.Count });
        return (new(digest, account, format, parsed.Balances, rows, parsed.Skipped,
            rows.Count(r => r.Status == "new"), rows.Count(r => r.Status == "duplicate"), gbp.Count, review, parsed.From, parsed.To), fresh, gbp);
    }

    public async Task<Guid> Confirm(ConfirmStatement command, string actor, CancellationToken ct)
    {
        if (!command.Confirmed) throw new RuleViolation("statementConfirm");
        await directory.RequireObrt(ct);
        var source = Extract(command.Input, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var owner = await directory.RequireObrtProfile(ct);
        var saved = await db.Statements.AsNoTracking().Where(s => s.Oib == owner.Oib && s.Digest == source.Digest)
            .Select(s => new { s.Id, s.Account, s.Snapshot }).SingleOrDefaultAsync(ct);
        if (saved != null)
        {
            var prior = BusinessDirectory.FromJson<StatementPreview>(saved.Snapshot);
            if (saved.Account != source.Account || prior.From != source.Parsed.From || prior.To != source.Parsed.To)
                throw Conflict();
            return saved.Id;
        }
        var id = Guid.CreateVersion7();
        var result = await Inspect(source, id, actor, ct);
        if (command.Review != result.Preview.Review) throw new RuleViolation("statementChanged", 409);
        db.Statements.Add(new() { Id = id, Oib = owner.Oib, Name = command.Input.File.Name,
            Original = command.Input.File.Content, Digest = source.Digest, Account = source.Account,
            Snapshot = JsonSerializer.Serialize(result.Preview), Actor = actor, SavedAt = clock.Now });
        db.StatementEntries.AddRange(result.Entries);
        db.RevolutTransactions.AddRange(result.Gbp);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return id;
    }

    public async Task<List<StatementFile>> Archives(int page, CancellationToken ct)
    {
        var owner = await directory.RequireObrtProfile(ct);
        return await db.Statements.AsNoTracking().Where(a => a.Oib == owner.Oib)
            .OrderByDescending(a => a.SavedAt).ThenBy(a => a.Id).Skip((BusinessDirectory.PageNumber(page) - 1) * 20).Take(20)
            .Select(a => new StatementFile(a.Id, a.Name, a.Account, a.Digest, a.SavedAt, a.Actor)).ToListAsync(ct);
    }

    public async Task<(AttachmentInput File, StatementPreview View)> Archive(Guid id, CancellationToken ct)
    {
        var owner = await directory.RequireObrtProfile(ct);
        var a = await db.Statements.AsNoTracking().SingleOrDefaultAsync(a => a.Oib == owner.Oib && a.Id == id, ct)
            ?? throw new RuleViolation("clifMissing", 404);
        if (ClifReader.Digest(a.Original) != a.Digest) throw new RuleViolation("archiveIntegrity", 409);
        return (new(a.Name, a.Original), BusinessDirectory.FromJson<StatementPreview>(a.Snapshot));
    }
}
