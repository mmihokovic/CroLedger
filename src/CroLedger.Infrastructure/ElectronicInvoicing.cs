using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed class ElectronicInvoicing(CroLedgerDb db, BusinessDirectory directory, CompanyLedger books,
    BusinessClock clock, InstallationMode mode)
{
    public async Task<DomesticRouteView> Classify(DomesticRouteRequest input, CancellationToken ct)
    {
        var profile = await directory.FiscalProfile(input.Date, ct);
        var route = Fiscalisation.Classify(input.Date, profile.VatStatus, input.Direction, input.Audience,
            input.Domestic, input.Payment, input.Article39);
        var deadline = route == FiscalRoute.ElectronicInvoice && input.Direction == OpenItemKind.Payable
            ? Fiscalisation.ReceiptDeadline(input.Date) : (DateOnly?)null;
        return new(route, deadline, profile.VatStatus);
    }

    public async Task<ElectronicInvoiceView> Prepare(ElectronicDraft input, string actor, CancellationToken ct)
    {
        if (input.Id == Guid.Empty || input.IssueDate > clock.Today)
            throw new RuleViolation("electronicInvoiceFields");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var supplier = await directory.FiscalProfile(input.IssueDate, ct);
        var route = Fiscalisation.Classify(input.IssueDate, supplier.VatStatus, OpenItemKind.Receivable,
            input.Audience, true, InvoicePaymentMethod.Transfer, false);
        if (route is not (FiscalRoute.ElectronicInvoice or FiscalRoute.PublicProcurement))
            throw new RuleViolation("electronicInvoiceRoute", 409);
        if (supplier.Form == TaxpayerForm.Jdoo && input.Kind != ElectronicKind.Invoice)
            throw new RuleViolation("electronicInvoiceType");
        var xml = CroatianUbl.Write(input, supplier, mode.IsDemo);
        var record = await Archive(input.Id, OpenItemKind.Receivable, route, xml, null, null, input.Channel, actor, ct);
        await tx.CommitAsync(ct);
        return await View(record, ct);
    }

    public async Task<ElectronicInvoiceView> Receive(ElectronicIntake input, string actor, CancellationToken ct)
    {
        if (input.Id == Guid.Empty || input.ReceivedOn > clock.Today || input.ReceivedOn.Year < 2026)
            throw new RuleViolation("electronicInvoiceFields");
        var reference = Validation.Require(input.ReceiptReference, 250, "channelReferenceRequired");
        var content = input.Document.Content;
        if (!input.Document.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            throw new RuleViolation("electronicInvoiceXml");
        var document = CroatianUbl.Read(content);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var supplier = await directory.FiscalProfile(input.ReceivedOn, ct);
        if (supplier.Form == TaxpayerForm.Jdoo && document.Kind != ElectronicKind.Invoice)
            throw new RuleViolation("electronicInvoiceType");
        if (document.BuyerOib != supplier.Oib || document.SupplierOib == supplier.Oib || document.IssueDate > input.ReceivedOn)
            throw new RuleViolation("electronicInvoiceRecipient");
        var route = Fiscalisation.Classify(input.ReceivedOn, supplier.VatStatus, OpenItemKind.Payable,
            input.Audience, true, InvoicePaymentMethod.Transfer, false);
        if (route is not (FiscalRoute.ElectronicInvoice or FiscalRoute.PublicProcurement))
            throw new RuleViolation("electronicInvoiceRoute");
        var record = await Archive(input.Id, OpenItemKind.Payable, route, content, input.ReceivedOn, reference, input.Channel, actor, ct);
        await tx.CommitAsync(ct);
        return await View(record, ct);
    }

    public async Task<ElectronicInvoicePage> List(int page, CancellationToken ct)
    {
        var profile = await directory.FiscalProfile(null, ct);
        const int pageSize = 50;
        if (page is < 1 or > int.MaxValue / pageSize)
            throw new RuleViolation("bookPeriod");
        var entries = await db.ElectronicInvoices.AsNoTracking().Include(row => row.Evidence)
            .OrderByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id)
            .Skip((page - 1) * pageSize).Take(pageSize + 1).ToListAsync(ct);
        var items = entries.Take(pageSize).ToArray();
        var ids = items.Select(row => row.Id).ToArray();
        var posted = (await db.OpenItems.Where(row => ids.Contains(row.Id)).Select(row => row.Id).ToListAsync(ct)).ToHashSet();
        var views = items.Select(row => View(row, posted.Contains(row.Id))).ToArray();
        if (profile.Form == TaxpayerForm.Obrt) await AddReportingTasks(views, null, ct);
        return new(views, entries.Count > pageSize);
    }

    internal async Task<ElectronicInvoiceView[]> ForYear(int year, CancellationToken ct)
    {
        var rows = await db.ElectronicInvoices.AsNoTracking().Include(r => r.Evidence)
            .Where(r => (r.ReceivedOn ?? r.IssueDate).Year == year || r.Evidence.Any(e => e.EventOn.Year == year))
            .OrderBy(r => r.Id).ToArrayAsync(ct);
        var views = rows.Select(r => View(r, false, year)).ToArray();
        await AddReportingTasks(views, year, ct);
        return views;
    }

    private IQueryable<StandaloneReceipt> Unreported() => db.StandaloneReceipts.AsNoTracking().Where(r =>
        r.Currency == "EUR" && r.Channel == ReceiptChannel.NonCash && r.Treatment == ReceiptTreatment.Turnover &&
        r.ReversalId == null && !db.FiscalEvidence.Any(e => e.ReceiptId == r.Id && !e.Failed));

    // Number matches are prompts for review only. The operator must explicitly select a receipt.
    private async Task AddReportingTasks(ElectronicInvoiceView[] views, int? year, CancellationToken ct)
    {
        var numbers = views.Where(v => v.Direction == OpenItemKind.Receivable &&
                v.Document.Kind is ElectronicKind.Invoice or ElectronicKind.Final)
            .Select(v => v.Document.Number).Distinct().ToArray();
        if (numbers.Length == 0) return;
        var query = Unreported().Where(r => numbers.Contains(r.DocumentNumber));
        if (year is { } y) query = query.Where(r => r.ReceivedOn.Year == y);
        var pending = (await query.OrderBy(r => r.ReceivedOn).Select(r => new { r.DocumentNumber, r.ReceivedOn })
            .ToListAsync(ct)).ToLookup(r => r.DocumentNumber);
        for (var i = 0; i < views.Length; i++)
        {
            var view = views[i];
            if (view.Direction != OpenItemKind.Receivable || view.Document.Kind is ElectronicKind.Advance or ElectronicKind.Credit)
                continue;
            var dates = pending[view.Document.Number].Where(r => r.ReceivedOn >= view.Document.IssueDate)
                .Select(r => Fiscalisation.ReportingDeadline(r.ReceivedOn)).Distinct();
            views[i] = view with { Outstanding = [.. view.Outstanding, .. dates.Select(d => new FiscalTask(FiscalAction.Collection, d))] };
        }
    }

    public async Task<ElectronicInvoiceView> Detail(Guid id, CancellationToken ct) => await View(await Get(id, ct), ct);

    public async Task<IReadOnlyList<FiscalCollection>> Collections(Guid id, CancellationToken ct)
    {
        var profile = await directory.FiscalProfile(null, ct);
        if (profile.Form == TaxpayerForm.Obrt)
        {
            var row = await Get(id, ct);
            if (row.Direction != OpenItemKind.Receivable) return [];
            var doc = BusinessDirectory.FromJson<ElectronicDocument>(row.Snapshot);
            if (doc.Kind is ElectronicKind.Advance or ElectronicKind.Credit) return [];
            var used = row.Evidence.Where(e => !e.Failed && e.Action == FiscalAction.Collection).Select(e => e.ReceiptId);
            var paid = await db.StandaloneReceipts.Where(r => used.Contains(r.Id)).SumAsync(r => r.Amount, ct);
            return await Unreported().Where(r => r.DocumentNumber == row.Number &&
                r.ReceivedOn >= row.IssueDate && r.Amount <= doc.Payable - paid)
                .OrderBy(r => r.ReceivedOn).ThenBy(r => r.Id)
                .Select(r => new FiscalCollection(r.Id, r.ReceivedOn, r.Reference, r.Amount)).ToListAsync(ct);
        }
        var records = await (from line in db.BankLines
                             join entry in db.Journal on line.EntryId equals entry.Id
                             where line.Amount > 0m && line.MatchJson != null &&
                                 entry.Lines.Any(posting => posting.OpenItemId == id)
                             orderby line.Date descending, line.Id
                             select new { line.Id, line.Date, line.Reference, line.MatchJson }).AsNoTracking().ToListAsync(ct);
        return records.Select(line => new FiscalCollection(line.Id, line.Date, line.Reference,
            AllocationFor(line.MatchJson!, id).EuroAmount)).ToArray();
    }

    public async Task<AttachmentInput> Xml(Guid id, CancellationToken ct)
    {
        await directory.FiscalProfile(null, ct);
        var xml = await db.ElectronicInvoices.Where(row => row.Id == id).Select(row => row.OriginalXml).SingleOrDefaultAsync(ct)
            ?? throw new RuleViolation("electronicInvoiceMissing", 404);
        return new($"{(mode.IsDemo ? "demo-" : "")}e-racun-{id:N}.xml", xml);
    }

    public async Task<AttachmentInput> Payload(Guid id, FiscalPayloadInput input, CancellationToken ct)
    {
        await directory.FiscalProfile(null, ct);
        var row = await Get(id, ct);
        var document = BusinessDirectory.FromJson<ElectronicDocument>(row.Snapshot);
        var request = Guid.CreateVersion7();
        var timestamp = clock.LocalNow;
        byte[] content;
        if (input.Action == FiscalAction.IssueFiscalisation && row.Direction == OpenItemKind.Receivable ||
            input.Action == FiscalAction.ReceiptFiscalisation && row.Direction == OpenItemKind.Payable)
            content = CroatianUbl.FiscalisationPayload(row.OriginalXml, row.Direction, request, timestamp);
        else if (input.Action == FiscalAction.Collection && row.Direction == OpenItemKind.Receivable && input.BankLineId is { } lineId)
        {
            var line = await Collection(id, lineId, ct);
            content = CroatianUbl.CollectionPayload(document, request, timestamp, line.Date, line.Amount);
        }
        else if (input.Action == FiscalAction.Rejection && row.Direction == OpenItemKind.Payable &&
            input.EventOn is { } eventOn && eventOn >= row.ReceivedOn && eventOn <= clock.Today)
            content = CroatianUbl.RejectionPayload(document, request, timestamp, eventOn,
                Validation.Require(input.Reason, 250, "bookDescription"));
        else
            throw new RuleViolation("fiscalEvidenceAction");
        return new($"{(mode.IsDemo ? "demo-" : "")}unsigned-request-{request:N}.xml", content);
    }

    public async Task<ElectronicInvoiceView> RecordEvidence(Guid id, FiscalEvidenceInput input, string actor, CancellationToken ct)
    {
        var reference = Validation.Require(input.Reference, 250, "bookReference");
        var reason = Validation.Optional(input.Reason, 250, "bookDescription");
        if (input.Id == Guid.Empty || input.EventOn > clock.Today)
            throw new RuleViolation("electronicInvoiceFields");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var taxpayer = await directory.FiscalProfile(null, ct);
        var trade = taxpayer.Form == TaxpayerForm.Obrt;
        var row = await Get(id, ct);
        var prior = await db.FiscalEvidence.FindAsync([input.Id], ct);
        if (prior is not null)
        {
            if (prior.InvoiceId != id || prior.Action != input.Action || prior.EventOn != input.EventOn ||
                prior.Reference != reference || prior.Reason != reason || (prior.ReceiptId ?? prior.BankLineId) != input.BankLineId || prior.Failed != input.Failed)
                throw new RuleViolation("fiscalEvidenceConflict", 409);
            return await View(row, ct);
        }
        if (input.Failed && reason is null) throw new RuleViolation("bookDescription");
        if (row.Evidence.Any(evidence => !evidence.Failed && evidence.Action == input.Action &&
            (evidence.ReceiptId ?? evidence.BankLineId) == input.BankLineId))
            throw new RuleViolation("fiscalEvidenceConflict", 409);
        var earliest = row.ReceivedOn ?? row.IssueDate;
        if (input.EventOn < earliest)
            throw new RuleViolation("electronicInvoiceFields");
        if (input.Action != FiscalAction.Collection && input.BankLineId is not null)
            throw new RuleViolation("bankAllocation");

        var exchanged = row.Evidence.FirstOrDefault(evidence => !evidence.Failed && evidence.Action == FiscalAction.Exchange);
        var dueOn = input.Action switch
        {
            FiscalAction.Exchange when row.Direction == OpenItemKind.Receivable => row.IssueDate,
            FiscalAction.IssueFiscalisation when row.Direction == OpenItemKind.Receivable => row.IssueDate,
            FiscalAction.ReceiptFiscalisation when row.Direction == OpenItemKind.Payable => Fiscalisation.ReceiptDeadline(earliest),
            FiscalAction.Rejection when row.Direction == OpenItemKind.Payable && reason is not null => Fiscalisation.ReportingDeadline(input.EventOn),
            FiscalAction.Collection when row.Direction == OpenItemKind.Receivable && exchanged is not null =>
                await CollectionDeadline(row.Id, input, ct),
            _ => throw new RuleViolation("fiscalEvidenceAction")
        };
        if (input.Action == FiscalAction.Rejection && await db.OpenItems.AnyAsync(item => item.Id == row.Id, ct))
            throw new RuleViolation("postedInvoiceRejection", 409);

        if (trade) await db.RequireOpenYear(input.EventOn.Year, ct);
        db.FiscalEvidence.Add(new()
        {
            Id = input.Id, InvoiceId = id, Action = input.Action, EventOn = input.EventOn, DueOn = dueOn,
            Reference = reference, Reason = reason, Failed = input.Failed, BankLineId = trade ? null : input.BankLineId,
            ReceiptId = trade ? input.BankLineId : null, RecordedBy = actor, RecordedAt = clock.Now
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await View(row, ct);
    }

    public async Task<OpenItemView> Post(Guid id, ElectronicPosting input, string actor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var row = await Get(id, ct);
        var exchange = row.Evidence.SingleOrDefault(evidence => !evidence.Failed && evidence.Action == FiscalAction.Exchange)
            ?? throw new RuleViolation("exchangeEvidenceRequired", 409);
        if (row.Evidence.Any(evidence => !evidence.Failed && evidence.Action == FiscalAction.Rejection))
            throw new RuleViolation("postedInvoiceRejection", 409);
        var document = BusinessDirectory.FromJson<ElectronicDocument>(row.Snapshot);
        var otherIsSupplier = row.Direction == OpenItemKind.Payable;
        var result = await books.RecordInvoiceUnderLock(new CompanyInvoiceInput(row.Id, row.Direction,
            otherIsSupplier ? document.SupplierName : document.BuyerName, otherIsSupplier ? document.SupplierOib : document.BuyerOib,
            document.Number, document.IssueDate, input.AccountingDate, document.DueDate, "eRačun " + document.Number,
            document.Net, document.Tax, input.DeductibleVat, input.ExpenseAccount, exchange.Reference,
            new AttachmentInput("eracun.xml", row.OriginalXml), ReceivedOn: row.ReceivedOn, VatDate: input.VatDate), actor, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<DateOnly> CollectionDeadline(Guid invoiceId, FiscalEvidenceInput input, CancellationToken ct)
    {
        if (input.BankLineId is not { } lineId)
            throw new RuleViolation("bankAllocation");
        var line = await Collection(invoiceId, lineId, ct);
        if (line.Date != input.EventOn)
            throw new RuleViolation("bankAllocation");
        return Fiscalisation.ReportingDeadline(line.Date);
    }

    private async Task<FiscalCollection> Collection(Guid invoiceId, Guid lineId, CancellationToken ct) =>
        (await Collections(invoiceId, ct)).SingleOrDefault(line => line.Id == lineId)
        ?? throw new RuleViolation("bankAllocation");

    private static AllocationInput AllocationFor(string matchJson, Guid invoiceId) =>
        BusinessDirectory.FromJson<BankMatchInput>(matchJson).Allocations.SingleOrDefault(item => item.ItemId == invoiceId)
        ?? throw new RuleViolation("bankAllocation");

    private async Task<ElectronicInvoiceRecord> Archive(Guid id, OpenItemKind direction, FiscalRoute route, byte[] xml,
        DateOnly? received, string? receiptReference, FiscalChannel channel, string actor, CancellationToken ct)
    {
        var document = CroatianUbl.Read(xml);
        if (!Enum.IsDefined(channel)) throw new RuleViolation("electronicInvoiceFields");
        var issueYear = document.IssueDate.Year;
        var digest = Convert.ToHexStringLower(SHA256.HashData(xml));
        if (direction == OpenItemKind.Receivable && await db.OpenItems.AnyAsync(row => row.ReceiptSnapshot != null &&
            row.Kind == OpenItemKind.Receivable && row.Number == document.Number && row.DocumentDate.Year == issueYear, ct))
            throw new RuleViolation("duplicateCompanyInvoice", 409);
        var previous = await db.ElectronicInvoices.Include(row => row.Evidence).FirstOrDefaultAsync(row => row.Id == id ||
            row.Direction == direction && row.SupplierOib == document.SupplierOib && row.IssueYear == issueYear && row.Number == document.Number, ct);
        if (previous is not null)
        {
            if (previous.Channel != channel || previous.Direction != direction || previous.Route != route || previous.Sha256 != digest || previous.ReceivedOn != received ||
                (received is not null && previous.Evidence.FirstOrDefault(row => row.Action == FiscalAction.Exchange)?.Reference != receiptReference))
                throw new RuleViolation("duplicateCompanyInvoice", 409);
            return previous;
        }
        await db.RequireOpenYear((received ?? document.IssueDate).Year, ct);
        if (direction == OpenItemKind.Receivable)
        {
            if (await db.ActiveHistory.AnyAsync(h => h.Issued.Year == issueYear && h.Number == document.Number, ct) ||
                await db.TradeSales.AnyAsync(s => s.Year == issueYear && s.Number == document.Number, ct) ||
                await db.Invoices.AnyAsync(s => s.IssueDate!.Value.Year == issueYear && s.Number == document.Number, ct))
                throw new RuleViolation("duplicateCompanyInvoice", 409);
            if (document.OriginalNumber is not null)
                await VerifyReference(document, ct);
        }
        var record = new ElectronicInvoiceRecord
        {
            Id = id, Direction = direction, Channel = channel, Route = route, IssueDate = document.IssueDate, IssueYear = issueYear,
            Number = document.Number, SupplierOib = document.SupplierOib, ReceivedOn = received,
            Snapshot = JsonSerializer.Serialize(document), OriginalXml = xml, Sha256 = digest, RecordedBy = actor, RecordedAt = clock.Now
        };
        if (received is { } receivedOn)
            record.Evidence.Add(new()
            {
                Id = Guid.CreateVersion7(), InvoiceId = id, Action = FiscalAction.Exchange, EventOn = receivedOn,
                Reference = receiptReference!, RecordedAt = clock.Now, RecordedBy = actor
            });
        db.ElectronicInvoices.Add(record);
        await db.SaveChangesAsync(ct);
        return record;
    }

    private async Task VerifyReference(ElectronicDocument doc, CancellationToken ct)
    {
        var source = await db.ElectronicInvoices.AsNoTracking().Where(r => r.Direction == OpenItemKind.Receivable &&
            r.Number == doc.OriginalNumber && r.IssueDate == doc.OriginalDate).Select(r => r.Snapshot).SingleOrDefaultAsync(ct);
        if (source is null) throw new RuleViolation("fiscalOriginal", 409);
        var original = BusinessDirectory.FromJson<ElectronicDocument>(source);
        if (original.BuyerOib != doc.BuyerOib || original.Kind == ElectronicKind.Credit ||
            (doc.Kind == ElectronicKind.Final && original.Kind != ElectronicKind.Advance))
            throw new RuleViolation("fiscalOriginal", 409);
        var prior = await db.ElectronicInvoices.AsNoTracking()
            .Where(r => r.Direction == OpenItemKind.Receivable && r.IssueDate >= original.IssueDate)
            .Select(r => r.Snapshot).ToListAsync(ct);
        var applied = prior.Select(BusinessDirectory.FromJson<ElectronicDocument>)
            .Where(d => d.OriginalNumber == original.Number && d.OriginalDate == original.IssueDate)
            .Sum(d => d.Kind == ElectronicKind.Final ? d.Prepaid : d.Net + d.Tax);
        if (applied + (doc.Kind == ElectronicKind.Final ? doc.Prepaid : doc.Net + doc.Tax) > original.Net + original.Tax)
            throw new RuleViolation("fiscalOriginal", 409);
    }

    private async Task<ElectronicInvoiceRecord> Get(Guid id, CancellationToken ct) =>
        await db.ElectronicInvoices.Include(row => row.Evidence).SingleOrDefaultAsync(row => row.Id == id, ct)
        ?? throw new RuleViolation("electronicInvoiceMissing", 404);

    private async Task<ElectronicInvoiceView> View(ElectronicInvoiceRecord row, CancellationToken ct)
    {
        ElectronicInvoiceView[] views = [View(row, await db.OpenItems.AnyAsync(item => item.Id == row.Id, ct))];
        if ((await directory.FiscalProfile(null, ct)).Form == TaxpayerForm.Obrt)
            await AddReportingTasks(views, null, ct);
        return views[0];
    }

    private ElectronicInvoiceView View(ElectronicInvoiceRecord row, bool posted, int? year = null)
    {
        var evidence = row.Evidence.Where(e => year is null || e.EventOn.Year <= year ||
            e.Action is FiscalAction.Exchange or FiscalAction.IssueFiscalisation or FiscalAction.ReceiptFiscalisation).ToArray();
        var hasExchange = evidence.Any(item => !item.Failed && item.Action == FiscalAction.Exchange);
        var tasks = new List<FiscalTask>();
        if (row.Direction == OpenItemKind.Payable)
        {
            if (!evidence.Any(item => !item.Failed && item.Action == FiscalAction.ReceiptFiscalisation))
                tasks.Add(new(FiscalAction.ReceiptFiscalisation, Fiscalisation.ReceiptDeadline(row.ReceivedOn!.Value)));
            var rejection = evidence.Where(e => e.Action == FiscalAction.Rejection).ToArray();
            if (rejection.Length > 0 && rejection.All(e => e.Failed))
                tasks.Add(new(FiscalAction.Rejection, rejection.Min(e => e.DueOn)));
        }
        else
        {
            if (!hasExchange)
                tasks.Add(new(FiscalAction.Exchange, row.IssueDate));
            if (!evidence.Any(item => !item.Failed && item.Action == FiscalAction.IssueFiscalisation))
                tasks.Add(new(FiscalAction.IssueFiscalisation, row.IssueDate));
        }
        return new(row.Id, row.Direction, row.Route, BusinessDirectory.FromJson<ElectronicDocument>(row.Snapshot),
            row.ReceivedOn, row.Sha256, mode.IsDemo, posted, evidence.OrderBy(item => item.RecordedAt).ThenBy(item => item.Id).Select(item =>
                new FiscalEvidenceView(item.Id, item.Action, item.EventOn, item.DueOn, item.Reference, item.Reason,
                    item.ReceiptId ?? item.BankLineId, item.RecordedBy, item.Failed)).ToArray(), tasks, row.Channel);
    }
}
