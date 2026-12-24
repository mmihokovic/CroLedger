using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using CroLedger.Domain;

namespace CroLedger.Application;

public static class PosdXml
{
    private static readonly XNamespace Posd = "http://e-porezna.porezna-uprava.hr/sheme/zahtjevi/ObrazacPOSD/v3-0";
    private static readonly XNamespace Meta = "http://e-porezna.porezna-uprava.hr/sheme/Metapodaci/v2-0";
    private const string DublinCore = "http://purl.org/dc/elements/1.1/";

    public static PosdFiler ValidateFiler(PosdFiler filer) => new(
        Field(filer.FirstName, 2, 128), Field(filer.LastName, 2, 128), Field(filer.Town, 2, 128),
        Field(filer.Street, 2, 128), Field(filer.HouseNumber, 1, 10), Field(filer.ActivityName, 1, 160),
        Field(filer.ActivityCode, 1, 16), Field(filer.ActivityAddress, 1, 250));

    public static byte[] Render(Guid id, int year, DateTimeOffset timestamp, string oib, PosdFiler filer,
        FlatRateTaxPreview preview)
    {
        var facts = preview.Facts;
        var amounts = preview.Amounts;
        var joint = preview.JointDigest is not null;
        var root = Node("ObrazacPOSD", new XAttribute("verzijaSheme", "1.0"),
            new XElement(Meta + "Metapodaci",
                Metadata("Naslov", "title", "Izvješće o paušalnom dohotku i uplaćenom paušalnom porezu na dohodak"),
                Metadata("Autor", "creator", filer.FirstName + " " + filer.LastName),
                Metadata("Datum", "date", timestamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)),
                Metadata("Format", "format", "text/xml"),
                Metadata("Jezik", "language", "hr-HR"),
                Metadata("Identifikator", "identifier", id.ToString()),
                new XElement(Meta + "Uskladjenost", new XAttribute("dc", "http://purl.org/dc/terms/conformsTo"), "ObrazacPOSD-v3-0"),
                Metadata("Tip", "type", "Elektronički obrazac"),
                new XElement(Meta + "Adresant", "Ministarstvo financija, Porezna uprava, Zagreb")),
            Node("Zaglavlje",
                Node("Obveznik", Node("OIB", oib), Node("Ime", filer.FirstName), Node("Prezime", filer.LastName),
                    Node("Adresa", Node("Mjesto", filer.Town), Node("Ulica", filer.Street), Node("Broj", filer.HouseNumber))),
                Node("PodaciODjelatnosti", Node("NazivDjelatnosti", filer.ActivityName),
                    Node("VrstaDjelatnostiNkd2007", filer.ActivityCode), Node("AdresaDjelatnosti", filer.ActivityAddress)),
                Period(new(year, 1, 1), new(year, 12, 31)),
                Node("PotpomognutaPodrucjaIGradVukovar",
                    Node("PotpomognutoPodrucje", YesNo(facts.Relief == FlatRateRelief.AssistedArea)),
                    Node("GradVukovar", YesNo(facts.Relief == FlatRateRelief.Vukovar)),
                    Node("OtociISkupine", YesNo(facts.Relief == FlatRateRelief.FirstGroupIsland)))),
            Node("Tijelo",
                Node("PrivremenaObustavaCijeluGodinu", "NE"),
                Node("PrestanakIzlazakIzObrtaPrijePocetkaSezone", "NE"),
                Node(joint ? "RazdobljeZajednickeDjelatnosti" : "RazdobljePojedinacneDjelatnosti", (preview.Periods is { Length: > 0 } ranges ? ranges :
                    new ActivityRange[] { new(facts.From, facts.To) }).Select(p => Period(p.From, p.To))),
                Node("PodaciOPrimicima", Amount("PrimiciUGotovini", joint ? 0m : facts.CashEur),
                    Amount("PrimiciBezGotovine", joint ? 0m : facts.NonCashEur), Amount("Ukupno", joint ? 0m : facts.CashEur + facts.NonCashEur)),
                Node("GodisnjiDohodakOdPojedinacneDjelatnosti", Amount("GodisnjiDohodak", joint ? 0m : amounts.TaxBaseEur),
                    Node("BrojMjeseciObavljanjaDjelatnosti", joint ? 0 : amounts.ActiveMonths)),
                Node("GodisnjiDohodakOdZajednickeDjelatnosti", Amount("GodisnjiDohodak", joint ? amounts.TaxBaseEur : 0m),
                    Node("BrojMjeseciObavljanjaDjelatnosti", joint ? amounts.ActiveMonths : 0)),
                Amount("UkupniGodisnjiDohodak", amounts.TaxBaseEur),
                Node("ObracunPorezaIPrireza",
                    Amount("ObvezaPoreza", amounts.GrossTaxEur), Node("ProsjecnaStopa", "0.000"), Amount("Prirez", 0m),
                    Amount("UkupniPorezIPrirez", amounts.GrossTaxEur), Amount("UmanjenjePorezaIPrireza", amounts.ReliefEur),
                    Amount("UkupnaObvezaPorezaIPrireza", amounts.TaxEur), Amount("UkupniUplaceniPorezIPrirez", facts.PaidTaxEur),
                    Amount("RazlikaZaUplatu", amounts.ToPayEur), Amount("RazlikaZaPovrat", amounts.OverpaidEur),
                    Amount("MjesecniPausalniPorezIPrirez", FlatRateTax.PosdMonthly(year, amounts, facts.Relief, joint))),
                Node("DostavaPrilogaPOSD30DaNe", "NE"), Node("Prilozi")));

        using var buffer = new MemoryStream();
        using (var writer = XmlWriter.Create(buffer, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
            root.Save(writer);
        return buffer.ToArray();
    }

    private static XElement Node(string name, params object?[] children) => new(Posd + name, children);
    private static XElement Amount(string name, decimal value) => Node(name, value.ToString("0.00", CultureInfo.InvariantCulture));
    private static XElement Period(DateOnly from, DateOnly to) => Node("Razdoblje",
        Node("DatumOd", from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        Node("DatumDo", to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
    private static XElement Metadata(string name, string dc, string value) =>
        new(Meta + name, new XAttribute("dc", DublinCore + dc), value);
    private static string YesNo(bool value) => value ? "DA" : "NE";

    private static string Field(string value, int min, int max)
    {
        var cleaned = Validation.Require(value, max, "posdFiler");
        try
        {
            XmlConvert.VerifyXmlChars(cleaned);
        }
        catch (XmlException)
        {
            throw new RuleViolation("posdFiler");
        }
        if (cleaned.EnumerateRunes().Count() < min || cleaned.Any(char.IsControl))
            throw new RuleViolation("posdFiler");
        return cleaned;
    }
}
