using System.Globalization;
using System.Text.RegularExpressions;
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
        if (supplier.Company is null || supplier.VatStatus == VatStatus.Unknown)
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
        var positions = input.Lines.Select(line => Price(line, registered)).ToArray();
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
        var legalText = FormattableString.Invariant(
            $"{company.RegistryCourt}, MBS {company.RegistryNumber}, {company.RegisteredSeat}. Temeljni kapital {company.ShareCapital:0.00} EUR, uplaćeno {company.PaidCapital:0.00} EUR. Uprava {company.Directors}. {company.BankName}, {company.BankSeat}, {supplier.Iban}.");
        var issuer = new ElectronicParty(supplier.Name, supplier.Oib, address, registered ? supplier.VatIdentifier : null);
        var root = new XElement(Invoice + "Invoice", new XAttribute(XNamespace.Xmlns + "cbc", Basic),
            new XAttribute(XNamespace.Xmlns + "cac", Aggregate), new XAttribute(XNamespace.Xmlns + "ext", Extension),
            new XAttribute(XNamespace.Xmlns + "hrextac", Hr),
            registered ? null : ExemptExtension(vat[0]),
            B("CustomizationID", Specification), B("ProfileID", "P1"), B("ID", issueNumber),
            B("IssueDate", Date(input.IssueDate)), B("IssueTime", input.IssueTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture)),
            B("DueDate", Date(input.DueDate)), B("InvoiceTypeCode", "380"),
            demo ? B("Note", "DEMO · Izmišljeni podaci · Bez uplate") : null,
            B("DocumentCurrencyCode", "EUR"), buyerReference is null ? null : B("BuyerReference", buyerReference),
            order is null ? null : A("OrderReference", B("ID", order)),
            A("AccountingSupplierParty", Party(issuer, legalText, issuerTaxId: true),
                A("SellerContact", B("ID", operatorOib), B("Name", operatorName))),
            A("AccountingCustomerParty", Party(buyer, null)),
            A("Delivery", B("ActualDeliveryDate", Date(input.SupplyDate))),
            A("PaymentMeans", B("PaymentMeansCode", "30"), A("PayeeFinancialAccount", B("ID", supplier.Iban))),
            A("TaxTotal", Amount("TaxAmount", tax), vat.Select(row => A("TaxSubtotal", Amount("TaxableAmount", row.Net),
                Amount("TaxAmount", row.Tax), TaxCategory(row, "TaxCategory")))),
            A("LegalMonetaryTotal", Amount("LineExtensionAmount", net), Amount("TaxExclusiveAmount", net),
                Amount("TaxInclusiveAmount", total), Amount("PayableAmount", total)),
            positions.Select((line, index) => InvoiceLine(line.Line, line.Net, index + 1, vat.Single(row => row.Rate == line.Line.VatRate))));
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
        if (root.Name != Invoice + "Invoice" || Get(root, "CustomizationID") != Specification ||
            Get(root, "DocumentCurrencyCode") != "EUR" || Get(root, "InvoiceTypeCode") != "380")
            throw new RuleViolation("electronicInvoiceType");
        var supplier = Require(root, Aggregate + "AccountingSupplierParty").Element(Aggregate + "Party");
        var buyer = Require(root, Aggregate + "AccountingCustomerParty").Element(Aggregate + "Party");
        var money = Require(root, Aggregate + "LegalMonetaryTotal");
        var totals = Require(root, Aggregate + "TaxTotal");
        var issued = ReadDate(Get(root, "IssueDate"));
        var due = ReadDate(Get(root, "DueDate"));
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
        if (net <= 0m || tax < 0m || payable != net + tax || due < issued || supplied > issued ||
            root.Elements(Aggregate + "InvoiceLine").Count() is < 1 or > 100 || breaks.Length == 0 ||
            breaks.Sum(row => row.Net) != net || breaks.Sum(row => row.Tax) != tax || Number(money, "TaxInclusiveAmount") != payable)
            throw new RuleViolation("electronicInvoiceTotals");
        var number = Validation.Require(Get(root, "ID"), 100, "electronicInvoiceFields");
        return new(number, issued, supplied, due, ReadOib(supplier), ReadName(supplier), ReadOib(buyer),
            ReadName(buyer), (string?)buyer?.Element(Aggregate + "PartyTaxScheme")?.Element(Basic + "CompanyID"), net, tax, payable, breaks);
    }

    private static XElement InvoiceLine(ElectronicLine line, decimal net, int number, VatBreakdown vat) => A("InvoiceLine",
        B("ID", number), new XElement(Basic + "InvoicedQuantity", new XAttribute("unitCode", line.Unit), line.Quantity),
        Amount("LineExtensionAmount", net), A("Item", B("Name", line.Name),
            A("CommodityClassification", new XElement(Basic + "ItemClassificationCode", new XAttribute("listID", "CG"), line.Kpd)),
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

    private static (ElectronicLine Line, decimal Net) Price(ElectronicLine line, bool registered)
    {
        if (line is null || line.Quantity is <= 0m or > 1_000_000m || decimal.Round(line.Quantity, 4) != line.Quantity ||
            line.UnitPrice is <= 0m or > 1_000_000m || decimal.Round(line.UnitPrice, 6) != line.UnitPrice ||
            (registered ? line.VatRate is not (5m or 13m or 25m) : line.VatRate != 0m) ||
            line.Unit is not ("HUR" or "H87" or "DAY" or "C62" or "MON") || line.Kpd is null || !KpdCode().IsMatch(line.Kpd))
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
    private static XElement Require(XElement? parent, XName name) => parent?.Element(name) ?? throw new RuleViolation("electronicInvoiceXml");
    private static string Get(XElement parent, string name) => Validation.Require(Require(parent, Basic + name).Value, 250, "electronicInvoiceXml");
    private static decimal Number(XElement parent, string name) =>
        decimal.TryParse(Get(parent, name), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value) && DoubleEntry.IsMoney(value) ? value : throw new RuleViolation("electronicInvoiceTotals");
    private static XElement A(string name, params object?[] children) => new(Aggregate + name, children);
    private static XElement B(string name, object value) => new(Basic + name, value);
    private static XElement Amount(string name, decimal amount) => new(Basic + name,
        new XAttribute("currencyID", "EUR"), amount.ToString("0.00", CultureInfo.InvariantCulture));

    [GeneratedRegex(@"\A[0-9]{2}\.[0-9]{2}\.[0-9]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex KpdCode();
}
