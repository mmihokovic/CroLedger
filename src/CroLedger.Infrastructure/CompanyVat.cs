using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CompanyLedger
{
    public async Task<OpenItemView> RecordEuService(EuServicePurchaseInput input, string actor, CancellationToken ct)
    {
        var partner = Validation.Require(input.Name, 150, "partnerRequired");
        var vatId = Validation.Require(input.VatId, 14, "customerEuVatIdRequired").ToUpperInvariant();
        var reference = Validation.Require(input.Evidence, 250, "channelReferenceRequired");
        var number = Validation.Require(input.Number, 100, "bookReference");
        var name = ValidateDocument(input.Document);
        var prefix = vatId.Length > 2 ? vatId[..2] : "";
        if (prefix is "" or "HR" || (prefix != "EL" && InvoiceEligibility.EuVatPrefix(prefix) != prefix) ||
            !vatId[2..].All(char.IsAsciiLetterOrDigit) || input.Id == Guid.Empty)
            throw new RuleViolation("customerEuVatIdRequired");
        if (input.IssueDate.Year < 2000 || input.ReceivedOn > clock.Today || input.ReceivedOn < input.IssueDate || input.DueDate < input.IssueDate)
            throw new RuleViolation("supplierReceivedOn");
        if (!DoubleEntry.IsMoney(input.Net) || input.Net <= 0m || input.Rate is not (5m or 13m or 25m) ||
            !DoubleEntry.IsMoney(input.Deductible))
            throw new RuleViolation("bookVatAmount");
        var vat = Money.Round(input.Net * input.Rate / 100m);
        if (input.Deductible < 0m || input.Deductible > vat)
            throw new RuleViolation("bookVatAmount");
        var signature = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var company = await directory.RequireCompany(ct);
        await RequireBookDate(input.TaxDate, ct);
        if (company.VatStatus == VatStatus.Unknown || (input.Deductible > 0m && company.VatStatus != VatStatus.Registered))
            throw new RuleViolation("bookVatAmount");
        if (company.VatIdentifier != "HR" + company.Oib)
            throw new RuleViolation("supplierVatIdRequired");
        var existing = await db.OpenItems.FindAsync([input.Id], ct);
        if (existing is not null)
        {
            if (existing.InputSha256 != signature)
                throw new RuleViolation("duplicateCompanyInvoice", 409);
            return View(existing);
        }
        if (await db.OpenItems.AnyAsync(row => row.Kind == OpenItemKind.Payable && row.PartnerIdentifier == vatId &&
            row.Number == number && row.DocumentDate.Year == input.IssueDate.Year, ct))
            throw new RuleViolation("duplicateCompanyInvoice", 409);
        var expense = await RequireGeneralAccount(input.ExpenseAccount, ct);
        var item = new CompanyOpenItem
        {
            Id = input.Id, Kind = OpenItemKind.Payable, Partner = partner, PartnerIdentifier = vatId, Number = number,
            DocumentDate = input.IssueDate, AccountingDate = input.TaxDate, ReceivedOn = input.ReceivedOn,
            DueDate = input.DueDate, Currency = "EUR", Amount = input.Net, OriginalEuro = input.Net,
            OpenAmount = input.Net, OpenEuro = input.Net, NetEuro = input.Net, VatEuro = vat,
            VatRate = input.Rate, VatDate = input.TaxDate, DeductibleVatEuro = input.Deductible,
            DocumentName = name, DocumentContent = input.Document.Content, ChannelReference = reference, InputSha256 = signature
        };
        db.OpenItems.Add(item);
        var lines = new List<BookLine>
        {
            BookLine.FromAmount(expense, input.Net + vat - input.Deductible), BookLine.FromAmount(Payables, -input.Net, item.Id)
        };
        if (vat > 0m)
            lines.Add(BookLine.FromAmount(OutputVat, -vat));
        if (input.Deductible > 0m)
            lines.Add(BookLine.FromAmount(InputVat, input.Deductible));
        AddEntry(EntryKind.EuServicePurchase, item.Id, input.TaxDate, number, partner, actor, lines);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(item);
    }

    public async Task<VatWorkpaper> VatPeriod(int year, int month, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        if (year is < 2026 or > 2099 || month is < 1 or > 12)
            throw new RuleViolation("bookPeriod");
        var start = new DateOnly(year, month, 1);
        var end = start.AddMonths(1);
        var nativeSales = db.Journal.Where(row => row.Date >= start && row.Date < end &&
            (row.Kind == EntryKind.Sale || row.Kind == EntryKind.Credit));
        var reviewedInvoices = from row in db.Journal
                               join item in db.OpenItems on row.SourceId equals item.Id
                               let vatDate = item.VatDate ?? item.AccountingDate
                               where vatDate >= start && vatDate < end && (row.Kind == EntryKind.Purchase ||
                                   row.Kind == EntryKind.ExternalSale || row.Kind == EntryKind.EuServicePurchase)
                               select row;
        var entries = await nativeSales.Concat(reviewedInvoices)
            .OrderBy(row => row.Date).ThenBy(row => row.Id).AsNoTracking().ToListAsync(ct);
        var sourceIds = entries.Select(row => row.SourceId).ToArray();
        var invoices = await db.Documents.Where(row => sourceIds.Contains(row.InvoiceId))
            .Select(row => new { row.InvoiceId, row.SnapshotJson }).ToDictionaryAsync(row => row.InvoiceId, row => row.SnapshotJson, ct);
        var items = await db.OpenItems.Where(row => sourceIds.Contains(row.Id) && row.InvoiceId == null)
            .Select(row => new { row.Id, row.Number, row.PartnerIdentifier, row.NetEuro, row.VatEuro, row.DeductibleVatEuro,
                row.VatRate, Date = row.VatDate ?? row.AccountingDate })
            .ToDictionaryAsync(row => row.Id, ct);
        var electronic = await db.ElectronicInvoices.Where(row => sourceIds.Contains(row.Id))
            .Select(row => new { row.Id, row.Snapshot }).ToDictionaryAsync(row => row.Id, row => row.Snapshot, ct);
        var lines = new List<VatWorkpaperLine>();
        var review = new List<VatReviewItem>();
        foreach (var entry in entries)
        {
            if (invoices.TryGetValue(entry.SourceId, out var snapshot))
            {
                var invoice = BusinessDirectory.FromJson<InvoiceDocument>(snapshot);
                var eu = invoice.Draft.VatTreatment == CrossBorderVatTreatment.EuReverseCharge;
                var eur = invoice.EuroTotal ?? (invoice.Draft.Currency == "EUR" ? invoice.Totals.Total : (decimal?)null);
                if (eur is null || (eu && invoice.Customer.VatIdentifier is null))
                    review.Add(new(entry.SourceId, invoice.Number!, "vatSourceReview"));
                else
                    lines.Add(new(entry.SourceId, invoice.Number!, entry.Date, invoice.Customer.VatIdentifier,
                        eu ? VatFlow.EuServiceSale : VatFlow.NonEuServiceSale, 0m, eur.Value, 0m, 0m));
                continue;
            }
            var item = items[entry.SourceId];
            var purchase = entry.Kind is EntryKind.Purchase or EntryKind.EuServicePurchase;
            var flow = entry.Kind == EntryKind.EuServicePurchase ? VatFlow.EuServicePurchase : purchase ? VatFlow.DomesticPurchase : VatFlow.DomesticSale;
            if (electronic.TryGetValue(entry.SourceId, out var xmlSnapshot))
            {
                var document = BusinessDirectory.FromJson<ElectronicDocument>(xmlSnapshot);
                var deductible = item.DeductibleVatEuro ?? 0m;
                if (document.Vat.Any(row => row.Category is not ("S" or "E")) ||
                    purchase && document.Vat.Count > 1 && deductible != 0m && deductible != document.Tax)
                {
                    review.Add(new(entry.SourceId, item.Number, "vatSourceReview"));
                    continue;
                }
                foreach (var tax in document.Vat)
                {
                    var inputVat = purchase ? (document.Vat.Count == 1 ? deductible : deductible == document.Tax ? tax.Tax : 0m) : 0m;
                    lines.Add(new(entry.SourceId, item.Number, item.Date, null, flow, tax.Rate, tax.Net, purchase ? 0m : tax.Tax, inputVat));
                }
                continue;
            }
            if (item.VatRate is null || item.NetEuro is null || item.VatEuro is null)
            {
                review.Add(new(entry.SourceId, item.Number, "vatSourceReview"));
                continue;
            }
            var chargeable = !purchase || flow == VatFlow.EuServicePurchase ? item.VatEuro.Value : 0m;
            lines.Add(new(entry.SourceId, item.Number, item.Date, item.PartnerIdentifier, flow,
                item.VatRate.Value, item.NetEuro.Value, chargeable, item.DeductibleVatEuro ?? 0m));
        }
        var taxTotal = lines.Sum(line => line.OutputVat);
        var deduction = lines.Sum(line => line.DeductibleVat);
        return new(start, end.AddDays(-1), end.AddMonths(1).AddDays(-1), lines, Totals(lines, VatFlow.EuServiceSale),
            Totals(lines, VatFlow.EuServicePurchase), review, taxTotal, deduction, taxTotal - deduction);
    }

    private static VatPartnerTotal[] Totals(IEnumerable<VatWorkpaperLine> lines, VatFlow flow) => lines.Where(line => line.Flow == flow)
        .GroupBy(line => line.PartnerVatId!, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
        .Select(group => new VatPartnerTotal(group.Key, group.Sum(line => line.Net))).ToArray();
}
