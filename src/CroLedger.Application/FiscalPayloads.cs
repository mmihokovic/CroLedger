using System.Globalization;
using System.Xml.Linq;
using CroLedger.Domain;

namespace CroLedger.Application;

public static partial class CroatianUbl
{
    private static readonly XNamespace EFisk = "http://www.porezna-uprava.gov.hr/fin/2024/types/eFiskalizacija";
    private static readonly XNamespace EReport = "http://www.porezna-uprava.gov.hr/fin/2024/types/eIzvjestavanje";

    public static byte[] FiscalisationPayload(byte[] xml, OpenItemKind direction, Guid request, DateTime timestamp)
    {
        var root = Load(xml);
        var document = Read(root);
        var credit = document.Kind == ElectronicKind.Credit;
        var seller = Require(root, Aggregate + "AccountingSupplierParty");
        var operatorId = Oib(Get(Require(seller, Aggregate + "SellerContact"), "ID"));
        var payment = root.Element(Aggregate + "PaymentMeans")?.Element(Aggregate + "PayeeFinancialAccount")?.Element(Basic + "ID")?.Value;
        var contract = root.Element(Aggregate + "ContractDocumentReference")?.Element(Basic + "ID")?.Value;
        var totals = Require(root, Aggregate + "LegalMonetaryTotal");
        var linesTotal = Number(totals, "LineExtensionAmount");
        if (linesTotal != document.Net || root.Elements(Aggregate + "AllowanceCharge").Any())
            throw new RuleViolation("electronicInvoiceType");

        XElement F(string name, params object?[] values) => new(EFisk + name, values);
        var amounts = F("DokumentUkupanIznos", F("neto", linesTotal), F("iznosBezPdv", document.Net), F("pdv", document.Tax),
            F("iznosSPdv", document.Net + document.Tax), document.Prepaid > 0 ? F("placeniIznos", document.Prepaid) : null,
            F("iznosKojiDospijevaZaPlacanje", document.Payable));
        var payload = F("EvidentirajERacunZahtjev", new XAttribute(EFisk + "id", "req-" + request.ToString("N")),
            F("Zaglavlje", F("datumVrijemeSlanja", Time(timestamp)), F("vrstaERacuna", direction == OpenItemKind.Receivable ? "I" : "U")),
            F("ERacun", F("brojDokumenta", document.Number), F("datumIzdavanja", Date(document.IssueDate)), F("vrstaDokumenta", credit ? "381" : document.Kind == ElectronicKind.Advance ? "386" : "380"),
                F("valutaERacuna", "EUR"), credit ? null : F("datumDospijecaPlacanja", Date(document.DueDate)), F("vrstaPoslovnogProcesa", Get(root, "ProfileID")),
                contract is null ? null : F("referencaNaUgovor", contract), root.Element(Aggregate + "Delivery") is null ? null : F("datumIsporuke", Date(document.SupplyDate)),
                document.OriginalNumber is null ? null : F("PrethodniERacun", F("brojDokumenta", document.OriginalNumber),
                    F("datumIzdavanja", Date(document.OriginalDate!.Value))),
                F("Izdavatelj", F("ime", document.SupplierName), F("oibPorezniBroj", document.SupplierOib),
                    F("oibOperatera", operatorId)),
                F("Primatelj", F("ime", document.BuyerName), F("oibPorezniBroj", document.BuyerOib)),
                payment is null ? null : F("PrijenosSredstava", F("identifikatorRacunaZaPlacanje", payment)),
                amounts, document.Vat.Select(vat => F("RaspodjelaPdv", F("kategorijaPdv", vat.Category),
                    F("oporeziviIznos", vat.Net), F("iznosPoreza", vat.Tax), F("stopa", vat.Rate),
                    vat.Reason is null ? null : F("tekstRazlogaOslobodenja", vat.Reason))),
                root.Elements(Aggregate + (credit ? "CreditNoteLine" : "InvoiceLine")).Select(line =>
                {
                    var quantity = Require(line, Basic + (credit ? "CreditedQuantity" : "InvoicedQuantity"));
                    var price = Require(line, Aggregate + "Price");
                    var item = Require(line, Aggregate + "Item");
                    var subtotal = Require(item, Aggregate + "ClassifiedTaxCategory");
                    var kpd = item.Elements(Aggregate + "CommodityClassification").SelectMany(c => c.Elements(Basic + "ItemClassificationCode"))
                        .FirstOrDefault(c => (string?)c.Attribute("listID") == "CG");
                    var baseQuantity = price.Element(Basic + "BaseQuantity");
                    var category = subtotal.Element(Basic + "Name");
                    return F("StavkaERacuna", F("kolicina", quantity.Value), F("jedinicaMjere", quantity.Attribute("unitCode")?.Value),
                        F("neto", Number(line, "LineExtensionAmount")), F("artiklNetoCijena", Get(price, "PriceAmount")),
                        baseQuantity is null ? null : F("artiklOsnovnaKolicina", baseQuantity.Value),
                        baseQuantity?.Attribute("unitCode") is { } unit ? F("artiklJedinicaMjereZaOsnovnuKolicinu", unit.Value) : null,
                        F("artiklKategorijaPdv", Get(subtotal, "ID")),
                        F("artiklStopaPdv", Get(subtotal, "Percent")), F("artiklNaziv", Get(item, "Name")),
                        category is null ? null : F("artiklHrOznakaKategorijaPdv", category.Value),
                        kpd is null ? null : F("ArtiklIdentifikatorKlasifikacija", F("identifikatorKlasifikacije", kpd.Value),
                            F("identifikatorSheme", kpd.Attribute("listID")?.Value)));
                }), F("indikatorKopije", "false")));
        return XmlBytes(payload);
    }

    public static byte[] CollectionPayload(ElectronicDocument document, Guid request, DateTime timestamp, DateOnly paidOn, decimal amount)
    {
        if (!DoubleEntry.IsMoney(amount) || amount <= 0m || paidOn < document.IssueDate)
            throw new RuleViolation("allocationAmount");
        return Report("EvidentirajNaplatuZahtjev", "Naplata", document, request, timestamp,
            new XElement(EReport + "datumNaplate", Date(paidOn)), new XElement(EReport + "naplaceniIznos", amount),
            new XElement(EReport + "nacinPlacanja", "T"));
    }

    public static byte[] RejectionPayload(ElectronicDocument document, Guid request, DateTime timestamp, DateOnly rejectedOn, string reason)
    {
        if (rejectedOn < document.IssueDate)
            throw new RuleViolation("bookDate");
        return Report("EvidentirajOdbijanjeZahtjev", "Odbijanje", document, request, timestamp,
            new XElement(EReport + "datumOdbijanja", Date(rejectedOn)), new XElement(EReport + "vrstaRazlogaOdbijanja", "N"),
            new XElement(EReport + "razlogOdbijanja", Validation.Require(reason, 250, "bookDescription")));
    }

    private static byte[] Report(string name, string detail, ElectronicDocument document, Guid request, DateTime timestamp,
        params XElement[] evidence) => XmlBytes(new XElement(EReport + name,
        new XAttribute(EReport + "id", "req-" + request.ToString("N")),
        new XElement(EReport + "Zaglavlje", new XElement(EReport + "datumVrijemeSlanja", Time(timestamp))),
        new XElement(EReport + detail, new XElement(EReport + "brojDokumenta", document.Number),
            new XElement(EReport + "datumIzdavanja", Date(document.IssueDate)),
            new XElement(EReport + "oibPorezniBrojIzdavatelja", document.SupplierOib),
            new XElement(EReport + "oibPorezniBrojPrimatelja", document.BuyerOib), evidence)));

    private static string Time(DateTime value) => value.ToString("yyyy-MM-dd'T'HH:mm:ss.ffff", CultureInfo.InvariantCulture);

    private static byte[] XmlBytes(XElement root)
    {
        using var buffer = new MemoryStream();
        new XDocument(root).Save(buffer);
        return buffer.ToArray();
    }
}
