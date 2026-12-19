using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

namespace CroLedger.Infrastructure;

public sealed class RevolutStatements(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock, ReceiptService receipts)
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
                InvoiceId = db.Payments.Where(payment => payment.RevolutTransactionId == row.Id && payment.ReversalId == null)
                    .Select(payment => (Guid?)payment.InvoiceId).FirstOrDefault()
            }).ToListAsync(ct);
        return rows.Select(row => View(row.Transaction, row.InvoiceId)).ToArray();
    }

    public async Task<IReadOnlyList<RevolutInvoice>> Invoices(Guid id, CancellationToken ct)
    {
        var source = await RequireTransaction(id, ct);
        return await db.Invoices.AsNoTracking().Where(invoice => invoice.Status == InvoiceStatus.Issued &&
                invoice.Currency == "GBP" && invoice.IssueDate <= source.ReceivedOn && invoice.Total - invoice.Paid >= source.AmountGbp)
            .OrderByDescending(invoice => source.Reference != null && invoice.Number == source.Reference)
            .ThenByDescending(invoice => invoice.IssueDate).ThenBy(invoice => invoice.Number)
            .Select(invoice => new RevolutInvoice(invoice.Id, invoice.Number!, invoice.CustomerName, invoice.IssueDate!.Value,
                invoice.Total - invoice.Paid, source.Reference != null && invoice.Number == source.Reference)).ToListAsync(ct);
    }

    public async Task<PaymentView> Match(Guid id, RevolutMatchInput input, CancellationToken ct)
    {
        var source = await RequireTransaction(id, ct);
        if (!input.ConfirmedCustomerPayment)
            throw new RuleViolation("revolutConfirm");
        return await receipts.RecordRevolut(input.InvoiceId, source.Id, new(Guid.CreateVersion7(), source.ReceivedOn,
            source.AmountGbp, input.EuroPerUnit, input.RateDate, input.RateEvidence,
            ReceiptTreatment.Turnover, null, source.TransactionId), ct);
    }

    private async Task<RevolutTransaction> RequireTransaction(Guid id, CancellationToken ct)
    {
        await directory.RequireObrt(ct);
        var row = await db.RevolutTransactions.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new RuleViolation("revolutTransactionNotFound", 404);
        return CanMatch(row) ? row : throw new RuleViolation("revolutReview", 409);
    }

    private static bool CanMatch(RevolutTransaction row) => row.Type == "TRANSFER" && row.AmountGbp > 0m &&
        row.FeeGbp == 0m && (row.TotalGbp is null || row.TotalGbp == row.AmountGbp) &&
        (row.OriginalCurrency is null or "GBP");

    private static RevolutTransactionView View(RevolutTransaction row, Guid? invoiceId) =>
        new(row.Id, row.TransactionId, row.ReceivedOn, row.Type, row.Description, row.Reference,
            row.AmountGbp, row.FeeGbp, row.TotalGbp, CanMatch(row) && invoiceId is null, invoiceId);

    private static bool SameTransaction(RevolutTransaction previous, RevolutTransaction row) =>
        previous.CompletedAt == row.CompletedAt && previous.Type == row.Type && previous.AmountGbp == row.AmountGbp &&
        previous.FeeGbp == row.FeeGbp && previous.OriginalCurrency == row.OriginalCurrency &&
        (previous.TotalGbp ?? previous.AmountGbp) == (row.TotalGbp ?? row.AmountGbp);

    private static (List<RevolutTransaction> Rows, int Skipped) Parse(string csv, string actor, DateTimeOffset now)
    {
        if (Encoding.UTF8.GetByteCount(csv) > 250_000 || csv.Contains('\0'))
            throw new RuleViolation("revolutCsv");
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(csv)));
        using var parser = new TextFieldParser(new StringReader(csv.TrimStart('\uFEFF'))) { TrimWhiteSpace = false };
        parser.SetDelimiters(",");

        try
        {
            var header = parser.ReadFields() ?? throw new RuleViolation("revolutCsv");
            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < header.Length; index++)
                if (!columns.TryAdd(header[index].Trim(), index))
                    throw new RuleViolation("revolutCsv");

            var timestamp = RequiredColumn("Date completed (UTC)");
            var transaction = RequiredColumn("ID");
            var type = RequiredColumn("Type");
            var currency = RequiredColumn("Payment currency");
            var amount = RequiredColumn("Amount");
            var fee = RequiredColumn("Fee");
            int? state = OptionalColumn("State");
            int? total = OptionalColumn("Total amount");
            int? feeCurrency = OptionalColumn("Fee currency");
            int? original = OptionalColumn("Orig currency");
            int? description = OptionalColumn("Description");
            int? reference = OptionalColumn("Reference");

            var rows = new List<RevolutTransaction>();
            var skipped = 0;
            while (!parser.EndOfData)
            {
                if (rows.Count + skipped == 1000 || parser.ReadFields() is not { } fields || fields.Length != header.Length)
                    throw new RuleViolation("revolutCsv");
                var completed = Cell(fields, timestamp);
                if (state is { } status
                    ? !string.Equals(Cell(fields, status), "COMPLETED", StringComparison.OrdinalIgnoreCase)
                    : completed.Length == 0)
                {
                    skipped++;
                    continue;
                }

                if (!string.Equals(Cell(fields, currency), "GBP", StringComparison.OrdinalIgnoreCase))
                    throw new RuleViolation("revolutGbp");
                if (!DateTimeOffset.TryParseExact(completed, UtcDateFormats, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out var utc) || utc.Offset != TimeSpan.Zero ||
                        BusinessClock.DateOn(utc) > BusinessClock.DateOn(now) || utc.Year < 2000)
                    throw new RuleViolation("revolutDate");

                // PostgreSQL persists timestamps at microsecond precision.
                utc = utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));
                var feeAmount = Amount(Cell(fields, fee));
                if (feeAmount != 0m && feeCurrency is { } feeCode &&
                    !string.Equals(Cell(fields, feeCode), "GBP", StringComparison.OrdinalIgnoreCase))
                    throw new RuleViolation("revolutGbp");

                var key = Validation.Require(Cell(fields, transaction), 100, "revolutCsv");
                rows.Add(new()
                {
                    Id = Guid.CreateVersion7(),
                    TransactionId = Guid.TryParse(key, out var uuid) ? uuid.ToString() : key,
                    CompletedAt = utc,
                    ReceivedOn = BusinessClock.DateOn(utc),
                    Type = Validation.Require(Cell(fields, type), 50, "revolutCsv").ToUpperInvariant(),
                    Description = Validation.Optional(Cell(fields, description), 250, "revolutCsv"),
                    Reference = Validation.Optional(Cell(fields, reference), 250, "revolutCsv"),
                    OriginalCurrency = Validation.Optional(Cell(fields, original), 3, "revolutCsv")?.ToUpperInvariant(),
                    AmountGbp = Amount(Cell(fields, amount)),
                    FeeGbp = feeAmount,
                    TotalGbp = Cell(fields, total) is { Length: > 0 } totalValue ? Amount(totalValue) : null,
                    StatementSha256 = digest, ImportedBy = actor, ImportedAt = now
                });
            }

            return rows.Count + skipped > 0 ? (rows, skipped) : throw new RuleViolation("revolutCsv");

            int RequiredColumn(string name) => OptionalColumn(name) ?? throw new RuleViolation("revolutCsv");
            int? OptionalColumn(string name) => columns.TryGetValue(name, out var index) ? index : null;
        }
        catch (MalformedLineException)
        {
            throw new RuleViolation("revolutCsv");
        }
    }

    private static string Cell(string[] row, int? index) => index is { } position ? row[position].Trim() : "";

    private static decimal Amount(string text) => decimal.TryParse(text,
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) &&
        DoubleEntry.IsMoney(amount) ? amount : throw new RuleViolation("revolutCsv");
}
