using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record TradeSale(Guid Id, DateOnly IssuedOn, TimeOnly IssuedAt, string Premise, string Device,
    int Serial, bool ByPremise, string PremiseEvidence, string OperatorCode, string OperatorOib,
    InvoiceAudience Audience, InvoicePaymentMethod Payment, string? BuyerOib, decimal Amount,
    string Reference, string? Zki, Guid? Jir, DateOnly? InterruptedOn, Guid? RefundOf, string? Qr);
public sealed record ArchiveTradeSale(TradeSale Sale, AttachmentInput Pdf);
public sealed record ReconnectSale(Guid Jir, DateOnly ConfirmedOn, string Reference);
public sealed record TradeSaleView(TradeSale Sale, string Number, FiscalRoute Route, VatStatus VatStatus,
    string Digest, DateOnly? RetryBy, ReconnectSale? Confirmation, string Actor, DateTimeOffset RecordedAt);

public sealed class TradeSales(CroLedgerDb db, BusinessDirectory directory, BusinessClock clock)
{
    internal static TradeSaleView View(TradeSaleRecord row)
    {
        var view = BusinessDirectory.FromJson<TradeSaleView>(row.Snapshot);
        return view with { Confirmation = row.Confirmation is null ? null : BusinessDirectory.FromJson<ReconnectSale>(row.Confirmation) };
    }

    public async Task<TradeSaleView[]> List(int year, CancellationToken ct)
    {
        await directory.RequireObrtProfile(ct);
        var rows = await db.TradeSales.AsNoTracking().Where(r => r.Year == year)
            .OrderByDescending(r => r.RecordedAt).ThenBy(r => r.Id).Select(r => new { r.Snapshot, r.Confirmation }).ToListAsync(ct);
        return rows.Select(r => BusinessDirectory.FromJson<TradeSaleView>(r.Snapshot) with
        {
            Confirmation = r.Confirmation is null ? null : BusinessDirectory.FromJson<ReconnectSale>(r.Confirmation)
        }).ToArray();
    }

    public async Task<byte[]> Pdf(Guid id, CancellationToken ct)
    {
        await directory.RequireObrtProfile(ct);
        return await db.TradeSales.Where(s => s.Id == id).Select(s => s.Original).SingleOrDefaultAsync(ct)
            ?? throw new RuleViolation("electronicInvoiceMissing", 404);
    }

    public async Task<TradeSaleView> Save(ArchiveTradeSale input, string actor, CancellationToken ct)
    {
        var sale = input.Sale;
        var year = sale.IssuedOn.Year;
        var pdf = input.Pdf.Content;
        if (sale.Id == Guid.Empty || sale.IssuedOn.ToDateTime(sale.IssuedAt) > clock.LocalNow ||
            sale.Serial is < 1 or > 999999999 || sale.Premise.Length is < 1 or > 20 || !sale.Premise.All(char.IsAsciiLetterOrDigit) ||
            sale.Device.Length is < 1 or > 20 || !sale.Device.All(char.IsAsciiDigit) || sale.Device[0] == '0' ||
            !Validation.ValidOib(sale.OperatorOib) || !DoubleEntry.IsMoney(decimal.Abs(sale.Amount)) || sale.Amount == 0m ||
            (sale.Amount < 0) != sale.RefundOf.HasValue || sale.Audience == InvoiceAudience.PublicProcurement ||
            (sale.Audience == InvoiceAudience.Business ? sale.BuyerOib is null || !Validation.ValidOib(sale.BuyerOib) : sale.BuyerOib != null) ||
            pdf.Length is < 5 or > 1000000 || !pdf.AsSpan().StartsWith("%PDF-"u8) ||
            !input.Pdf.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            throw new RuleViolation("tradeSaleInvalid");
        Validation.Require(sale.OperatorCode, 60, "tradeSaleInvalid");
        Validation.Require(sale.Reference, 250, "tradeSaleInvalid");
        Validation.Require(sale.PremiseEvidence, 250, "tradeSaleInvalid");
        var number = FormattableString.Invariant($"{sale.Serial}/{sale.Premise}/{sale.Device}");
        var hash = Convert.ToHexStringLower(SHA256.HashData(pdf));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        var prior = await db.TradeSales.AsNoTracking().SingleOrDefaultAsync(r => r.Id == sale.Id ||
            (r.Year == year && r.Number == number), ct);
        if (prior is not null)
        {
            var existing = View(prior);
            if (existing.Digest != hash || (sale with { Id = existing.Sale.Id }) != existing.Sale)
                throw new RuleViolation("duplicateCompanyInvoice", 409);
            return existing;
        }
        await db.RequireOpenYear(year, ct);
        var profile = await directory.FiscalProfile(sale.IssuedOn, ct);
        var article39 = sale.Audience == InvoiceAudience.Business && sale.Payment != InvoicePaymentMethod.Transfer &&
            (year >= 2027 || profile.VatStatus == VatStatus.Registered);
        var route = Fiscalisation.Classify(sale.IssuedOn, profile.VatStatus, OpenItemKind.Receivable,
            sale.Audience, true, sale.Payment, article39);
        if (route == FiscalRoute.ElectronicInvoice || sale.BuyerOib == profile.Oib)
            throw new RuleViolation("electronicInvoiceRoute", 409);
        if (route == FiscalRoute.Ordinary)
        {
            if (sale.Jir != null || sale.Zki != null || sale.InterruptedOn != null || sale.Qr != null)
                throw new RuleViolation("tradeSaleInvalid");
        }
        else
        {
            if (sale.Zki is not { Length: 32 } || !sale.Zki.All(Uri.IsHexDigit) || sale.Jir == Guid.Empty ||
                (sale.Jir is null) != sale.InterruptedOn.HasValue || sale.InterruptedOn > sale.IssuedOn ||
                sale.Qr is null || !ValidQr(sale))
                throw new RuleViolation("tradeQr");
        }
        if (await db.ActiveHistory.AnyAsync(h => h.Number == number && h.Issued.Year == year, ct) ||
            await db.ElectronicInvoices.AnyAsync(e => e.IssueYear == year && e.Direction == OpenItemKind.Receivable &&
                e.Number == number, ct) || (sale.Jir != null && await db.TradeSales.AnyAsync(s => s.Jir == sale.Jir, ct)))
            throw new RuleViolation("duplicateCompanyInvoice", 409);

        var yearSales = await List(year, ct);
        if (sale.Zki != null && yearSales.Any(row => string.Equals(row.Sale.Zki, sale.Zki, StringComparison.OrdinalIgnoreCase)))
            throw new RuleViolation("duplicateCompanyInvoice", 409);
        var location = yearSales.Select(r => r.Sale).Where(s => s.Premise == sale.Premise).ToArray();
        var last = location.Where(s => sale.ByPremise || s.Device == sale.Device).MaxBy(s => s.Serial);
        if (location.Any(s => s.ByPremise != sale.ByPremise) ||
            (last != null && (last.Serial + 1 != sale.Serial ||
                last.IssuedOn.ToDateTime(last.IssuedAt) > sale.IssuedOn.ToDateTime(sale.IssuedAt))))
            throw new RuleViolation("tradeSequence", 409);
        if (sale.RefundOf is { } originalId)
        {
            var original = await db.TradeSales.AsNoTracking().SingleOrDefaultAsync(r => r.Id == originalId, ct);
            if (original is null) throw new RuleViolation("fiscalOriginal", 409);
            var source = View(original).Sale;
            var returns = await db.TradeSales.Where(s => s.Year >= original.Year).Select(s => s.Snapshot).ToListAsync(ct);
            if (source.Amount <= 0m || source.Audience != sale.Audience || source.BuyerOib != sale.BuyerOib ||
                source.IssuedOn.ToDateTime(source.IssuedAt) > sale.IssuedOn.ToDateTime(sale.IssuedAt) ||
                source.Amount + sale.Amount + returns.Select(BusinessDirectory.FromJson<TradeSaleView>)
                    .Where(s => s.Sale.RefundOf == originalId).Sum(s => s.Sale.Amount) < 0m)
                throw new RuleViolation("fiscalOriginal", 409);
        }

        var view = new TradeSaleView(sale, number, route, profile.VatStatus, hash,
            sale.InterruptedOn is { } outage ? Fiscalisation.ReconnectDeadline(outage) : null, null, actor, clock.Now);
        db.TradeSales.Add(new() { Id = sale.Id, Number = number, Year = year, Original = pdf, Digest = hash, Jir = sale.Jir,
            Snapshot = JsonSerializer.Serialize(view), Actor = actor, RecordedAt = view.RecordedAt });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return view;
    }

    public async Task<TradeSaleView> Confirm(Guid id, ReconnectSale input, CancellationToken ct)
    {
        Validation.Require(input.Reference, 250, "tradeSaleInvalid");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireObrtProfile(ct);
        var record = await db.TradeSales.SingleOrDefaultAsync(s => s.Id == id, ct) ??
            throw new RuleViolation("electronicInvoiceMissing", 404);
        var view = View(record);
        if (view.Confirmation == input) return view;
        if (record.Jir != null || view.Sale.InterruptedOn == null || input.Jir == Guid.Empty ||
            input.ConfirmedOn < view.Sale.IssuedOn || input.ConfirmedOn > clock.Today ||
            await db.TradeSales.AnyAsync(s => s.Jir == input.Jir, ct))
            throw new RuleViolation("tradeSaleInvalid", 409);
        await db.RequireOpenYear(record.Year, ct);
        record.Jir = input.Jir;
        record.Confirmation = JsonSerializer.Serialize(input);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return View(record);
    }

    private static bool ValidQr(TradeSale s)
    {
        var cents = (s.Amount * 100m).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        var suffix = FormattableString.Invariant($"&datv={s.IssuedOn:yyyyMMdd}_{s.IssuedAt:HHmm}&izn={cents}");
        return cents.Length <= 10 && (string.Equals(s.Qr, $"https://porezna.gov.hr/rn?zki={s.Zki}{suffix}", StringComparison.OrdinalIgnoreCase) ||
            (s.Jir != null && string.Equals(s.Qr, $"https://porezna.gov.hr/rn?jir={s.Jir:D}{suffix}", StringComparison.OrdinalIgnoreCase)));
    }
}
