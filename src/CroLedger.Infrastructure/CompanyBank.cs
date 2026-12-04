using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

namespace CroLedger.Infrastructure;

public sealed partial class CompanyLedger
{
    public async Task<StatementView> ImportStatement(StatementInput input, string actor, CancellationToken ct)
    {
        var reference = Validation.Require(input.Reference, 100, "bookReference");
        if (!DoubleEntry.IsMoney(input.OpeningBalance) || !DoubleEntry.IsMoney(input.ClosingBalance))
            throw new RuleViolation("bookAmounts");
        var id = Guid.CreateVersion7();
        var lines = ParseStatement(id, input.Csv);
        if (input.OpeningBalance + lines.Sum(line => line.Amount) != input.ClosingBalance)
            throw new RuleViolation("statementBalance");
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(input.Csv)));
        var firstDate = lines.Min(line => line.Date);
        var lastDate = lines.Max(line => line.Date);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        await RequireBookDate(firstDate, ct);
        if (lastDate > clock.Today)
            throw new RuleViolation("bookDate");
        var existing = await db.BankStatements.Include(row => row.Lines)
            .FirstOrDefaultAsync(row => row.Reference == reference || row.CsvSha256 == digest, ct);
        if (existing is not null)
        {
            if (existing.Reference != reference || existing.CsvSha256 != digest ||
                existing.OpeningBalance != input.OpeningBalance || existing.ClosingBalance != input.ClosingBalance)
                throw new RuleViolation("statementConflict", 409);
            return View(existing);
        }
        var keys = lines.Select(line => line.TransactionId).ToArray();
        if (await db.BankLines.AnyAsync(row => keys.Contains(row.TransactionId), ct))
            throw new RuleViolation("duplicateBankLine", 409);

        var previous = await db.BankStatements.OrderByDescending(row => row.Sequence).FirstOrDefaultAsync(ct);
        var openingBalance = previous?.ClosingBalance ?? await db.JournalLines
            .Where(row => row.Entry.Kind == EntryKind.Opening && row.Account == Bank)
            .SumAsync(row => row.Debit - row.Credit, ct);
        if (input.OpeningBalance != openingBalance || (previous is not null && firstDate < previous.LastDate))
            throw new RuleViolation("statementContinuity", 409);

        var statement = new CompanyBankStatement
        {
            Id = id, Sequence = (previous?.Sequence ?? 0) + 1, Reference = reference, FirstDate = firstDate, LastDate = lastDate,
            OpeningBalance = input.OpeningBalance, ClosingBalance = input.ClosingBalance, Csv = input.Csv, CsvSha256 = digest,
            ImportedBy = actor, ImportedAt = clock.Now, Lines = lines
        };
        db.BankStatements.Add(statement);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(statement);
    }

    public async Task<IReadOnlyList<StatementSummary>> Statements(CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return await db.BankStatements.OrderByDescending(row => row.Sequence).Select(row =>
            new StatementSummary(row.Id, row.Reference, row.FirstDate, row.LastDate, row.OpeningBalance, row.ClosingBalance,
                row.Lines.Count, row.Lines.Count(line => line.EntryId != null),
                row.Lines.Where(line => line.EntryId != null).Sum(line => line.Amount))).ToListAsync(ct);
    }

    public async Task<StatementView> Statement(Guid id, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        var record = await db.BankStatements.AsNoTracking().Include(row => row.Lines).SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new RuleViolation("statementNotFound", 404);
        return View(record);
    }

    public async Task<string> StatementCsv(Guid id, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return await db.BankStatements.Where(row => row.Id == id).Select(row => row.Csv).SingleOrDefaultAsync(ct)
            ?? throw new RuleViolation("statementNotFound", 404);
    }

    public async Task<LedgerEntryView> Match(Guid id, BankMatchInput input, string actor, CancellationToken ct)
    {
        var note = Validation.Optional(input.Note, 250, "bookDescription");
        var offset = Validation.Optional(input.OffsetAccount, 12, "bookAccount");
        if (input.Allocations.Count > 200 || input.Allocations.Any(row => row is null ||
            row.DocumentAmount <= 0m || row.EuroAmount <= 0m || !DoubleEntry.IsMoney(row.DocumentAmount) || !DoubleEntry.IsMoney(row.EuroAmount)))
            throw new RuleViolation("allocationAmount");
        var allocations = input.Allocations.OrderBy(row => row.ItemId).ToArray();
        if (allocations.Select(row => row.ItemId).Distinct().Count() != allocations.Length ||
            (allocations.Length == 0) != (offset is not null))
            throw new RuleViolation("bankAllocation");
        var matchJson = JsonSerializer.Serialize(new BankMatchInput(allocations, offset, note));

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var bankLine = await db.BankLines.FindAsync([id], ct) ?? throw new RuleViolation("bankLineNotFound", 404);
        if (bankLine.EntryId is { } entryId)
        {
            var previous = BusinessDirectory.FromJson<BankMatchInput>(bankLine.MatchJson!);
            if (previous.OffsetAccount != offset || previous.Note != note || !previous.Allocations.SequenceEqual(allocations))
                throw new RuleViolation("bankAlreadyPosted", 409);
            return View(await GetEntry(entryId, ct));
        }
        await RequireBookDate(bankLine.Date, ct);
        var lines = new List<BookLine> { BookLine.FromAmount(Bank, bankLine.Amount) };
        if (offset is not null)
        {
            if (note is null)
                throw new RuleViolation("bookDescription");
            lines.Add(BookLine.FromAmount(await RequireGeneralAccount(offset, ct), -bankLine.Amount));
        }
        else
        {
            if (allocations.Sum(row => row.EuroAmount) != Math.Abs(bankLine.Amount))
                throw new RuleViolation("bankAllocation");
            var statement = await db.BankStatements.Where(row => row.Id == bankLine.StatementId)
                .Select(row => row.Reference).SingleAsync(ct);
            foreach (var allocation in allocations)
                await SettleItem(bankLine, statement, allocation, lines, ct);
        }

        var entry = AddEntry(EntryKind.Bank, id, bankLine.Date, bankLine.TransactionId, note ?? bankLine.Reference, actor, lines);
        bankLine.EntryId = entry.Id;
        bankLine.MatchJson = matchJson;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(entry);
    }

    private async Task SettleItem(CompanyBankLine line, string statement, AllocationInput allocation,
        List<BookLine> lines, CancellationToken ct)
    {
        var kind = line.Amount > 0m ? OpenItemKind.Receivable : OpenItemKind.Payable;
        var item = await db.OpenItems.FindAsync([allocation.ItemId], ct) ?? throw new RuleViolation("openItemNotFound", 404);
        if (item.Kind != kind || item.DocumentDate > line.Date || item.AccountingDate > line.Date || item.SettledThrough > line.Date ||
            (item.Currency == "EUR" && allocation.DocumentAmount != allocation.EuroAmount))
            throw new RuleViolation("bankAllocation");
        var carrying = DoubleEntry.CarryingAmount(item.Amount, item.OriginalEuro, item.OpenAmount, item.OpenEuro, allocation.DocumentAmount);
        var direction = line.Amount > 0m ? 1m : -1m;
        if (carrying != 0m)
            lines.Add(BookLine.FromAmount(kind == OpenItemKind.Receivable ? Receivables : Payables, -direction * carrying, item.Id));
        var fx = direction * (carrying - allocation.EuroAmount);
        if (fx != 0m)
            lines.Add(BookLine.FromAmount(fx < 0m ? FxGain : FxLoss, fx, item.Id));

        item.OpenAmount -= allocation.DocumentAmount;
        item.OpenEuro -= carrying;
        item.SettledThrough = line.Date;
        if (item.InvoiceId is { } invoiceId)
        {
            var invoice = await db.Invoices.FindAsync([invoiceId], ct) ?? throw new RuleViolation("invoiceNotFound", 404);
            var foreign = item.Currency != "EUR";
            var rate = foreign ? decimal.Round(allocation.EuroAmount / allocation.DocumentAmount, 8, MidpointRounding.AwayFromZero) : 1m;
            if (!Money.IsValidEuroRate(rate))
                throw new RuleViolation("rateRequired");
            ReceiptService.AddPayment(db, invoice, new()
            {
                Id = Guid.CreateVersion7(), InvoiceId = invoiceId, BankReference = line.TransactionId, ReceivedOn = line.Date,
                Amount = allocation.DocumentAmount, EuroPerUnit = rate, EuroAmount = allocation.EuroAmount,
                RateDate = foreign ? line.Date : null, RateEvidence = foreign ? $"{statement} / {line.TransactionId}" : null,
                Treatment = ReceiptTreatment.Excluded, ExclusionReason = "Dvojno knjigovodstvo", RecordedAt = clock.Now
            });
        }
    }

    private static List<CompanyBankLine> ParseStatement(Guid statementId, string csv)
    {
        if (Encoding.UTF8.GetByteCount(csv) > 250_000 || csv.Contains('\0'))
            throw new RuleViolation("statementCsv");
        using var parser = new TextFieldParser(new StringReader(csv.TrimStart('\uFEFF'))) { TrimWhiteSpace = false };
        parser.SetDelimiters(",");
        try
        {
            if (parser.ReadFields() is not ["id", "date", "amount", "reference"])
                throw new RuleViolation("statementCsv");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var lines = new List<CompanyBankLine>();
            while (!parser.EndOfData)
            {
                if (lines.Count == 1000 || parser.ReadFields() is not [var id, var date, var amount, var reference] ||
                    !DateOnly.TryParseExact(date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ||
                    !decimal.TryParse(amount.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var value) || value == 0m || !DoubleEntry.IsMoney(value))
                    throw new RuleViolation("statementCsv");
                var key = Validation.Require(id, 100, "statementCsv");
                if (!seen.Add(key))
                    throw new RuleViolation("duplicateBankLine", 409);
                lines.Add(new()
                {
                    Id = Guid.CreateVersion7(), StatementId = statementId, TransactionId = key, Date = day,
                    Amount = value, Reference = Validation.Require(reference, 250, "statementCsv")
                });
            }
            return lines.Count > 0 ? lines : throw new RuleViolation("statementCsv");
        }
        catch (MalformedLineException)
        {
            throw new RuleViolation("statementCsv");
        }
    }

    private static StatementView View(CompanyBankStatement statement) => new(
        new(statement.Id, statement.Reference, statement.FirstDate, statement.LastDate, statement.OpeningBalance,
            statement.ClosingBalance, statement.Lines.Count, statement.Lines.Count(line => line.EntryId != null),
            statement.Lines.Where(line => line.EntryId != null).Sum(line => line.Amount)),
        statement.Lines.OrderBy(line => line.Date).ThenBy(line => line.TransactionId, StringComparer.Ordinal)
            .Select(line => new BankLineView(line.Id, line.TransactionId, line.Date, line.Amount, line.Reference, line.EntryId)).ToArray());
}
