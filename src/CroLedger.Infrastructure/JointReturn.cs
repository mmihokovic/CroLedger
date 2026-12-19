using System.Globalization;
using System.Xml.Linq;
using CroLedger.Application;
using CroLedger.Domain;

namespace CroLedger.Infrastructure;

public sealed record JointPartner(string Oib, string Name, decimal Share);
public sealed record JointReturn(string Registration, string Email, JointPartner[] Partners)
{
    internal string Digest(KprYear book, TradeYear profile) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
            new { Return = this, book.CashEur, book.NonCashEur, profile.Periods })));

    internal FlatRateAmounts Validate(ClosingSources data)
    {
        var profile = data.Tax.Profile;
        var ranges = profile.ActivityRanges();
        if (ranges.Length == 0 || profile.Periods.Any(p => p.Active && (!p.Joint || !p.Flat)) ||
            Registration is not { Length: 8 } || !Registration.All(char.IsAsciiDigit) ||
            string.IsNullOrWhiteSpace(Email) || Email.Length > 250 || !Email.Contains('@') || Email.Any(char.IsControl) ||
            Partners is not { Length: >= 2 and <= 100 } ||
            Partners.Any(p => p is null || p.Oib is null || (p.Oib != data.Oib && (p.Oib == "00000000000" || !Validation.ValidOib(p.Oib))) ||
                string.IsNullOrWhiteSpace(p.Name) || p.Name.Trim().Length is < 2 or > 250 || p.Name.Any(char.IsControl) ||
                p.Share is <= 0 or >= 100 || decimal.Round(p.Share, 4) != p.Share) ||
            Partners.Select(p => p.Oib).Distinct().Count() != Partners.Length ||
            Partners[0].Oib != data.Oib || Partners.Sum(p => p.Share) != 100m)
            throw new RuleViolation("jointInvalid");
        var book = data.Book;
        var result = FlatRateTax.Calculate(book.Year, ranges[0].From, ranges[^1].To, book.CashEur, book.NonCashEur,
            0m, FlatRateRelief.None, ranges);
        if (new[] { book.TotalEur, result.TaxBaseEur }.Any(total =>
            Partners.Sum(p => Money.Round(total * p.Share / 100m)) != total))
            throw new RuleViolation("jointRounding");
        return result;
    }

    internal byte[] Render(YearView view)
    {
        var data = view.Data;
        var book = data.Book;
        var filer = view.Review!.Filer;
        var amounts = Validate(data);
        var revision = view.History[0];
        XNamespace ns = "http://e-porezna.porezna-uprava.hr/sheme/zahtjevi/ObrazacPOSDZ/v1-0";
        XNamespace meta = "http://e-porezna.porezna-uprava.hr/sheme/Metapodaci/v2-0";
        XElement N(string tag, params object[] children) => new(ns + tag, children);
        XElement M(string tag, string dc, string value) =>
            new(meta + tag, new XAttribute("dc", "http://purl.org/dc/elements/1.1/" + dc), value);
        XElement Amount(string tag, decimal value) => N(tag, Money.Round(value).ToString("0.00", CultureInfo.InvariantCulture));
        var root = N("ObrazacPOSDZ", new XAttribute("verzijaSheme", "1.0"),
            new XElement(meta + "Metapodaci",
                M("Naslov", "title", "Izvješće nositelja o paušalnom dohotku od zajedničke samostalne djelatnosti i supoduzetnicima u zajedničkoj djelatnosti."),
                M("Autor", "creator", filer.FirstName + " " + filer.LastName),
                M("Datum", "date", revision.SavedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)),
                M("Format", "format", "text/xml"), M("Jezik", "language", "hr-HR"),
                M("Identifikator", "identifier", revision.Id.ToString()),
                new XElement(meta + "Uskladjenost", new XAttribute("dc", "http://purl.org/dc/terms/conformsTo"), "ObrazacPOSDZ-v1-0"),
                M("Tip", "type", "Elektronički obrazac"),
                new XElement(meta + "Adresant", "Ministarstvo Financija, Porezna uprava, Zagreb")),
            N("Zaglavlje",
                N("Obveznik", N("OIB", data.Oib), N("Ime", filer.FirstName), N("Prezime", filer.LastName),
                    N("Adresa", N("Mjesto", filer.Town), N("Ulica", filer.Street), N("Broj", filer.HouseNumber)),
                    N("Telefon"), N("Email", Email)),
                N("PodaciODjelatnosti", N("NazivDjelatnosti", filer.ActivityName),
                    N("MaticniBrojDjelatnosti", Registration), N("AdresaDjelatnosti", filer.ActivityAddress)),
                N("Razdoblje", N("DatumOd", $"{book.Year}-01-01"), N("DatumDo", $"{book.Year}-12-31"))),
            N("Podaci", N("PodaciOPrimicima", Amount("PrimiciUGotovini", book.CashEur),
                Amount("PrimiciBezGotovine", book.NonCashEur), Amount("Ukupno", book.TotalEur)),
                N("GodisnjiPausalniDohodak", Amount("GodisnjiDohodak", amounts.TaxBaseEur),
                    N("BrojMjeseciObavljanjaDjelatnosti", amounts.ActiveMonths),
                    N("PrivremenaObustava", data.Tax.Profile.Periods.Any(p => p.State == TradeState.Suspended) ? "Da" : "Ne")),
                N("PodaciOSupoduzetnicima", Partners.Select(p => N("Supoduzetnik", N("SupoduzetnikOIB", p.Oib),
                    N("SupoduzetnikImePrezime", p.Name), N("SupoduzetnikUdio", p.Share.ToString("0.0000", CultureInfo.InvariantCulture)),
                    Amount("SupoduzetnikPrimitak", book.TotalEur * p.Share / 100m),
                    Amount("SupoduzetnikPausalniDohodak", amounts.TaxBaseEur * p.Share / 100m)))),
                N("DostavljamPriloge", "Ne"), N("Prilozi")));
        using var buffer = new MemoryStream();
        root.Save(buffer);
        return buffer.ToArray();
    }
}
