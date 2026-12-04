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
        var profile = await directory.RequireCompany(ct);
        var route = Fiscalisation.Classify(input.Date, profile.VatStatus, input.Direction, input.Audience,
            input.Domestic, input.Payment, input.Article39);
        var deadline = route == FiscalRoute.ElectronicInvoice && input.Direction == OpenItemKind.Payable
            ? Fiscalisation.ReceiptDeadline(input.Date) : (DateOnly?)null;
        return new(route, deadline);
    }

    public async Task<ElectronicInvoiceView> Prepare(ElectronicDraft input, string actor, CancellationToken ct)
    {
        if (input.Id == Guid.Empty || input.IssueDate > clock.Today)
            throw new RuleViolation("electronicInvoiceFields");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var supplier = await directory.RequireCompany(ct);
        var route = Fiscalisation.Classify(input.IssueDate, supplier.VatStatus, OpenItemKind.Receivable,
            input.Audience, true, InvoicePaymentMethod.Transfer, false);
        if (route is not (FiscalRoute.ElectronicInvoice or FiscalRoute.PublicProcurement))
            throw new RuleViolation("electronicInvoiceRoute", 409);
        var xml = CroatianUbl.Write(input, supplier, mode.IsDemo);
        var record = await Archive(input.Id, OpenItemKind.Receivable, route, xml, null, null, actor, ct);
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
        var supplier = await directory.RequireCompany(ct);
        if (document.BuyerOib != supplier.Oib || document.SupplierOib == supplier.Oib || document.IssueDate > input.ReceivedOn)
            throw new RuleViolation("electronicInvoiceRecipient");
        var route = Fiscalisation.Classify(input.ReceivedOn, supplier.VatStatus, OpenItemKind.Payable,
            input.Audience, true, InvoicePaymentMethod.Transfer, false);
        if (route is not (FiscalRoute.ElectronicInvoice or FiscalRoute.PublicProcurement))
            throw new RuleViolation("electronicInvoiceRoute");
        var record = await Archive(input.Id, OpenItemKind.Payable, route, content, input.ReceivedOn, reference, actor, ct);
        await tx.CommitAsync(ct);
        return await View(record, ct);
    }

    public async Task<ElectronicInvoicePage> List(int page, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        const int pageSize = 50;
        if (page is < 1 or > int.MaxValue / pageSize)
            throw new RuleViolation("bookPeriod");
        var entries = await db.ElectronicInvoices.AsNoTracking().Include(row => row.Evidence)
            .OrderByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id)
            .Skip((page - 1) * pageSize).Take(pageSize + 1).ToListAsync(ct);
        var items = entries.Take(pageSize).ToArray();
        var ids = items.Select(row => row.Id).ToArray();
        var posted = (await db.OpenItems.Where(row => ids.Contains(row.Id)).Select(row => row.Id).ToListAsync(ct)).ToHashSet();
        return new(items.Select(row => View(row, posted.Contains(row.Id))).ToArray(), entries.Count > pageSize);
    }

    public async Task<IReadOnlyList<FiscalCollection>> Collections(Guid id, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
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
        await directory.RequireCompany(ct);
        var xml = await db.ElectronicInvoices.Where(row => row.Id == id).Select(row => row.OriginalXml).SingleOrDefaultAsync(ct)
            ?? throw new RuleViolation("electronicInvoiceMissing", 404);
        return new($"{(mode.IsDemo ? "demo-" : "")}e-racun-{id:N}.xml", xml);
    }

    public async Task<AttachmentInput> Payload(Guid id, FiscalPayloadInput input, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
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
            var (line, allocation) = await Collection(id, lineId, ct);
            content = CroatianUbl.CollectionPayload(document, request, timestamp, line.Date, allocation.EuroAmount);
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
        await directory.RequireCompany(ct);
        var row = await Get(id, ct);
        var prior = await db.FiscalEvidence.FindAsync([input.Id], ct);
        if (prior is not null)
        {
            if (prior.InvoiceId != id || prior.Action != input.Action || prior.EventOn != input.EventOn ||
                prior.Reference != reference || prior.Reason != reason || prior.BankLineId != input.BankLineId)
                throw new RuleViolation("fiscalEvidenceConflict", 409);
            return await View(row, ct);
        }
        if (row.Evidence.Any(evidence => evidence.Action == input.Action && evidence.BankLineId == input.BankLineId))
            throw new RuleViolation("fiscalEvidenceConflict", 409);
        var earliest = row.ReceivedOn ?? row.IssueDate;
        if (input.EventOn < earliest)
            throw new RuleViolation("electronicInvoiceFields");
        if (input.Action != FiscalAction.Collection && input.BankLineId is not null)
            throw new RuleViolation("bankAllocation");

        var exchanged = row.Evidence.FirstOrDefault(evidence => evidence.Action == FiscalAction.Exchange);
        var dueOn = input.Action switch
        {
            FiscalAction.Exchange when row.Direction == OpenItemKind.Receivable => row.IssueDate,
            FiscalAction.IssueFiscalisation when row.Direction == OpenItemKind.Receivable && exchanged is not null => exchanged.EventOn,
            FiscalAction.ReceiptFiscalisation when row.Direction == OpenItemKind.Payable => Fiscalisation.ReceiptDeadline(earliest),
            FiscalAction.Rejection when row.Direction == OpenItemKind.Payable && reason is not null => Fiscalisation.ReportingDeadline(input.EventOn),
            FiscalAction.Collection when row.Direction == OpenItemKind.Receivable && exchanged is not null =>
                await CollectionDeadline(row.Id, input, ct),
            _ => throw new RuleViolation("fiscalEvidenceAction")
        };
        if (input.Action == FiscalAction.Rejection && await db.OpenItems.AnyAsync(item => item.Id == row.Id, ct))
            throw new RuleViolation("postedInvoiceRejection", 409);

        db.FiscalEvidence.Add(new()
        {
            Id = input.Id, InvoiceId = id, Action = input.Action, EventOn = input.EventOn, DueOn = dueOn,
            Reference = reference, Reason = reason, BankLineId = input.BankLineId, RecordedBy = actor, RecordedAt = clock.Now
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
        var exchange = row.Evidence.SingleOrDefault(evidence => evidence.Action == FiscalAction.Exchange)
            ?? throw new RuleViolation("exchangeEvidenceRequired", 409);
        if (row.Evidence.Any(evidence => evidence.Action == FiscalAction.Rejection))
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
        var (line, _) = await Collection(invoiceId, lineId, ct);
        if (line.Date != input.EventOn)
            throw new RuleViolation("bankAllocation");
        return Fiscalisation.ReportingDeadline(line.Date);
    }

    private async Task<(CompanyBankLine Line, AllocationInput Allocation)> Collection(Guid invoiceId, Guid lineId, CancellationToken ct)
    {
        var line = await db.BankLines.AsNoTracking().SingleOrDefaultAsync(row => row.Id == lineId && row.Amount > 0m, ct);
        if (line?.MatchJson is null)
            throw new RuleViolation("bankAllocation");
        return (line, AllocationFor(line.MatchJson, invoiceId));
    }

    private static AllocationInput AllocationFor(string matchJson, Guid invoiceId) =>
        BusinessDirectory.FromJson<BankMatchInput>(matchJson).Allocations.SingleOrDefault(item => item.ItemId == invoiceId)
        ?? throw new RuleViolation("bankAllocation");

    private async Task<ElectronicInvoiceRecord> Archive(Guid id, OpenItemKind direction, FiscalRoute route, byte[] xml,
        DateOnly? received, string? receiptReference, string actor, CancellationToken ct)
    {
        var document = CroatianUbl.Read(xml);
        var issueYear = document.IssueDate.Year;
        var digest = Convert.ToHexStringLower(SHA256.HashData(xml));
        if (direction == OpenItemKind.Receivable && await db.OpenItems.AnyAsync(row => row.ReceiptSnapshot != null &&
            row.Kind == OpenItemKind.Receivable && row.Number == document.Number && row.DocumentDate.Year == issueYear, ct))
            throw new RuleViolation("duplicateCompanyInvoice", 409);
        var previous = await db.ElectronicInvoices.Include(row => row.Evidence).FirstOrDefaultAsync(row => row.Id == id ||
            row.Direction == direction && row.SupplierOib == document.SupplierOib && row.IssueYear == issueYear && row.Number == document.Number, ct);
        if (previous is not null)
        {
            if (previous.Direction != direction || previous.Route != route || previous.Sha256 != digest || previous.ReceivedOn != received ||
                (received is not null && previous.Evidence.FirstOrDefault(row => row.Action == FiscalAction.Exchange)?.Reference != receiptReference))
                throw new RuleViolation("duplicateCompanyInvoice", 409);
            return previous;
        }
        var record = new ElectronicInvoiceRecord
        {
            Id = id, Direction = direction, Route = route, IssueDate = document.IssueDate, IssueYear = issueYear,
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

    private async Task<ElectronicInvoiceRecord> Get(Guid id, CancellationToken ct) =>
        await db.ElectronicInvoices.Include(row => row.Evidence).SingleOrDefaultAsync(row => row.Id == id, ct)
        ?? throw new RuleViolation("electronicInvoiceMissing", 404);

    private async Task<ElectronicInvoiceView> View(ElectronicInvoiceRecord row, CancellationToken ct) =>
        View(row, await db.OpenItems.AnyAsync(item => item.Id == row.Id, ct));

    private ElectronicInvoiceView View(ElectronicInvoiceRecord row, bool posted)
    {
        var hasExchange = row.Evidence.Any(item => item.Action == FiscalAction.Exchange);
        var tasks = new List<FiscalTask>();
        if (row.Direction == OpenItemKind.Payable)
        {
            if (!row.Evidence.Any(item => item.Action == FiscalAction.ReceiptFiscalisation))
                tasks.Add(new(FiscalAction.ReceiptFiscalisation, Fiscalisation.ReceiptDeadline(row.ReceivedOn!.Value)));
        }
        else
        {
            if (!hasExchange)
                tasks.Add(new(FiscalAction.Exchange, row.IssueDate));
            if (!row.Evidence.Any(item => item.Action == FiscalAction.IssueFiscalisation))
                tasks.Add(new(FiscalAction.IssueFiscalisation, row.IssueDate));
        }
        return new(row.Id, row.Direction, row.Route, BusinessDirectory.FromJson<ElectronicDocument>(row.Snapshot),
            row.ReceivedOn, row.Sha256, mode.IsDemo, posted, row.Evidence.OrderBy(item => item.RecordedAt).Select(item =>
                new FiscalEvidenceView(item.Id, item.Action, item.EventOn, item.DueOn, item.Reference, item.Reason,
                    item.BankLineId, item.RecordedBy)).ToArray(), tasks);
    }
}
