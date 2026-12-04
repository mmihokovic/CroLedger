namespace CroLedger.Domain;

public enum CustomerKind { Unknown, Business, Consumer }
public enum VatStatus { Unknown, OutsideRegister, Registered }
public enum CroatianVatScope { Unknown, WithinScope, OutsideScope }
public enum CrossBorderVatTreatment { Unconfirmed, EuReverseCharge, NonEu, NonEuReverseCharge }
public enum InvoiceRoute { NeedsClassification, ConsumerUnsupported, DomesticUnsupported, Unsupported, Ordinary, ReviewVatTerritory }
public enum InvoiceStatus { Draft, Issued, Credited, CreditNote }
public enum PaymentStatus { Unpaid, PartiallyPaid, Paid }
public enum ReceiptTreatment { Turnover, Excluded }
public enum TaxpayerForm { Obrt, Jdoo }

public sealed class RuleViolation(string code, int status = 400) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

public static class InvoiceEligibility
{
    public static InvoiceRoute Classify(
        CustomerKind customerKind, string? taxEstablishment, string? serviceRecipientCountry,
        CroatianVatScope vatScope, VatStatus supplierVatStatus, bool generalRuleServices,
        CrossBorderVatTreatment treatment, TaxpayerForm supplierForm = TaxpayerForm.Obrt)
    {
        if (customerKind == CustomerKind.Consumer)
            return InvoiceRoute.ConsumerUnsupported;

        if (customerKind != CustomerKind.Business || string.IsNullOrEmpty(taxEstablishment) ||
            vatScope == CroatianVatScope.Unknown)
            return InvoiceRoute.NeedsClassification;

        if (taxEstablishment == "HR" && vatScope == CroatianVatScope.WithinScope)
            return InvoiceRoute.DomesticUnsupported;

        if (supplierVatStatus == VatStatus.Unknown)
            return InvoiceRoute.NeedsClassification;
        if (vatScope != CroatianVatScope.OutsideScope ||
            (supplierVatStatus != VatStatus.OutsideRegister && supplierForm != TaxpayerForm.Jdoo))
            return InvoiceRoute.Unsupported;
        if (string.IsNullOrEmpty(serviceRecipientCountry) || !generalRuleServices ||
            treatment == CrossBorderVatTreatment.Unconfirmed)
            return InvoiceRoute.NeedsClassification;

        var euVatPrefix = EuVatPrefix(serviceRecipientCountry);
        if (serviceRecipientCountry == "HR" || (euVatPrefix is not null) != (treatment == CrossBorderVatTreatment.EuReverseCharge))
            return InvoiceRoute.ReviewVatTerritory;

        return InvoiceRoute.Ordinary;
    }

    // VAT prefixes for services. Greece uses EL, Monaco uses the French VAT system,
    // and the Northern Ireland XI prefix is for goods.
    public static string? EuVatPrefix(string country) => country switch
    {
        "GR" => "EL",
        "MC" => "FR",
        "AT" or "BE" or "BG" or "CY" or "CZ" or "DE" or "DK" or "EE" or "ES" or "FI" or "FR" or
        "HR" or "HU" or "IE" or "IT" or "LT" or "LU" or "LV" or "MT" or "NL" or "PL" or "PT" or
        "RO" or "SE" or "SI" or "SK" => country,
        _ => null
    };
}

public sealed record InvoiceLine(string Description, string Unit, decimal Quantity, decimal UnitPrice, decimal DiscountPercent);
public sealed record PricedLine(InvoiceLine Line, decimal Subtotal, decimal Discount, decimal Total);
public sealed record InvoiceTotals(IReadOnlyList<PricedLine> Lines, decimal Subtotal, decimal Discount, decimal Tax, decimal Total);

public static class Money
{
    public static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static InvoiceTotals Price(IReadOnlyList<InvoiceLine> lines)
    {
        if (lines.Count is < 1 or > 100)
            throw new RuleViolation("lineCount");

        var priced = new List<PricedLine>(lines.Count);
        foreach (var line in lines)
        {
            if (line is null || line.Quantity is <= 0 or > 1_000_000 ||
                line.UnitPrice is < 0 or > 1_000_000 || line.DiscountPercent is < 0 or > 100 ||
                decimal.Round(line.Quantity, 4) != line.Quantity ||
                decimal.Round(line.UnitPrice, 4) != line.UnitPrice ||
                Round(line.DiscountPercent) != line.DiscountPercent)
                throw new RuleViolation("lineAmounts");

            var subtotal = Round(line.Quantity * line.UnitPrice);
            var discount = Round(subtotal * line.DiscountPercent / 100);
            priced.Add(new(line, subtotal, discount, subtotal - discount));
        }

        return new(priced, priced.Sum(line => line.Subtotal), priced.Sum(line => line.Discount),
            0m, priced.Sum(line => line.Total));
    }

    public static decimal ReceiptInEuro(decimal amount, decimal euroPerUnit)
    {
        if (amount is <= 0 or > 100_000_000_000_000m || amount != Round(amount) ||
            !IsValidEuroRate(euroPerUnit))
            throw new RuleViolation("receiptAmounts");

        return Round(amount * euroPerUnit);
    }

    public static bool IsValidEuroRate(decimal euroPerUnit) =>
        euroPerUnit is > 0 and <= 100 && decimal.Round(euroPerUnit, 8) == euroPerUnit;
}
