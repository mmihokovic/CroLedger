using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CompanyLedger(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock)
{
    private const string Bank = "1000";
    private const string Receivables = "1200";
    private const string Payables = "2200";
    private const string InputVat = "1400";
    private const string OutputVat = "2400";
    private const string Revenue = "7500";
    private const string FxGain = "7700";
    private const string FxLoss = "4700";

    internal static BookAccount[] SuggestedAccounts() =>
    [
        new() { Code = Bank, Name = "Novac na računu", Purpose = AccountPurpose.Bank },
        new() { Code = Receivables, Name = "Potraživanja od kupaca", Purpose = AccountPurpose.Receivables },
        new() { Code = Payables, Name = "Obveze prema dobavljačima", Purpose = AccountPurpose.Payables },
        new() { Code = InputVat, Name = "Pretporez", Purpose = AccountPurpose.InputVat },
        new() { Code = OutputVat, Name = "Obveza za PDV", Purpose = AccountPurpose.OutputVat },
        new() { Code = Revenue, Name = "Prihodi od usluga", Purpose = AccountPurpose.Revenue },
        new() { Code = FxGain, Name = "Pozitivne tečajne razlike", Purpose = AccountPurpose.ExchangeGain },
        new() { Code = FxLoss, Name = "Negativne tečajne razlike", Purpose = AccountPurpose.ExchangeLoss },
        new() { Code = "4600", Name = "Troškovi usluga" },
        new() { Code = "4650", Name = "Bankovne naknade" },
        new() { Code = "9000", Name = "Temeljni kapital" }
    ];

    public async Task<CompanyBooksView> Overview(CancellationToken ct)
    {
        var profile = await directory.RequireCompany(ct);
        var accounts = await db.BookAccounts.OrderBy(row => row.Code)
            .Select(row => new AccountView(row.Code, row.Name, row.Purpose)).ToListAsync(ct);
        return new(await OpeningDate(ct), accounts, profile.Company!.PaidCapital);
    }

    public async Task<AccountView> SaveAccount(AccountInput input, CancellationToken ct)
    {
        var code = Validation.Require(input.Code, 12, "accountCode");
        var name = Validation.Require(input.Name, 150, "accountName");
        if (!code.All(char.IsAsciiDigit))
            throw new RuleViolation("accountCode");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var account = await db.BookAccounts.FindAsync([code], ct);
        if (account is null)
        {
            account = new() { Code = code, Name = name };
            db.BookAccounts.Add(account);
        }
        else
        {
            account.Name = name;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(account.Code, account.Name, account.Purpose);
    }

    public async Task<LedgerEntryView> Open(OpenBooksInput input, string actor, CancellationToken ct)
    {
        var reference = Validation.Require(input.Reference, 250, "bookReference");
        if (input.Date.Year < 2000 || input.Date > clock.Today)
            throw new RuleViolation("bookDate");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        if (await OpeningDate(ct) is not null)
            throw new RuleViolation("booksAlreadyOpen", 409);

        var accounts = await db.BookAccounts.ToDictionaryAsync(row => row.Code, ct);
        var lines = new List<BookLine>(input.Lines.Count);
        var openingItems = new HashSet<(OpenItemKind, string, string, int)>();
        foreach (var line in input.Lines)
        {
            if (line is null || line.Account is null || !accounts.TryGetValue(line.Account, out var account))
                throw new RuleViolation("bookAccount");
            var kind = account.Purpose switch
            {
                AccountPurpose.Receivables => OpenItemKind.Receivable,
                AccountPurpose.Payables => OpenItemKind.Payable,
                _ => (OpenItemKind?)null
            };
            if (kind.HasValue != (line.OpenItem is not null))
                throw new RuleViolation("openingOpenItem");
            var item = line.OpenItem is { } details
                ? OpeningItem(input.Date, kind!.Value, line.Debit, line.Credit, details) : null;
            if (item is not null)
            {
                if (!openingItems.Add((item.Kind, item.PartnerIdentifier, item.Number, item.DocumentDate.Year)))
                    throw new RuleViolation("duplicateCompanyInvoice", 409);
                db.OpenItems.Add(item);
            }
            lines.Add(new(line.Account, line.Debit, line.Credit, item?.Id));
        }
        var entry = AddEntry(EntryKind.Opening, Guid.Empty, input.Date, reference, "Početno stanje", actor, lines);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(entry);
    }

    private static CompanyOpenItem OpeningItem(DateOnly opening, OpenItemKind kind, decimal debit, decimal credit,
        OpeningItemInput input)
    {
        var euro = kind == OpenItemKind.Receivable ? debit : credit;
        if (euro <= 0m || input.Amount <= 0m || !DoubleEntry.IsMoney(input.Amount) ||
            input.Currency is not ("EUR" or "GBP" or "USD") || (input.Currency == "EUR" && input.Amount != euro) ||
            input.DocumentDate.Year < 2000 || input.DocumentDate > opening || input.DueDate < input.DocumentDate)
            throw new RuleViolation("openingOpenItem");
        return new()
        {
            Id = Guid.CreateVersion7(), Kind = kind, Partner = Validation.Require(input.Partner, 150, "partnerRequired"),
            PartnerIdentifier = Validation.Require(input.PartnerIdentifier, 80, "partnerRequired"),
            Number = Validation.Require(input.Number, 100, "bookReference"), DocumentDate = input.DocumentDate,
            AccountingDate = opening,
            DueDate = input.DueDate, Currency = input.Currency, Amount = input.Amount, OpenAmount = input.Amount,
            OriginalEuro = euro, OpenEuro = euro
        };
    }

    internal async Task PostSale(InvoiceRecord invoice, InvoiceDocument document, string actor, CancellationToken ct)
    {
        var date = document.Draft.ServiceDate;
        await RequireBookDate(date, ct);
        var accountingRate = document.Draft.AccountingRate ?? document.Draft.ExchangeRate;
        var euro = document.Totals.Total;
        if (invoice.Currency != "EUR")
        {
            if (accountingRate is not { EuroPerUnit: { } rate, EffectiveOn: { } effective, Evidence: not null } || effective > date)
                throw new RuleViolation("accountingRateRequired");
            euro = Money.Round(euro * rate);
            if (euro <= 0m)
                throw new RuleViolation("bookAmounts");
        }
        var customer = document.Customer;
        db.OpenItems.Add(new()
        {
            Id = invoice.Id, InvoiceId = invoice.Id, Kind = OpenItemKind.Receivable, Partner = customer.Name,
            PartnerIdentifier = customer.VatIdentifier ?? customer.BusinessIdentifier!, Number = document.Number!,
            DocumentDate = document.IssueDate!.Value, AccountingDate = date, DueDate = document.DueDate!.Value,
            Currency = invoice.Currency, Amount = document.Totals.Total, OpenAmount = document.Totals.Total,
            OriginalEuro = euro, OpenEuro = euro, NetEuro = euro, VatEuro = 0m
        });
        var reference = document.Number!;
        if (invoice.Currency != "EUR")
            reference = FormattableString.Invariant($"{reference} · {accountingRate!.EffectiveOn:yyyy-MM-dd} · {accountingRate.EuroPerUnit} · {accountingRate.Evidence}");
        AddEntry(EntryKind.Sale, invoice.Id, date, reference, customer.Name, actor,
            [BookLine.FromAmount(Receivables, euro, invoice.Id), BookLine.FromAmount(Revenue, -euro)]);
    }

    internal async Task PostCredit(InvoiceRecord original, InvoiceRecord credit, string actor, CancellationToken ct)
    {
        var date = credit.IssueDate!.Value;
        await RequireBookDate(date, ct);
        var item = await db.OpenItems.SingleAsync(row => row.InvoiceId == original.Id, ct);
        AddEntry(EntryKind.Credit, credit.Id, date, credit.Number!, original.Number!, actor,
            [BookLine.FromAmount(Revenue, item.OpenEuro), BookLine.FromAmount(Receivables, -item.OpenEuro, item.Id)]);
        item.OpenAmount = item.OpenEuro = 0m;
    }

    public async Task<OpenItemView> RecordInvoice(CompanyInvoiceInput input, string actor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var result = await RecordInvoiceUnderLock(input, actor, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    internal async Task<OpenItemView> RecordInvoiceUnderLock(CompanyInvoiceInput input, string actor, CancellationToken ct)
    {
        if (input.Id == Guid.Empty)
            throw new RuleViolation("bookReference");
        var partner = Validation.Require(input.Partner, 150, "partnerRequired");
        var receipt = input.Receipt;
        var anonymousConsumer = receipt?.Audience == InvoiceAudience.Consumer && string.IsNullOrWhiteSpace(input.PartnerOib);
        var oib = anonymousConsumer ? "B2C" : Validation.Require(input.PartnerOib, 11, "oib");
        if (!anonymousConsumer && (!Validation.ValidOib(oib) || oib == "00000000000"))
            throw new RuleViolation("oib");
        var number = Validation.Require(input.Number, 100, "bookReference");
        var reference = Validation.Require(input.ChannelReference, 250, "channelReferenceRequired");
        var fiscalisation = Validation.Optional(input.FiscalisationReference, 250, "bookReference");
        var description = Validation.Require(input.Description, 300, "bookDescription");
        var name = ValidateDocument(input.Document);
        var signature = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        var purchase = input.Kind == OpenItemKind.Payable;
        if (input.DocumentDate.Year < 2000 || input.DocumentDate > clock.Today || input.DueDate < input.DocumentDate)
            throw new RuleViolation("bookDate");
        if (purchase && (input.ReceivedOn is null || input.ReceivedOn < input.DocumentDate || input.ReceivedOn > clock.Today) ||
            !purchase && input.ReceivedOn is not null)
            throw new RuleViolation("supplierReceivedOn");
        if (input.NetAmount <= 0m || input.VatAmount < 0m || input.DeductibleVat < 0m || input.DeductibleVat > input.VatAmount ||
            !DoubleEntry.IsMoney(input.NetAmount) || !DoubleEntry.IsMoney(input.VatAmount) || !DoubleEntry.IsMoney(input.DeductibleVat))
            throw new RuleViolation("bookAmounts");
        if (input.VatRate is { } vatRate && (vatRate is not (5m or 13m or 25m) ||
            Money.Round(input.NetAmount * vatRate / 100m) != input.VatAmount))
            throw new RuleViolation("bookVatAmount");

        var profile = await directory.RequireCompany(ct);
        await RequireBookDate(input.AccountingDate, ct);
        if (input.VatDate is { } vatDate && (vatDate.Year < 2000 || vatDate > clock.Today))
            throw new RuleViolation("bookDate");
        var existing = await db.OpenItems.FindAsync([input.Id], ct);
        if (existing is not null)
        {
            if (existing.InputSha256 != signature)
                throw new RuleViolation("duplicateCompanyInvoice", 409);
            return View(existing);
        }
        if (await db.OpenItems.AnyAsync(row => row.Kind == input.Kind && (!purchase || row.PartnerIdentifier == oib) &&
            row.Number == number && row.DocumentDate.Year == input.DocumentDate.Year, ct))
            throw new RuleViolation("duplicateCompanyInvoice", 409);
        if ((!purchase && input.DeductibleVat != 0m) ||
            (!purchase && input.VatAmount > 0m && profile.VatStatus != VatStatus.Registered) ||
            (input.DeductibleVat > 0m && profile.VatStatus != VatStatus.Registered))
            throw new RuleViolation("bookVatAmount");

        string? clearing = null;
        if (receipt is not null)
        {
            var route = Fiscalisation.Classify(input.DocumentDate, profile.VatStatus, input.Kind, receipt.Audience,
                true, receipt.Payment, receipt.Article39);
            if (purchase || route is not (FiscalRoute.ConsumerFiscalisation or FiscalRoute.Article39Receipt) ||
                !Guid.TryParseExact(receipt.Jir, "D", out var jir) || jir == Guid.Empty ||
                receipt.Zki.Length != 32 || !receipt.Zki.All(Uri.IsHexDigit))
                throw new RuleViolation("fiscalReceiptEvidence");
            var jirReference = jir.ToString("D");
            if (await db.ElectronicInvoices.AnyAsync(row => row.Direction == OpenItemKind.Receivable && row.Number == number &&
                row.IssueYear == input.DocumentDate.Year, ct) ||
                await db.OpenItems.AnyAsync(row => row.ReceiptSnapshot != null && row.FiscalisationReference == jirReference, ct))
                throw new RuleViolation("duplicateCompanyInvoice", 409);
            if (receipt.Payment is InvoicePaymentMethod.Cash or InvoicePaymentMethod.Card)
                clearing = await RequireGeneralAccount(receipt.ClearingAccount, ct);
            fiscalisation = jirReference;
        }

        var total = input.NetAmount + input.VatAmount;
        var item = new CompanyOpenItem
        {
            Id = input.Id, Kind = input.Kind, Partner = partner, PartnerIdentifier = oib, Number = number,
            DocumentDate = input.DocumentDate, AccountingDate = input.AccountingDate, DueDate = input.DueDate,
            ReceivedOn = input.ReceivedOn, Currency = "EUR", Amount = total, OpenAmount = clearing is null ? total : 0m,
            NetEuro = input.NetAmount, VatEuro = input.VatAmount, DeductibleVatEuro = purchase ? input.DeductibleVat : null,
            VatRate = input.VatRate, VatDate = input.VatDate ?? input.AccountingDate,
            OriginalEuro = total, OpenEuro = clearing is null ? total : 0m, DocumentName = name, DocumentContent = input.Document.Content,
            ChannelReference = reference, FiscalisationReference = fiscalisation, InputSha256 = signature,
            ReceiptSnapshot = receipt is null ? null : JsonSerializer.Serialize(receipt)
        };
        db.OpenItems.Add(item);
        var lines = new List<BookLine>();
        if (purchase)
        {
            var expense = await RequireGeneralAccount(input.ExpenseAccount, ct);
            lines.Add(BookLine.FromAmount(expense, total - input.DeductibleVat));
            lines.Add(BookLine.FromAmount(Payables, -total, item.Id));
            if (input.DeductibleVat > 0m)
                lines.Add(BookLine.FromAmount(InputVat, input.DeductibleVat));
        }
        else
        {
            lines.Add(BookLine.FromAmount(clearing ?? Receivables, total, item.Id));
            lines.Add(BookLine.FromAmount(Revenue, -input.NetAmount));
            if (input.VatAmount > 0m)
                lines.Add(BookLine.FromAmount(OutputVat, -input.VatAmount));
        }
        AddEntry(purchase ? EntryKind.Purchase : EntryKind.ExternalSale, item.Id, input.AccountingDate,
            number, description, actor, lines);
        await db.SaveChangesAsync(ct);
        return View(item);
    }

    public async Task<IReadOnlyList<OpenItemView>> Items(bool includeSettled, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return await db.OpenItems.AsNoTracking().Where(row => includeSettled || row.OpenAmount > 0m)
            .OrderBy(row => row.DueDate).ThenBy(row => row.Id).Select(row =>
                new OpenItemView(row.Id, row.Kind, row.Partner, row.PartnerIdentifier, row.Number, row.DocumentDate,
                    row.AccountingDate, row.DueDate, row.Currency, row.Amount, row.OriginalEuro, row.OpenAmount, row.OpenEuro,
                    row.InvoiceId, row.DocumentName, row.ChannelReference, row.FiscalisationReference, row.ReceivedOn,
                    row.NetEuro, row.VatEuro, row.DeductibleVatEuro)).ToListAsync(ct);
    }

    public async Task<AttachmentInput> Document(Guid id, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return await db.OpenItems.Where(row => row.Id == id && row.DocumentContent != null)
            .Select(row => new AttachmentInput(row.DocumentName!, row.DocumentContent!)).SingleOrDefaultAsync(ct)
            ?? throw new RuleViolation("bookDocumentNotFound", 404);
    }

    public async Task<LedgerEntryView> Adjust(AdjustmentInput input, string actor, CancellationToken ct)
    {
        var reference = Validation.Require(input.Reference, 250, "bookReference");
        var description = Validation.Require(input.Description, 300, "bookDescription");
        if (input.Id == Guid.Empty)
            throw new RuleViolation("bookReference");
        DoubleEntry.Validate(input.Lines);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        await RequireBookDate(input.Date, ct);
        var accounts = await db.BookAccounts.ToDictionaryAsync(row => row.Code, row => row.Purpose, ct);
        if (input.Lines.Any(line => line.OpenItemId != null || line.Account is null ||
            !accounts.TryGetValue(line.Account, out var purpose) ||
            purpose is AccountPurpose.Bank or AccountPurpose.Receivables or AccountPurpose.Payables))
            throw new RuleViolation("manualBookAccount");
        var previous = await db.Journal.Include(row => row.Lines).SingleOrDefaultAsync(row =>
            row.Kind == EntryKind.Adjustment && row.SourceId == input.Id, ct);
        if (previous is not null)
        {
            var view = View(previous);
            if (view.Date != input.Date || view.Reference != reference || view.Description != description ||
                !view.Lines.SequenceEqual(input.Lines))
                throw new RuleViolation("bookEntryConflict", 409);
            return view;
        }
        var entry = AddEntry(EntryKind.Adjustment, input.Id, input.Date, reference, description, actor, input.Lines);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(entry);
    }

    public async Task<LedgerEntryView> Reverse(Guid id, ReverseAdjustmentInput input, string actor, CancellationToken ct)
    {
        var reason = Validation.Require(input.Reason, 300, "bookDescription");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        await RequireBookDate(input.Date, ct);
        var original = await GetEntry(id, ct);
        if (original.Kind != EntryKind.Adjustment || input.Date < original.Date)
            throw new RuleViolation("bookReversalUnavailable", 409);
        var previous = await db.Journal.Include(row => row.Lines).SingleOrDefaultAsync(row =>
            row.Kind == EntryKind.Reversal && row.SourceId == id, ct);
        if (previous is not null)
        {
            if (previous.Date != input.Date || previous.Description != reason)
                throw new RuleViolation("bookEntryConflict", 409);
            return View(previous);
        }
        var lines = original.Lines.OrderBy(row => row.Id).Select(line => new BookLine(line.Account, line.Credit, line.Debit)).ToArray();
        var entry = AddEntry(EntryKind.Reversal, id, input.Date, original.Reference, reason, actor, lines);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(entry);
    }

    public async Task<Page<LedgerEntryView>> Entries(string? account, int? page, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        var query = db.Journal.AsNoTracking();
        if (!string.IsNullOrEmpty(account))
            query = query.Where(row => row.Lines.Any(line => line.Account == account));
        var number = BusinessDirectory.PageNumber(page);
        var size = BusinessDirectory.PageSize;
        var count = await query.CountAsync(ct);
        var entries = await query.OrderByDescending(row => row.Date).ThenByDescending(row => row.Id)
            .Skip((number - 1) * size).Take(size).Include(row => row.Lines).ToListAsync(ct);
        return new(entries.Select(View).ToArray(), number, size, count);
    }

    public async Task<LedgerEntryView> Entry(Guid id, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return View(await GetEntry(id, ct));
    }

    public async Task<TrialBalance> Balance(DateOnly from, DateOnly to, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        if (from.Year < 2000 || to < from || to > clock.Today)
            throw new RuleViolation("bookPeriod");
        var balances = await db.JournalLines.Where(row => row.Entry.Date <= to).GroupBy(row => row.Account)
            .Select(group => new
            {
                Account = group.Key,
                Opening = group.Sum(line => line.Entry.Date < from || line.Entry.Kind == EntryKind.Opening ? line.Debit - line.Credit : 0m),
                Debit = group.Sum(line => line.Entry.Date >= from && line.Entry.Kind != EntryKind.Opening ? line.Debit : 0m),
                Credit = group.Sum(line => line.Entry.Date >= from && line.Entry.Kind != EntryKind.Opening ? line.Credit : 0m)
            }).ToListAsync(ct);
        var names = await db.BookAccounts.ToDictionaryAsync(row => row.Code, row => row.Name, ct);
        var rows = balances.OrderBy(row => row.Account, StringComparer.Ordinal).Select(row =>
        {
            var closing = row.Opening + row.Debit - row.Credit;
            return new TrialBalanceLine(row.Account, names[row.Account], Math.Max(0m, row.Opening), Math.Max(0m, -row.Opening),
                row.Debit, row.Credit, Math.Max(0m, closing), Math.Max(0m, -closing));
        }).ToArray();
        var totals = new TrialBalanceLine("", "Ukupno", rows.Sum(row => row.OpeningDebit), rows.Sum(row => row.OpeningCredit),
            rows.Sum(row => row.Debit), rows.Sum(row => row.Credit), rows.Sum(row => row.ClosingDebit), rows.Sum(row => row.ClosingCredit));
        return new(from, to, rows, totals);
    }

    private async Task<string> RequireGeneralAccount(string? code, CancellationToken ct)
    {
        if (code is null || !await db.BookAccounts.AnyAsync(row => row.Code == code && row.Purpose == AccountPurpose.General, ct))
            throw new RuleViolation("bookAccount");
        return code;
    }

    private Task<DateOnly?> OpeningDate(CancellationToken ct) => db.Journal.Where(row => row.Kind == EntryKind.Opening)
        .Select(row => (DateOnly?)row.Date).SingleOrDefaultAsync(ct);

    private async Task RequireBookDate(DateOnly date, CancellationToken ct)
    {
        var opening = await OpeningDate(ct) ?? throw new RuleViolation("openBooksFirst", 409);
        if (date < opening || date > clock.Today)
            throw new RuleViolation("bookDate");
        if (await db.AnnualCloses.AnyAsync(row => row.Year >= date.Year, ct))
            throw new RuleViolation("closedPeriod", 409);
    }

    private async Task<JournalEntry> GetEntry(Guid id, CancellationToken ct) =>
        await db.Journal.AsNoTracking().Include(row => row.Lines).SingleOrDefaultAsync(row => row.Id == id, ct)
        ?? throw new RuleViolation("bookEntryNotFound", 404);

    private JournalEntry AddEntry(EntryKind kind, Guid sourceId, DateOnly date, string reference, string description,
        string actor, IReadOnlyList<BookLine> lines)
    {
        DoubleEntry.Validate(lines, allowEmpty: kind == EntryKind.Opening);
        var entry = new JournalEntry
        {
            Id = Guid.CreateVersion7(), Kind = kind, SourceId = sourceId, Date = date, Reference = reference,
            Description = description, PostedBy = actor, PostedAt = clock.Now,
            Lines = lines.Select(line => new JournalLine
            {
                Account = line.Account, Debit = line.Debit, Credit = line.Credit, OpenItemId = line.OpenItemId
            }).ToList()
        };
        db.Journal.Add(entry);
        return entry;
    }

    private static LedgerEntryView View(JournalEntry entry) =>
        new(entry.Id, entry.Kind, entry.SourceId, entry.Date, entry.Reference, entry.Description, entry.PostedBy, entry.PostedAt,
            entry.Lines.OrderBy(line => line.Id).Select(line => new BookLine(line.Account, line.Debit, line.Credit, line.OpenItemId)).ToArray());

    private static OpenItemView View(CompanyOpenItem item) => new(item.Id, item.Kind, item.Partner, item.PartnerIdentifier,
        item.Number, item.DocumentDate, item.AccountingDate, item.DueDate, item.Currency, item.Amount, item.OriginalEuro,
        item.OpenAmount, item.OpenEuro, item.InvoiceId, item.DocumentName, item.ChannelReference, item.FiscalisationReference,
        item.ReceivedOn, item.NetEuro, item.VatEuro, item.DeductibleVatEuro);

    private static string ValidateDocument(AttachmentInput document)
    {
        var name = Validation.Require(document.Name, 180, "bookDocumentRequired");
        if (name.Any(char.IsControl) || name.Contains('/') || name.Contains('\\') || document.Content.Length is < 5 or > 1_000_000)
            throw new RuleViolation("bookDocumentRequired");
        if (name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && document.Content.AsSpan().StartsWith("%PDF-"u8))
            return name;
        if (!name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            throw new RuleViolation("bookDocumentRequired");
        try
        {
            using var stream = new MemoryStream(document.Content);
            using var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            while (xml.Read()) { }
        }
        catch (XmlException)
        {
            throw new RuleViolation("bookDocumentRequired");
        }
        return name;
    }
}
