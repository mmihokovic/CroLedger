using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class InvoicingService(
    CroLedgerDb db, BusinessDirectory directory, BusinessClock clock, InstallationMode mode, IInvoicePdf pdf, CompanyLedger books)
{
    public async Task<Page<InvoiceSummary>> Find(string? search, InvoiceStatus? status, int? page, CancellationToken ct)
    {
        var query = Filtered(search, status);
        var pageNumber = BusinessDirectory.PageNumber(page);
        var pageSize = BusinessDirectory.PageSize;
        var count = await query.CountAsync(ct);
        var invoices = await query.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new(invoices.Select(Summarize).ToList(), pageNumber, pageSize, count);
    }

    public async Task<IReadOnlyList<InvoiceSummary>> Export(string? search, InvoiceStatus? status, CancellationToken ct)
    {
        var invoices = await Filtered(search, status).Take(10_001).ToListAsync(ct);
        if (invoices.Count > 10_000)
            throw new RuleViolation("exportLimit");
        return invoices.Select(Summarize).ToList();
    }

    private IQueryable<InvoiceRecord> Filtered(string? search, InvoiceStatus? status)
    {
        var query = db.Invoices.AsNoTracking();
        var pattern = BusinessDirectory.SearchPattern(search);
        if (pattern is not null)
        {
            query = query.Where(invoice => EF.Functions.ILike(invoice.CustomerName, pattern, "\\") ||
                (invoice.Number != null && EF.Functions.ILike(invoice.Number, pattern, "\\")));
        }
        if (status.HasValue)
            query = query.Where(invoice => invoice.Status == status);
        return query.OrderByDescending(invoice => invoice.CreatedAt).ThenByDescending(invoice => invoice.Id);
    }

    public async Task<InvoiceView> Get(Guid id, CancellationToken ct)
    {
        var invoice = await FindInvoice(id, ct);
        if (invoice.Status == InvoiceStatus.Draft)
        {
            var draft = BusinessDirectory.FromJson<DraftInput>(invoice.DraftJson);
            var customer = await directory.GetCustomer(invoice.CustomerId, ct);
            var today = clock.Today;
            var taxpayer = await directory.InvoiceSupplier(today, ct);
            var proposed = taxpayer?.Form == TaxpayerForm.Obrt
                ? await ProposedNumber(taxpayer, today.Year, ct) : null;
            var totals = Money.Price(draft.Lines);
            return new(Summarize(invoice) with { CustomerName = customer.Details.Name, DueDate = draft.DueDate ?? today.AddDays(draft.PaymentTermsDays) }, invoice.Version,
                draft, totals, Classify(draft, customer.Details, taxpayer), null, null, [], EuroTotal(draft, totals.Total), proposed);
        }

        var stored = await db.Documents.Where(row => row.InvoiceId == id)
            .Select(row => new { row.SnapshotJson, row.Sha256 }).SingleAsync(ct);
        var document = BusinessDirectory.FromJson<InvoiceDocument>(stored.SnapshotJson);
        var related = invoice.OriginalInvoiceId;
        if (invoice.Status == InvoiceStatus.Credited)
            related = await db.Invoices.Where(row => row.OriginalInvoiceId == id).Select(row => row.Id).SingleAsync(ct);

        var payments = await ReceiptService.Views(db, db.Payments.Where(row => row.InvoiceId == id)).ToListAsync(ct);
        return new(Summarize(invoice), invoice.Version, document.Draft, document.Totals, InvoiceRoute.Ordinary,
            related, stored.Sha256, payments, document.EuroTotal);
    }

    public async Task<InvoiceView> Create(DraftInput input, CancellationToken ct)
    {
        var draft = Validation.Draft(input);
        var customer = await directory.GetCustomer(draft.CustomerId, ct);
        var invoice = NewDraft(draft, customer.Details.Name);
        db.Invoices.Add(invoice);
        AddEvent(invoice, "created");
        await db.SaveChangesAsync(ct);
        return await Get(invoice.Id, ct);
    }

    public Task<InvoiceView> CreateDemo(bool eu, CancellationToken ct)
    {
        if (!mode.IsDemo)
            throw new RuleViolation("demoOnly", 404);

        var today = clock.Today;
        var draft = eu
            ? new DraftInput(BusinessDirectory.DemoEuCustomerId, "EUR", "en", today, 30,
                CroatianVatScope.OutsideScope, "DE", null,
                [new("Design consultation", "hour", 6m, 100m, 0m)], true, CrossBorderVatTreatment.EuReverseCharge,
                VatVerification: mode.DemoForm == TaxpayerForm.Jdoo ? "Synthetic demo VAT verification" : null)
            : new DraftInput(BusinessDirectory.DemoCustomerId, "GBP", "en", today, 30,
                CroatianVatScope.OutsideScope, "GB", "Demo classification for UK business software services.",
                [new("Software development services", "hour", 12m, 100m, 0m)], true,
                CrossBorderVatTreatment.NonEuReverseCharge, new(1.175m, today, "Synthetic demo rate"));
        return Create(draft, ct);
    }

    public async Task<InvoiceView> Update(Guid id, UpdateDraft input, CancellationToken ct)
    {
        var draft = Validation.Draft(input.Draft);
        var customer = await directory.GetCustomer(draft.CustomerId, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var invoice = await LockInvoice(id, ct);
        RequireVersion(invoice, input.Version);
        invoice.DraftJson = JsonSerializer.Serialize(draft);
        invoice.CustomerId = draft.CustomerId;
        invoice.CustomerName = customer.Details.Name;
        invoice.Currency = draft.Currency;
        invoice.Total = Money.Price(draft.Lines).Total;
        invoice.Version++;
        AddEvent(invoice, "edited");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await Get(id, ct);
    }

    public async Task<InvoiceView> Duplicate(Guid id, bool nextMonth, CancellationToken ct)
    {
        var source = await FindInvoice(id, ct);
        if (source.Status == InvoiceStatus.CreditNote)
            throw new RuleViolation("creditNotDuplicable", 409);
        var draft = BusinessDirectory.FromJson<DraftInput>(source.DraftJson);
        return await Create(draft with
        {
            DueDate = null,
            ServiceDate = nextMonth ? draft.ServiceDate.AddMonths(1) : draft.ServiceDate,
            GeneralRuleServices = false,
            ExchangeRate = null,
            AccountingRate = null,
            VatVerification = null
        }, ct);
    }

    public async Task<InvoiceView> Issue(Guid id, IssueInvoice input, string actor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var invoice = await LockInvoice(id, ct);
        if (invoice.Status == InvoiceStatus.Issued && invoice.Version == input.Version + 1)
        {
            await tx.CommitAsync(ct);
            return await Get(id, ct);
        }

        RequireVersion(invoice, input.Version);
        var draft = BusinessDirectory.FromJson<DraftInput>(invoice.DraftJson);
        var customer = (await directory.GetCustomer(draft.CustomerId, ct)).Details;
        var supplier = await RequireTaxpayer(ct);
        RequireOrdinaryRoute(Classify(draft, customer, supplier));
        (supplier,draft) = await ResolvePayment(supplier,customer,draft,ct);
        Validation.RequireCrossBorderIdentifiers(draft, supplier, customer);
        if (draft.VatTreatment != CrossBorderVatTreatment.EuReverseCharge)
            Validation.Require(draft.LegalNote, 500, "legalNoteRequired");

        var now = clock.Now;
        var today = BusinessClock.DateOn(now);
        await db.RequireOpenYear(today.Year, ct);
        if (draft.ServiceDate > today)
            throw new RuleViolation("serviceDate");
        var due = draft.DueDate ?? today.AddDays(draft.PaymentTermsDays);
        if (due <= today) throw new RuleViolation("futureDue");
        var totals = Money.Price(draft.Lines);
        if (totals.Total <= 0m)
            throw new RuleViolation("positiveTotal");

        var euroTotal = RequireEuroTotal(draft, totals.Total, today);
        var document = new InvoiceDocument(mode.IsDemo, supplier, customer, draft, totals,
            await NextNumber(supplier, today.Year, ct, input.ExpectedNumber), today, due, EuroTotal: euroTotal);
        StoreDocument(invoice, document, now, InvoiceStatus.Issued);
        if (supplier.Form == TaxpayerForm.Jdoo)
            await books.PostSale(invoice, document, actor, ct);
        AddEvent(invoice, "issued");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await Get(id, ct);
    }

    public async Task<InvoiceView> Credit(Guid id, CreditInvoice input, string actor, CancellationToken ct)
    {
        var reason = Validation.Require(input.Reason, 300, "creditReason");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var original = await LockInvoice(id, ct);
        if (original.Status != InvoiceStatus.Issued || original.Paid != 0m || original.Adjusted != 0m)
            throw new RuleViolation("creditUnavailable", 409);

        var supplier = await RequireTaxpayer(ct);
        var originalDocument = BusinessDirectory.FromJson<InvoiceDocument>(await db.Documents
            .Where(row => row.InvoiceId == id).Select(row => row.SnapshotJson).SingleAsync(ct));
        var now = clock.Now;
        var today = BusinessClock.DateOn(now);
        await db.RequireOpenYear(today.Year, ct);
        var draft = originalDocument.Draft;
        if (draft.Currency != "EUR" && originalDocument.EuroTotal is null)
            draft = draft with { ExchangeRate = Validation.ExchangeRate(input.ExchangeRate) };
        var euroTotal = originalDocument.EuroTotal ??
            RequireEuroTotal(draft, originalDocument.Totals.Total, originalDocument.IssueDate ?? today);
        var credit = NewDraft(draft, originalDocument.Customer.Name);
        credit.OriginalInvoiceId = id;
        var totals = originalDocument.Totals;
        var creditTotals = new InvoiceTotals(
            totals.Lines.Select(line => line with { Subtotal = -line.Subtotal, Discount = -line.Discount, Total = -line.Total }).ToList(),
            -totals.Subtotal, -totals.Discount, -totals.Tax, -totals.Total);
        var creditDocument = originalDocument with
        {
            Supplier = supplier.Form == TaxpayerForm.Jdoo ? supplier : originalDocument.Supplier,
            Draft = draft, Totals = creditTotals, Number = await NextNumber(supplier, today.Year, ct),
            IssueDate = today, DueDate = null, OriginalNumber = original.Number, CreditReason = reason, EuroTotal = -euroTotal
        };
        db.Invoices.Add(credit);
        StoreDocument(credit, creditDocument, now, InvoiceStatus.CreditNote);
        if (supplier.Form == TaxpayerForm.Jdoo)
            await books.PostCredit(original, credit, actor, ct);
        original.Status = InvoiceStatus.Credited;
        original.Version++;
        AddEvent(original, "credited", credit.Id);
        AddEvent(credit, "creditIssued", id);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await Get(credit.Id, ct);
    }

    public async Task<PdfDownload> GetPdf(Guid id, CancellationToken ct)
    {
        var invoice = await FindInvoice(id, ct);
        var prefix = mode.IsDemo ? "croledger-demo-" : "croledger-";
        if (invoice.Status != InvoiceStatus.Draft)
        {
            var stored = await db.Documents.Where(row => row.InvoiceId == id).Select(row => row.Pdf).SingleAsync(ct);
            return new(prefix + invoice.Number + ".pdf", stored);
        }

        var draft = BusinessDirectory.FromJson<DraftInput>(invoice.DraftJson);
        var supplier = await RequireTaxpayer(ct);
        var customer = (await directory.GetCustomer(invoice.CustomerId, ct)).Details;
        (supplier,draft) = await ResolvePayment(supplier,customer,draft,ct);
        var totals = Money.Price(draft.Lines);
        return new(prefix + "draft.pdf",
            pdf.Render(new(mode.IsDemo, supplier, customer, draft, totals, null, null, draft.DueDate ?? clock.Today.AddDays(draft.PaymentTermsDays), EuroTotal: EuroTotal(draft, totals.Total))));
    }

    private async Task<(TaxpayerDetails, DraftInput)> ResolvePayment(TaxpayerDetails supplier,
        CustomerDetails customer, DraftInput draft, CancellationToken ct)
    {
        if (draft.PaymentAccount != null && (supplier.Form != TaxpayerForm.Obrt || draft.Currency is not ("EUR" or "GBP")))
            throw new RuleViolation("bankChanged",409);
        if (supplier.Form == TaxpayerForm.Obrt && draft.Currency is "EUR" or "GBP")
        {
            var key = draft.PaymentAccount ?? (draft.Currency == "EUR" ? customer.EurAccount : customer.GbpAccount);
            if (key != null)
            {
                var account = (await directory.BankList(supplier,ct)).SingleOrDefault(a => a.Id == key && a.Currency == draft.Currency);
                if (account == null) throw new RuleViolation("bankChanged",409);
                if (draft.Currency == "GBP" && draft.GbpPaymentRoute == null)
                    throw new RuleViolation("gbpPaymentAccountRequired",409);
                supplier = account.Apply(supplier);
                draft = draft with { PaymentAccount = key };
            }
        }
        Validation.RequireInvoicePaymentAccount(supplier, draft);
        return (supplier,draft);
    }

    private static decimal? EuroTotal(DraftInput draft, decimal total) =>
        draft.ExchangeRate is { EuroPerUnit: { } rate, EffectiveOn: not null, Evidence: not null }
            ? Money.Round(total * rate) : null;

    private static decimal? RequireEuroTotal(DraftInput draft, decimal total, DateOnly issueDate)
    {
        if (draft.Currency == "EUR")
            return null;
        var euroTotal = EuroTotal(draft, total);
        if (euroTotal is null)
            throw new RuleViolation("invoiceRateRequired");
        if (draft.ExchangeRate?.EffectiveOn > issueDate)
            throw new RuleViolation("invoiceRateDate");
        return euroTotal;
    }

    private InvoiceRecord NewDraft(DraftInput draft, string customerName) => new()
    {
        Id = Guid.CreateVersion7(), CustomerId = draft.CustomerId, CustomerName = customerName,
        DraftJson = JsonSerializer.Serialize(draft), Currency = draft.Currency, Total = Money.Price(draft.Lines).Total,
        Version = 1, Status = InvoiceStatus.Draft, CreatedAt = clock.Now
    };

    public sealed record Continuation(int Year, string Series, string Previous, string ExpectedNext, bool Confirmed);

    public async Task<NumberPreview> ContinueSeries(Continuation input, CancellationToken ct)
    {
        static RuleViolation Conflict() => new("continuationConflict", 409);
        if (mode.IsDemo || !input.Confirmed || input.Previous is not { Length: > 0 and <= 48 } ||
            input.Previous.Any(char.IsControl)) throw Conflict();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var owner = await directory.GetTaxpayer(ct);
        if (owner?.Form != TaxpayerForm.Obrt || owner.Series != input.Series || input.Year != clock.Today.Year)
            throw Conflict();
        await db.RequireOpenYear(input.Year, ct);
        var choice = HistoricalNumbering.Choices(input.Year, input.Series, 0, [input.Previous], null).SingleOrDefault();
        if (choice == null || choice.Suffix.Length == 0 || choice.Next != input.ExpectedNext) throw Conflict();
        var year = input.Year;
        var suffix = choice.Suffix;
        if (await db.InvoiceSequences.AnyAsync(s => s.Year == year &&
                (s.Series == input.Series || s.ManualSuffix == suffix), ct) ||
            await db.ActiveMappings.AnyAsync(m => m.Year == year && m.Suffix == suffix, ct) ||
            await db.Taken(year, input.Previous, ct) || await db.Taken(year, choice.Next, ct) ||
            await db.ActiveHistory.AnyAsync(h => h.Issued.Year == year && h.Number.EndsWith(suffix), ct) ||
            await db.TradeSales.AnyAsync(h => h.Year == year && h.Number.EndsWith(suffix), ct) ||
            await db.ElectronicInvoices.AnyAsync(h => h.IssueYear == year && h.Direction == OpenItemKind.Receivable &&
                h.Number.EndsWith(suffix), ct)) throw Conflict();
        db.InvoiceSequences.Add(new() { Year = year, Series = input.Series, LastNumber = choice.Last,
            ManualSuffix = suffix, ManualPrevious = input.Previous, ManualConfirmedAt = clock.Now.ToUniversalTime() });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(year, input.Series, input.Previous, choice.Next, false);
    }

    public sealed record NumberPreview(int Year, string Series, string? Previous, string? Next, bool Taken);

    public async Task<NumberPreview> PreviewNumber(string series, int firstNumber, CancellationToken ct)
    {
        var preview = await ReadNumber(Validation.InvoiceSeries(series, firstNumber), firstNumber, clock.Today.Year, ct);
        return preview.Next is { } next && await db.Taken(preview.Year, next, ct)
            ? preview with { Taken = true } : preview;
    }

    private async Task<string?> ProposedNumber(TaxpayerDetails supplier, int year, CancellationToken ct) =>
        (await ReadNumber(supplier.Series, supplier.FirstNumber, year, ct)).Next;

    private async Task<NumberPreview> ReadNumber(string series, int firstNumber, int year, CancellationToken ct)
    {
        var counter = await db.InvoiceSequences.Where(s => s.Year == year && s.Series == series)
            .Select(s => new { s.LastNumber, s.ManualSuffix }).SingleOrDefaultAsync(ct);
        var last = counter?.LastNumber;
        var suffix = counter?.ManualSuffix ?? await db.ActiveMappings.Where(m => m.Year == year && m.Series == series)
            .Select(m => m.Suffix).FirstOrDefaultAsync(ct) ?? "";
        var previous = last is > 0 ? HistoricalNumbering.Format(year, series, last.Value, suffix) : null;
        var next = last is >= 999_999 ? null : HistoricalNumbering.Format(year, series, last + 1 ?? firstNumber, suffix);
        return new(year, series, previous, next, false);
    }

    private async Task<string> NextNumber(TaxpayerDetails supplier, int year, CancellationToken ct, string? expected = null)
    {
        // The installation lock is held here. A draft preview never reserves a number.
        var number = await ProposedNumber(supplier, year, ct) ?? throw new RuleViolation("numberLimit", 409);
        if (expected != null && expected != number) throw new RuleViolation("invoiceNumberChanged", 409);
        if (await db.Taken(year, number, ct)) throw new RuleViolation("duplicateCompanyInvoice", 409);
        var sequence = await db.InvoiceSequences.FindAsync([year, supplier.Series], ct);
        if (sequence is null)
        {
            sequence = new() { Year = year, Series = supplier.Series, LastNumber = supplier.FirstNumber - 1 };
            db.InvoiceSequences.Add(sequence);
        }
        sequence.LastNumber++;
        return number;
    }

    private void StoreDocument(InvoiceRecord invoice, InvoiceDocument document, DateTimeOffset now, InvoiceStatus status)
    {
        var content = pdf.Render(document);
        invoice.Number = document.Number;
        invoice.CustomerName = document.Customer.Name;
        invoice.Total = document.Totals.Total;
        invoice.IssuedAt = now;
        invoice.IssueDate = document.IssueDate;
        invoice.DueDate = document.DueDate;
        invoice.Status = status;
        invoice.Version++;
        db.Documents.Add(new()
        {
            InvoiceId = invoice.Id, SnapshotJson = JsonSerializer.Serialize(document),
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)), Pdf = content
        });
    }

    private async Task<TaxpayerDetails> RequireTaxpayer(CancellationToken ct) =>
        await directory.InvoiceSupplier(clock.Today, ct) ?? throw new RuleViolation("taxpayerRequired", 409);

    private async Task<InvoiceRecord> FindInvoice(Guid id, CancellationToken ct) =>
        await db.Invoices.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new RuleViolation("invoiceNotFound", 404);

    private async Task<InvoiceRecord> LockInvoice(Guid id, CancellationToken ct) =>
        await db.LockInvoice(id, ct) ?? throw new RuleViolation("invoiceNotFound", 404);

    private static void RequireVersion(InvoiceRecord invoice, int version)
    {
        if (invoice.Status != InvoiceStatus.Draft)
            throw new RuleViolation("immutableInvoice", 409);
        if (invoice.Version != version)
            throw new RuleViolation("staleInvoice", 409);
    }

    private static InvoiceRoute Classify(DraftInput draft, CustomerDetails customer, TaxpayerDetails? taxpayer) =>
        InvoiceEligibility.Classify(customer.Kind, customer.TaxEstablishment, draft.ServiceRecipientCountry,
            draft.VatScope, taxpayer?.VatStatus ?? VatStatus.Unknown, draft.GeneralRuleServices, draft.VatTreatment,
            taxpayer?.Form ?? TaxpayerForm.Obrt);

    private static void RequireOrdinaryRoute(InvoiceRoute route)
    {
        if (route == InvoiceRoute.Ordinary)
            return;
        throw new RuleViolation(route switch
        {
            InvoiceRoute.NeedsClassification => "needsClassification",
            InvoiceRoute.ConsumerUnsupported => "consumerUnsupported",
            InvoiceRoute.DomesticUnsupported => "domesticUnsupported",
            InvoiceRoute.ReviewVatTerritory => "reviewVatTerritory",
            _ => "unsupportedInvoice"
        }, 409);
    }

    private void AddEvent(InvoiceRecord invoice, string action, Guid? related = null) =>
        db.InvoiceEvents.Add(new()
        {
            InvoiceId = invoice.Id, Action = action, Version = invoice.Version, OccurredAt = clock.Now, RelatedId = related
        });

    private static InvoiceSummary Summarize(InvoiceRecord invoice) =>
        new(invoice.Id, invoice.Number, invoice.CustomerName, invoice.Status, invoice.Currency, invoice.Total,
            invoice.Paid, invoice.Status switch
            {
                InvoiceStatus.Issued when invoice.Paid == invoice.Total => PaymentStatus.Paid,
                InvoiceStatus.Issued when invoice.Paid > 0m => PaymentStatus.PartiallyPaid,
                InvoiceStatus.Issued => PaymentStatus.Unpaid,
                _ => null
            }, invoice.IssueDate, invoice.DueDate, invoice.CreatedAt, invoice.Adjusted);
}
