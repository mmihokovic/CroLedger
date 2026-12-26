using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

namespace CroLedger.Infrastructure;

public sealed partial class RevolutStatements(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock, ReceiptService receipts)
{
    private static readonly string[] UtcDateFormats =
        ["yyyy-MM-dd", "yyyy-MM-dd HH:mm:ssK", "yyyy-MM-dd HH:mm:ss.FFFFFFFK",
         "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];

    public async Task<RevolutImportResult> Import(RevolutStatementInput input, string actor, CancellationToken ct)
    {
        var (rows, skipped) = Parse(input.Csv, actor, clock.Now);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var taxpayer = await directory.GetTaxpayer(ct) ?? throw new RuleViolation("profileRequired", 409);
        if (taxpayer.Form != TaxpayerForm.Obrt)
            throw new RuleViolation("obrtOnly", 409);

        var keys = rows.Select(row => row.TransactionId).Distinct(StringComparer.Ordinal).ToArray();
        var existing = await db.RevolutTransactions.Where(row => keys.Contains(row.TransactionId))
            .ToDictionaryAsync(row => row.TransactionId, StringComparer.Ordinal, ct);
        var imported = 0;
        var duplicates = 0;
        foreach (var row in rows)
        {
            if (existing.TryGetValue(row.TransactionId, out var previous))
            {
                if (!SameTransaction(previous, row))
                    throw new RuleViolation("revolutTransactionConflict", 409);
                duplicates++;
                continue;
            }

            db.RevolutTransactions.Add(row);
            existing.Add(row.TransactionId, row);
            imported++;
        }

        foreach (var year in db.RevolutTransactions.Local.Where(r => db.Entry(r).State == EntityState.Added)
            .Select(r => r.ReceivedOn.Year).Distinct())
            await db.RequireOpenYear(year, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(imported, duplicates, skipped, rows.Max(row => (DateOnly?)row.ReceivedOn));
    }

    public async Task<IReadOnlyList<RevolutTransactionView>> Year(int year, CancellationToken ct)
    {
        if (year is < 2000 or > 2099)
            throw new RuleViolation("receiptYear");
        await directory.RequireObrt(ct);
        var start = new DateOnly(year, 1, 1);
        var end = start.AddYears(1);
        var rows = await db.RevolutTransactions.AsNoTracking()
            .Where(row => row.ReceivedOn >= start && row.ReceivedOn < end)
            .OrderByDescending(row => row.CompletedAt).ThenBy(row => row.TransactionId)
            .Select(row => new
            {
                Transaction = row,
                Kind = db.CurrentDecisions.Where(d => d.Currency == "GBP" && d.BankId == row.TransactionId)
                    .Select(d => d.Kind).SingleOrDefault(),
                Superseded = row.PdfIdentity != null && db.RevolutTransactions.Any(csv => csv.PdfIdentity == null &&
                    (csv.AmountGbp == row.AmountGbp || (csv.TotalGbp ?? csv.AmountGbp - Math.Abs(csv.FeeGbp)) == row.AmountGbp) &&
                    csv.CompletedAt >= row.CompletedAt &&
                    csv.CompletedAt < row.CompletedAt.AddDays(1)),
                History = db.StandaloneReceipts.Where(r => r.RevolutTransactionId == row.Id && r.ReversalId == null)
                    .Select(r => r.HistoricalInvoiceId).FirstOrDefault(),
                InvoiceId = db.Payments.Where(payment => payment.RevolutTransactionId == row.Id && payment.ReversalId == null)
                    .Select(payment => (Guid?)payment.InvoiceId).FirstOrDefault()
            }).ToListAsync(ct);
        var shares = await db.BankShares(rows.Select(r => r.Transaction.Id).ToArray(), ct);
        return rows.Select(row =>
        {
            var view = View(row.Transaction, row.InvoiceId, row.History, row.Superseded, row.Kind);
            if (!shares.TryGetValue(row.Transaction.Id, out var parts)) return view;
            var remaining = row.Transaction.AmountGbp - parts.Sum(p => p.AmountGbp);
            return view with { RemainingGbp = remaining, EligibleForMatch = false };
        }).ToArray();
    }

    public async Task<IReadOnlyList<RevolutInvoice>> Invoices(Guid id, CancellationToken ct, bool split = false)
    {
        var source = await RequireTransaction(id, ct);
        var invoices = await db.Invoices.AsNoTracking().Where(invoice => invoice.Status == InvoiceStatus.Issued &&
                invoice.Currency == "GBP" && invoice.IssueDate <= source.ReceivedOn && invoice.Total - invoice.Paid - invoice.Adjusted > 0m)
            .OrderByDescending(invoice => source.Reference != null && invoice.Number == source.Reference)
            .ThenByDescending(invoice => invoice.IssueDate).ThenBy(invoice => invoice.Number)
            .Select(invoice => new RevolutInvoice(invoice.Id, invoice.Number!, invoice.CustomerName, invoice.IssueDate!.Value,
                invoice.Total - invoice.Paid - invoice.Adjusted, source.Reference != null && invoice.Number == source.Reference)).ToListAsync(ct);
        invoices.AddRange(await db.OpenGbpHistory(source.ReceivedOn, ct));
        return invoices.Where(i => split || i.OutstandingGbp >= source.AmountGbp)
            .Select(i => i with { MatchesReference = string.Equals(i.Number, source.Reference, StringComparison.OrdinalIgnoreCase) ||
                (source.Description ?? "").Split([' ', ',', ';', ':', '\n'], StringSplitOptions.RemoveEmptyEntries)
                    .Contains(i.Number, StringComparer.OrdinalIgnoreCase) })
            .OrderByDescending(i => i.MatchesReference).ThenByDescending(i => i.OutstandingGbp == source.AmountGbp)
            .ThenByDescending(i => i.IssueDate).ThenBy(i => i.Number).ToList();
    }

    public async Task<object> Match(Guid id, RevolutMatchInput input, string actor, CancellationToken ct)
    {
        var source = await RequireTransaction(id, ct);
        if (!input.ConfirmedCustomerPayment)
            throw new RuleViolation("revolutConfirm");
        var history = await db.ActiveHistory.SingleOrDefaultAsync(h => h.Id == input.InvoiceId, ct);
        if (history != null)
            return await receipts.RecordStandalone(new(Guid.CreateVersion7(), source.ReceivedOn, ReceiptChannel.NonCash,
                "GBP", source.AmountGbp, history.Number, history.Customer, source.TransactionId, ReceiptTreatment.Turnover,
                null, input.EuroPerUnit, input.RateDate, input.RateEvidence), actor, history.Id, source.Id, ct);
        return await receipts.RecordRevolut(input.InvoiceId, source.Id, new(Guid.CreateVersion7(), source.ReceivedOn,
            source.AmountGbp, input.EuroPerUnit, input.RateDate, input.RateEvidence,
            ReceiptTreatment.Turnover, null, source.TransactionId), ct);
    }

    private async Task<RevolutTransaction> RequireTransaction(Guid id, CancellationToken ct)
    {
        await directory.RequireObrt(ct);
        var row = await db.RevolutTransactions.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new RuleViolation("revolutTransactionNotFound", 404);
        var kind = await db.CurrentDecisions.Where(d => d.Currency == "GBP" && d.BankId == row.TransactionId)
            .Select(d => d.Kind).SingleOrDefaultAsync(ct);
        return CanMatch(row, kind) ? row : throw new RuleViolation("revolutReview", 409);
    }

    internal static bool CanMatch(RevolutTransaction row, string? kind) =>
        (kind == "customer" && row.Type is ("TRANSFER" or "TOPUP") || kind == null && row.Type == "TRANSFER") &&
        row.AmountGbp > 0m &&
        row.FeeGbp == 0m && (row.TotalGbp is null || row.TotalGbp == row.AmountGbp) &&
        (row.OriginalCurrency is null or "GBP");

    private static RevolutTransactionView View(RevolutTransaction row, Guid? invoiceId, Guid? history, bool superseded, string? kind) =>
        new(row.Id, row.TransactionId, row.ReceivedOn, row.Type, row.Description, row.Reference,
            row.AmountGbp, row.FeeGbp, row.TotalGbp, !superseded && CanMatch(row, kind) && invoiceId is null && history is null, invoiceId, history);

    private static bool SameTransaction(RevolutTransaction previous, RevolutTransaction row) =>
        previous.CompletedAt == row.CompletedAt && previous.ReceivedOn == row.ReceivedOn && previous.Type == row.Type && previous.AmountGbp == row.AmountGbp &&
        previous.FeeGbp == row.FeeGbp && previous.OriginalCurrency == row.OriginalCurrency &&
        (previous.TotalGbp ?? previous.AmountGbp) == (row.TotalGbp ?? row.AmountGbp);

    private static (List<RevolutTransaction> Rows, int Skipped) Parse(string csv, string actor, DateTimeOffset now)
    {
        if (Encoding.UTF8.GetByteCount(csv) > 250_000 || csv.Contains('\0'))
            throw new RuleViolation("revolutCsv");
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(csv)));
        var statement = ParseCsv(csv, now, true);
        return (statement.Lines.Select(r => GbpRow(r, digest, actor, now)).ToList(), statement.Skipped);
    }

    private static RevolutTransaction GbpRow(StatementLine row, string digest, string actor, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(), TransactionId = row.BankId!, CompletedAt = row.Completed!.Value,
        ReceivedOn = row.Date, Type = row.Type, Description = row.Description == "" ? null : row.Description,
        Reference = row.Reference, OriginalCurrency = row.OriginalCurrency, AmountGbp = row.Amount!.Value,
        FeeGbp = row.Fee!.Value, TotalGbp = row.Total, StatementSha256 = digest, ImportedBy = actor, ImportedAt = now
    };

    private static DateOnly ReceiptDay(DateTimeOffset utc, string completed, string zagreb)
    {
        var day = BusinessClock.DateOn(utc);
        if (zagreb == "") return day;
        // A date-only UTC export loses the time needed to determine local midnight.
        if (!DateOnly.TryParseExact(zagreb, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local) ||
            local != day && (completed.Length != 10 || local.DayNumber != day.DayNumber + 1))
            throw new RuleViolation("revolutDate");
        return local;
    }

    private static bool ExchangePair(StatementLine a, StatementLine b) =>
        a.Type == "EXCHANGE" && b.Type == "EXCHANGE" && a.Currency != b.Currency &&
        a.OriginalCurrency == b.Currency && b.OriginalCurrency == a.Currency &&
        a.Completed == b.Completed && a.Date == b.Date && Math.Sign(a.Net) == -Math.Sign(b.Net) && a.Net != 0;

    private static string CsvDelimiter(string csv)
    {
        // Only separators outside quoted header fields count. Escaped quotes occur in pairs.
        var quoted = false;
        foreach (var c in csv)
        {
            if (c == '"') quoted = !quoted;
            if (quoted) continue;
            if (c is ',' or ';') return c.ToString();
            if (c is '\r' or '\n') break;
        }
        throw new RuleViolation("revolutCsv");
    }

    internal static ParsedStatement ParseCsv(string csv, DateTimeOffset now, bool legacy = false)
    {
        if (csv.Contains('\0')) throw new RuleViolation("revolutCsv");
        csv = csv.TrimStart('\uFEFF').TrimStart('\r', '\n');
        using var parser = new TextFieldParser(new StringReader(csv)) { TrimWhiteSpace = false };
        parser.SetDelimiters(CsvDelimiter(csv));

        try
        {
            var header = parser.ReadFields() ?? throw new RuleViolation("revolutCsv");
            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < header.Length; index++)
                if (!columns.TryAdd(header[index].Trim(), index))
                    throw new RuleViolation("revolutCsv");

            var timestamp = RequiredColumn("Date completed (UTC)", "Completed Date (UTC)");
            var localDate = OptionalColumn("Date completed (Europe/Zagreb)");
            var transaction = RequiredColumn("ID", "Transaction ID");
            var type = RequiredColumn("Type");
            var currency = RequiredColumn("Payment currency", "Currency");
            var amount = RequiredColumn("Amount");
            var fee = RequiredColumn("Fee");
            int? state = OptionalColumn("State");
            int? total = OptionalColumn("Total amount");
            int? feeCurrency = OptionalColumn("Fee currency");
            int? original = OptionalColumn("Orig currency");
            int? description = OptionalColumn("Description");
            int? reference = OptionalColumn("Reference");

            var balance = OptionalColumn("Balance", "Running balance");
            var account = OptionalColumn("Account");
            var accounts = new Dictionary<string, string>();
            var rows = new List<StatementLine>();
            var seen = new Dictionary<(string Id, string Currency), StatementLine>();
            var mirroredFees = new Dictionary<(string Id, string Currency), decimal>();
            var skipped = 0;
            while (!parser.EndOfData)
            {
                if (rows.Count + skipped == (legacy ? 1000 : 3000) || parser.ReadFields() is not { } fields || fields.Length != header.Length)
                    throw new RuleViolation("revolutCsv");
                var completed = Cell(fields, timestamp);
                if (state is { } status
                    ? !string.Equals(Cell(fields, status), "COMPLETED", StringComparison.OrdinalIgnoreCase)
                    : completed.Length == 0)
                {
                    skipped++;
                    continue;
                }

                var code = Cell(fields, currency).ToUpperInvariant();
                if (code is not ("GBP" or "EUR" or "USD") || legacy && code != "GBP")
                    throw new RuleViolation("revolutGbp");
                if (!DateTimeOffset.TryParseExact(completed, UtcDateFormats, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out var utc) || utc.Offset != TimeSpan.Zero ||
                        utc.Year < 2000)
                    throw new RuleViolation("revolutDate");

                // PostgreSQL persists timestamps at microsecond precision.
                utc = utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));
                var kind = Validation.Require(Cell(fields, type), 50, "revolutCsv").ToUpperInvariant();
                var feeAmount = Amount(Cell(fields, fee));
                var feeUnit = Cell(fields, feeCurrency).ToUpperInvariant();
                var key = Validation.Require(Cell(fields, transaction), 100, "revolutCsv");
                var bankId = Guid.TryParse(key, out var uuid) ? uuid.ToString() : key;
                if (feeAmount != 0m && feeCurrency.HasValue && feeUnit != code)
                {
                    // A combined export repeats the fee on the opposite leg. Require the actual charge.
                    if (legacy || kind != "EXCHANGE" ||
                        !mirroredFees.TryAdd((bankId, feeUnit), feeAmount) && mirroredFees[(bankId, feeUnit)] != feeAmount)
                        throw new RuleViolation("revolutGbp");
                    feeAmount = 0m;
                }
                var wallet = Cell(fields, account);
                if (!legacy && !accounts.TryAdd(code, wallet) && accounts[code] != wallet)
                    throw new RuleViolation("statementAccount");
                var gross = Amount(Cell(fields, amount));
                var net = Cell(fields, total) is { Length: > 0 } totalValue ? Amount(totalValue) : (decimal?)null;
                if (!legacy && net.HasValue && net != gross - Math.Abs(feeAmount))
                    throw new RuleViolation("statementBalance");
                var after = Cell(fields, balance) is { Length: > 0 } value ? Amount(value) : (decimal?)null;
                if (key.StartsWith("PDF-", StringComparison.Ordinal) && key.Length == 68)
                    throw new RuleViolation("revolutCsv");
                var day = ReceiptDay(utc, completed, Cell(fields, localDate));
                if (day > BusinessClock.DateOn(now)) throw new RuleViolation("revolutDate");
                var line = new StatementLine(rows.Count + skipped + 2, day, code, kind,
                    Validation.Optional(Cell(fields, description), 250, "revolutCsv") ?? "",
                    net ?? gross - Math.Abs(feeAmount), after, bankId, gross, feeAmount,
                    Validation.Optional(Cell(fields, reference), 250, "revolutCsv"), utc,
                    Validation.Optional(Cell(fields, original), 3, "revolutCsv")?.ToUpperInvariant(), net);
                if (!legacy && !seen.TryAdd((bankId, code), line))
                {
                    if (seen[(bankId, code)] != (line with { Page = seen[(bankId, code)].Page }))
                        throw new RuleViolation("revolutTransactionConflict", 409);
                    skipped++;
                    continue;
                }
                rows.Add(line);
            }

            if (rows.Count + skipped == 0) throw new RuleViolation("revolutCsv");
            foreach (var group in seen.Values.GroupBy(r => r.BankId))
                if (group.Count() > 1 && (group.Count() != 2 || !ExchangePair(group.First(), group.Last())))
                    throw Conflict();
            foreach (var (key, charge) in mirroredFees)
                if (!seen.TryGetValue(key, out var charged) || charged.Fee != charge)
                    throw new RuleViolation("revolutGbp");
            return new(rows, legacy ? [] : CsvBalances(rows), skipped);

            int RequiredColumn(string name, string? alias = null) =>
                OptionalColumn(name, alias) ?? throw new RuleViolation("revolutCsv");

            int? OptionalColumn(string name, string? alias = null)
            {
                int? column = columns.TryGetValue(name, out var index) ? index : null;
                if (alias == null || !columns.TryGetValue(alias, out var alternative)) return column;
                if (column.HasValue) throw new RuleViolation("revolutCsv");
                return alternative;
            }
        }
        catch (MalformedLineException)
        {
            throw new RuleViolation("revolutCsv");
        }
    }

    private static List<StatementBalance> CsvBalances(List<StatementLine> rows)
    {
        var balances = new List<StatementBalance>();
        foreach (var group in rows.GroupBy(r => r.Currency))
        {
            var list = group.ToList();
            var incoming = list.Sum(r => Math.Max(0, r.Net));
            var outgoing = list.Sum(r => Math.Max(0, -r.Net));
            if (list.All(r => r.Balance == null))
            {
                balances.Add(new(group.Key, null, incoming, outgoing, null));
                continue;
            }
            bool Consistent() => list.All(r => r.Balance != null) && list.Zip(list.Skip(1))
                .All(pair => pair.First.Completed <= pair.Second.Completed &&
                    pair.First.Balance + pair.Second.Net == pair.Second.Balance);
            if (!Consistent()) list.Reverse();
            if (!Consistent()) throw new RuleViolation("statementBalance");
            balances.Add(new(group.Key, list[0].Balance - list[0].Net, incoming, outgoing, list[^1].Balance));
        }
        return balances;
    }

    private static string Cell(string[] row, int? index) => index is { } position ? row[position].Trim() : "";

    private static decimal Amount(string text) => decimal.TryParse(text,
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) &&
        DoubleEntry.IsMoney(amount) ? amount : throw new RuleViolation("revolutCsv");
}
