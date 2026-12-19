using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using CroLedger.Domain;

namespace CroLedger.Application;

public static partial class CroatianUbl
{
    public const string Specification = "urn:cen.eu:en16931:2017#compliant#urn:mfin.gov.hr:cius-2025:1.0#conformant#urn:mfin.gov.hr:ext-2025:1.0";
    private const string Exemption = "Oslobođeno PDV-a prema članku 90. stavku 1. Zakona o PDV-u";
    private static readonly XNamespace Invoice = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    private static readonly XNamespace Aggregate = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    private static readonly XNamespace Basic = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";
    private static readonly XNamespace Extension = "urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2";
    private static readonly XNamespace Hr = "urn:mfin.gov.hr:schema:xsd:HRExtensionAggregateComponents-1";

    public static byte[] Write(ElectronicDraft input, TaxpayerDetails supplier, bool demo)
    {
        if (input.Lines.Count is < 1 or > 100 || input.IssueDate.Year < 2026 ||
            input.DueDate < input.IssueDate || input.SupplyDate > input.IssueDate || input.SupplyDate.Year < 2000)
            throw new RuleViolation("electronicInvoiceFields");
        if ((supplier.Form == TaxpayerForm.Jdoo && supplier.Company is null) || supplier.VatStatus == VatStatus.Unknown)
            throw new RuleViolation("companyProfileRequired");
        var buyer = Validate(input.Buyer);
        if (buyer.VatId is null)
            throw new RuleViolation("electronicBuyerVatId");
        var address = Validate(input.SupplierAddress);
        var issueNumber = Validation.Require(input.Number, 100, "electronicInvoiceFields");
        if (issueNumber.Any(char.IsWhiteSpace))
            throw new RuleViolation("electronicInvoiceFields");
        var operatorName = Validation.Require(input.OperatorName, 100, "electronicInvoiceFields");
        var operatorOib = Oib(input.OperatorOib);
        if (supplier.Oib == buyer.Oib)
            throw new RuleViolation("electronicInvoiceParty");
        var buyerReference = Validation.Optional(input.BuyerReference, 100, "electronicInvoiceFields");
        var order = Validation.Optional(input.OrderReference, 100, "electronicInvoiceFields");
        if (input.Audience == InvoiceAudience.PublicProcurement && (buyerReference is null || order is null))
            throw new RuleViolation("procurementReference");

        var registered = supplier.VatStatus == VatStatus.Registered;
        if (registered && supplier.VatIdentifier != "HR" + supplier.Oib)
            throw new RuleViolation("supplierVatIdRequired");
        var credit = input.Kind == ElectronicKind.Credit;
        var advance = input.Kind == ElectronicKind.Advance;
        var final = input.Kind == ElectronicKind.Final;
        var previous = Validation.Optional(input.OriginalNumber, 100, "electronicInvoiceFields");
        if (!Enum.IsDefined(input.Kind) || !Enum.IsDefined(input.Channel) ||
            ((credit || final) ? previous is null || input.OriginalDate is null || input.OriginalDate > input.IssueDate
                : previous != null || input.OriginalDate != null) ||
            (final ? input.Prepaid <= 0m || !DoubleEntry.IsMoney(input.Prepaid) : input.Prepaid != 0m))
            throw new RuleViolation("electronicInvoiceFields");
        var positions = input.Lines.Select(line => Price(line, registered, input.IssueDate.Year, !advance && !credit)).ToArray();
        var vat = positions.GroupBy(line => line.Line.VatRate).OrderBy(group => group.Key)
            .Select(group =>
            {
                var net = group.Sum(line => line.Net);
                return new VatBreakdown(registered ? "S" : "E", group.Key, net, Money.Round(net * group.Key / 100m),
                    registered ? null : Exemption);
            }).ToArray();
        var net = positions.Sum(line => line.Net);
        var tax = vat.Sum(row => row.Tax);
        var total = net + tax;
        if (total <= 0m || !DoubleEntry.IsMoney(total))
            throw new RuleViolation("bookAmounts");
        var company = supplier.Company;
        var prepaid = advance ? total : input.Prepaid;
        if (prepaid > total) throw new RuleViolation("electronicInvoiceTotals");
        var legalText = company is null ? null : FormattableString.Invariant(
            $"{company.RegistryCourt}, MBS {company.RegistryNumber}, {company.RegisteredSeat}. Temeljni kapital {company.ShareCapital:0.00} EUR, uplaćeno {company.PaidCapital:0.00} EUR. Uprava {company.Directors}. {company.BankName}, {company.BankSeat}, {supplier.Iban}.");
        var issuer = new ElectronicParty(supplier.Name, supplier.Oib, address, registered ? supplier.VatIdentifier : null);
        var root = new XElement(credit ? CreditNote + "CreditNote" : Invoice + "Invoice", new XAttribute(XNamespace.Xmlns + "cbc", Basic),
            new XAttribute(XNamespace.Xmlns + "cac", Aggregate), new XAttribute(XNamespace.Xmlns + "ext", Extension),
            new XAttribute(XNamespace.Xmlns + "hrextac", Hr),
            registered ? null : ExemptExtension(vat[0]),
            B("CustomizationID", Specification), B("ProfileID", credit ? "P10" : advance ? "P4" : final ? "P11" : "P1"), B("ID", issueNumber),
            B("IssueDate", Date(input.IssueDate)), B("IssueTime", input.IssueTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture)),
            credit ? null : B("DueDate", Date(input.DueDate)),
            B(credit ? "CreditNoteTypeCode" : "InvoiceTypeCode", credit ? "381" : advance ? "386" : "380"),
            demo ? B("Note", "DEMO · Izmišljeni podaci · Bez uplate") : null,
            B("DocumentCurrencyCode", "EUR"), buyerReference is null ? null : B("BuyerReference", buyerReference),
            order is null ? null : A("OrderReference", B("ID", order)),
            previous is null ? null : A("BillingReference", A("InvoiceDocumentReference", B("ID", previous),
                B("IssueDate", Date(input.OriginalDate!.Value)))),
            A("AccountingSupplierParty", Party(issuer, legalText, issuerTaxId: true),
                A("SellerContact", B("ID", operatorOib), B("Name", operatorName))),
            A("AccountingCustomerParty", Party(buyer, null)),
            advance || credit ? null : A("Delivery", B("ActualDeliveryDate", Date(input.SupplyDate))),
            A("PaymentMeans", B("PaymentMeansCode", "30"), A("PayeeFinancialAccount", B("ID", supplier.Iban))),
            A("TaxTotal", Amount("TaxAmount", tax), vat.Select(row => A("TaxSubtotal", Amount("TaxableAmount", row.Net),
                Amount("TaxAmount", row.Tax), TaxCategory(row, "TaxCategory")))),
            A("LegalMonetaryTotal", Amount("LineExtensionAmount", net), Amount("TaxExclusiveAmount", net),
                Amount("TaxInclusiveAmount", total), prepaid > 0 ? Amount("PrepaidAmount", prepaid) : null, Amount("PayableAmount", total - prepaid)),
            positions.Select((line, index) => InvoiceLine(line.Line, line.Net, index + 1, vat.Single(row => row.Rate == line.Line.VatRate), credit)));
        using var buffer = new MemoryStream();
        new XDocument(root).Save(buffer);
        return buffer.ToArray();
    }

    public static ElectronicDocument Read(byte[] content) => Read(Load(content));

    private static XElement Load(byte[] content)
    {
        if (content.Length is < 10 or > 1_000_000)
            throw new RuleViolation("electronicInvoiceXml");
        try
        {
            using var stream = new MemoryStream(content);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null, MaxCharactersInDocument = 2_000_000 });
            return XDocument.Load(reader).Root ?? throw new RuleViolation("electronicInvoiceXml");
        }
        catch (XmlException)
        {
            throw new RuleViolation("electronicInvoiceXml");
        }
    }

    private static ElectronicDocument Read(XElement root)
    {
        var credit = root.Name == CreditNote + "CreditNote";
        if ((!credit && root.Name != Invoice + "Invoice") || Get(root, "CustomizationID") != Specification ||
            Get(root, "DocumentCurrencyCode") != "EUR" ||
            (credit ? Get(root, "CreditNoteTypeCode") != "381" : Get(root, "InvoiceTypeCode") is not ("380" or "386")))
            throw new RuleViolation("electronicInvoiceType");
        var supplier = Require(root, Aggregate + "AccountingSupplierParty").Element(Aggregate + "Party");
        var buyer = Require(root, Aggregate + "AccountingCustomerParty").Element(Aggregate + "Party");
        var money = Require(root, Aggregate + "LegalMonetaryTotal");
        var totals = Require(root, Aggregate + "TaxTotal");
        var issued = ReadDate(Get(root, "IssueDate"));
        var due = credit ? issued : ReadDate(Get(root, "DueDate"));
        var prepaid = money.Element(Basic + "PrepaidAmount") is null ? 0m : Number(money, "PrepaidAmount");
        var kind = credit ? ElectronicKind.Credit : Get(root, "InvoiceTypeCode") == "386" ? ElectronicKind.Advance :
            prepaid > 0m || Get(root, "ProfileID") == "P11" ? ElectronicKind.Final : ElectronicKind.Invoice;
        var reference = root.Element(Aggregate + "BillingReference")?.Element(Aggregate + "InvoiceDocumentReference");
        var previous = reference is null ? null : Get(reference, "ID");
        DateOnly? previousDate = reference is null ? null : ReadDate(Get(reference, "IssueDate"));
        if ((kind is ElectronicKind.Final or ElectronicKind.Credit && (previous is null || previousDate > issued)) ||
            root.Elements(Aggregate + "BillingReference").Skip(1).Any() || prepaid < 0 ||
            (kind == ElectronicKind.Advance && Number(money, "PayableAmount") != 0m))
            throw new RuleViolation("electronicInvoiceType");
        var supplied = (string?)root.Element(Aggregate + "Delivery")?.Element(Basic + "ActualDeliveryDate") is { } supply
            ? ReadDate(supply) : issued;
        var net = Number(money, "TaxExclusiveAmount");
        var tax = Number(totals, "TaxAmount");
        var payable = Number(money, "PayableAmount");
        var breaks = totals.Elements(Aggregate + "TaxSubtotal").Select(row =>
        {
            var category = Require(row, Aggregate + "TaxCategory");
            return new VatBreakdown(Get(category, "ID"), Number(category, "Percent"), Number(row, "TaxableAmount"),
                Number(row, "TaxAmount"), (string?)category.Element(Basic + "TaxExemptionReason"));
        }).ToArray();
        var lines = root.Elements(Aggregate + (credit ? "CreditNoteLine" : "InvoiceLine")).ToArray();
        if (lines.Length is < 1 or > 100 || lines.Sum(l => Number(l, "LineExtensionAmount")) != net ||
            Number(money, "LineExtensionAmount") != net || root.Elements(Aggregate + "AllowanceCharge").Any() ||
            root.Descendants().Attributes("currencyID").Any(a => a.Value != "EUR") ||
            net <= 0m || tax < 0m || payable < 0m || payable + prepaid != net + tax || due < issued || supplied > issued ||
            breaks.Length == 0 ||
            breaks.Sum(row => row.Net) != net || breaks.Sum(row => row.Tax) != tax || Number(money, "TaxInclusiveAmount") != payable + prepaid)
            throw new RuleViolation("electronicInvoiceTotals");
        var bases = new Dictionary<(string Category, decimal Rate), decimal>();
        foreach (var line in lines)
        {
            var item = Require(line, Aggregate + "Item");
            var price = Require(line, Aggregate + "Price");
            var quantity = Positive(line, credit ? "CreditedQuantity" : "InvoicedQuantity");
            var unitPrice = Positive(price, "PriceAmount");
            var basis = price.Element(Basic + "BaseQuantity") is null ? 1m : Positive(price, "BaseQuantity");
            var lineNet = Number(line, "LineExtensionAmount");
            if (line.Elements(Aggregate + "AllowanceCharge").Any() || Money.Round(quantity * unitPrice / basis) != lineNet)
                throw new RuleViolation("electronicInvoiceTotals");
            var category = Require(item, Aggregate + "ClassifiedTaxCategory");
            var key = (Get(category, "ID"), Number(category, "Percent"));
            bases[key] = bases.GetValueOrDefault(key) + lineNet;
            var code = item.Elements(Aggregate + "CommodityClassification")
                .SelectMany(c => c.Elements(Basic + "ItemClassificationCode")).FirstOrDefault(c => (string?)c.Attribute("listID") == "CG");
            if (code is null && (credit || kind == ElectronicKind.Advance)) continue;
            if (code is null || !Kpd.Valid(code.Value, issued.Year)) throw new RuleViolation("electronicInvoiceLine");
        }
        foreach (var part in breaks)
        {
            if (!bases.Remove((part.Category, part.Rate), out var taxable) || taxable != part.Net ||
                part.Rate is < 0 or > 100 || part.Category == "E" && part.Rate != 0 ||
                Money.Round(part.Net * part.Rate / 100m) != part.Tax)
                throw new RuleViolation("electronicInvoiceTotals");
        }
        if (bases.Count != 0) throw new RuleViolation("electronicInvoiceTotals");
        var buyerOib = ReadOib(buyer);
        var vatScheme = buyer?.Elements(Aggregate + "PartyTaxScheme").FirstOrDefault(s =>
            (string?)s.Element(Aggregate + "TaxScheme")?.Element(Basic + "ID") == "VAT");
        var buyerVat = (string?)vatScheme?.Element(Basic + "CompanyID");
        if ((buyerVat != null || breaks.Any(b => b.Category == "E")) && buyerVat != "HR" + buyerOib)
            throw new RuleViolation("electronicBuyerVatId");
        var number = Validation.Require(Get(root, "ID"), 100, "electronicInvoiceFields");
        return new(number, issued, supplied, due, ReadOib(supplier), ReadName(supplier), buyerOib,
            ReadName(buyer), buyerVat, net, tax, payable, breaks, kind, previous, previousDate, prepaid);
    }

    private static XElement InvoiceLine(ElectronicLine line, decimal net, int number, VatBreakdown vat, bool credit) => A(credit ? "CreditNoteLine" : "InvoiceLine",
        B("ID", number), new XElement(Basic + (credit ? "CreditedQuantity" : "InvoicedQuantity"), new XAttribute("unitCode", line.Unit), line.Quantity),
        Amount("LineExtensionAmount", net), A("Item", B("Name", line.Name),
            string.IsNullOrEmpty(line.Kpd) ? null : A("CommodityClassification", new XElement(Basic + "ItemClassificationCode", new XAttribute("listID", "CG"), line.Kpd)),
            TaxCategory(vat, "ClassifiedTaxCategory")),
        A("Price", new XElement(Basic + "PriceAmount", new XAttribute("currencyID", "EUR"), line.UnitPrice),
            new XElement(Basic + "BaseQuantity", new XAttribute("unitCode", line.Unit), 1)));

    private static XElement TaxCategory(VatBreakdown vat, string name) => A(name, B("ID", vat.Category),
        name == "ClassifiedTaxCategory" ? B("Name", vat.Category == "E" ? "HR:E" : FormattableString.Invariant($"HR:PDV{vat.Rate:0}")) : null,
        B("Percent", vat.Rate), vat.Reason is null ? null : B("TaxExemptionReason", vat.Reason), A("TaxScheme", B("ID", "VAT")));

    private static XElement ExemptExtension(VatBreakdown row) => new(Extension + "UBLExtensions",
        new XElement(Extension + "UBLExtension", new XElement(Extension + "ExtensionContent", new XElement(Hr + "HRFISK20Data",
            new XElement(Hr + "HRTaxTotal", Amount("TaxAmount", 0m), new XElement(Hr + "HRTaxSubtotal",
                Amount("TaxableAmount", row.Net), Amount("TaxAmount", 0m), new XElement(Hr + "HRTaxCategory", B("ID", "E"),
                    B("Name", "HR:E"), B("Percent", 0), B("TaxExemptionReason", Exemption), new XElement(Hr + "HRTaxScheme", B("ID", "VAT"))))),
            new XElement(Hr + "HRLegalMonetaryTotal", Amount("TaxExclusiveAmount", row.Net),
                new XElement(Hr + "OutOfScopeOfVATAmount", new XAttribute("currencyID", "EUR"), "0.00"))))));

    private static XElement Party(ElectronicParty party, string? legal, bool issuerTaxId = false) => A("Party",
        new XElement(Basic + "EndpointID", new XAttribute("schemeID", "9934"), party.Oib),
        A("PostalAddress", B("StreetName", party.Address.Street), B("CityName", party.Address.City),
            B("PostalZone", party.Address.PostalCode), A("Country", B("IdentificationCode", "HR"))),
        party.VatId is not null || issuerTaxId ? A("PartyTaxScheme", B("CompanyID", party.VatId ?? party.Oib),
            A("TaxScheme", B("ID", party.VatId is null ? "FRE" : "VAT"))) : null,
        A("PartyLegalEntity", B("RegistrationName", party.Name), B("CompanyID", party.Oib),
            legal is null ? null : B("CompanyLegalForm", legal)));

    private static (ElectronicLine Line, decimal Net) Price(ElectronicLine line, bool registered, int year, bool requireCode)
    {
        if (line is null || line.Quantity is <= 0m or > 1_000_000m || decimal.Round(line.Quantity, 4) != line.Quantity ||
            line.UnitPrice is <= 0m or > 1_000_000m || decimal.Round(line.UnitPrice, 6) != line.UnitPrice ||
            (registered ? line.VatRate is not (5m or 13m or 25m) : line.VatRate != 0m) ||
            line.Unit is not ("HUR" or "H87" or "DAY" or "C62" or "MON") || (requireCode || !string.IsNullOrEmpty(line.Kpd)) && !Kpd.Valid(line.Kpd, year))
            throw new RuleViolation("electronicInvoiceLine");
        return (line with { Name = Validation.Require(line.Name, 200, "electronicInvoiceLine") }, Money.Round(line.Quantity * line.UnitPrice));
    }

    private static ElectronicParty Validate(ElectronicParty party)
    {
        var oib = Oib(party.Oib);
        var vatId = Validation.Optional(party.VatId, 20, "electronicInvoiceParty");
        if (vatId is not null && vatId != "HR" + oib)
            throw new RuleViolation("electronicInvoiceParty");
        return new(Validation.Require(party.Name, 150, "electronicInvoiceParty"), oib, Validate(party.Address), vatId);
    }

    private static PostalAddress Validate(PostalAddress address) => new(
        Validation.Require(address.Street, 150, "electronicInvoiceParty"), Validation.Require(address.City, 100, "electronicInvoiceParty"),
        Validation.Require(address.PostalCode, 12, "electronicInvoiceParty"));

    private static string ReadOib(XElement? party)
    {
        if (party?.Element(Basic + "EndpointID") is not { } endpoint || (string?)endpoint.Attribute("schemeID") != "9934" ||
            (string?)party.Element(Aggregate + "PostalAddress")?.Element(Aggregate + "Country")?.Element(Basic + "IdentificationCode") != "HR")
            throw new RuleViolation("electronicInvoiceParty");
        return Oib(endpoint.Value);
    }

    private static string ReadName(XElement? party) => Get(Require(party, Aggregate + "PartyLegalEntity"), "RegistrationName");
    private static string Oib(string value) => Validation.ValidOib(value) ? value : throw new RuleViolation("oib");
    private static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static DateOnly ReadDate(string value) => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
        DateTimeStyles.None, out var date) ? date : throw new RuleViolation("electronicInvoiceFields");
    private static XElement Require(XElement? parent, XName name) =>
        parent?.Elements(name).Take(2).ToArray() is [var element] ? element : throw new RuleViolation("electronicInvoiceXml");

    private static decimal Positive(XElement parent, string name) =>
        decimal.TryParse(Get(parent, name), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) &&
            value is >= 0.000001m and <= 1_000_000m ? value : throw new RuleViolation("electronicInvoiceLine");
    private static string Get(XElement parent, string name) => Validation.Require(Require(parent, Basic + name).Value, 250, "electronicInvoiceXml");
    private static decimal Number(XElement parent, string name) =>
        decimal.TryParse(Get(parent, name), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value) && DoubleEntry.IsMoney(value) ? value : throw new RuleViolation("electronicInvoiceTotals");
    private static XElement A(string name, params object?[] children) => new(Aggregate + name, children);
    private static XElement B(string name, object value) => new(Basic + name, value);
    private static XElement Amount(string name, decimal amount) => new(Basic + name,
        new XAttribute("currencyID", "EUR"), amount.ToString("0.00", CultureInfo.InvariantCulture));

    private static readonly XNamespace CreditNote = "urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2";
}
