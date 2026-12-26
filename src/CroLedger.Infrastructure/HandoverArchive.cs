using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;

namespace CroLedger.Infrastructure;

public sealed partial class TradeHandovers
{
    private static byte[] Csv(string header, IEnumerable<object?[]> rows)
    {
        static string Cell(object? value)
        {
            if (value is DateOnly day) return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (value is decimal amount) return amount.ToString(CultureInfo.GetCultureInfo("hr-HR"));
            var s = value?.ToString() ?? "";
            if (s.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@' || s.StartsWith('\t')) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
        var result = new StringBuilder("\uFEFF").Append(header).Append("\r\n");
        foreach (var row in rows) result.AppendJoin(';', row.Select(Cell)).Append("\r\n");
        return Encoding.UTF8.GetBytes(result.ToString());
    }

    private static byte[] Archive(HandoverData data, SaveHandover cmd, int version, string actor, DateTimeOffset now)
    {
        var v = data.View;
        var n = cmd.Notes;
        var t = data.Monitor.Transition;
        var f = t.Facts;
        var schedule = f.Schedule;
        var hr = CultureInfo.GetCultureInfo("hr-HR");
        string Eur(decimal a) => a.ToString("N2", hr) + " EUR";
        string Date(DateOnly? d) => d?.ToString("dd.MM.yyyy.", hr) ?? "provjeriti";
        string Note(string s) => string.IsNullOrWhiteSpace(s) ? "Nedostaje" : s;
        var status = (v.Demo ? "DEMO   /   " : "") + (cmd.Reviewed ? "PREGLEDANO" : "NACRT") + "   /   v" + version;
        var title = data.Owner.Name + "   ·   OIB " + data.Owner.Oib;
        var files = new Dictionary<string, byte[]>();
        var obligations = t.Tasks.Select(a => a.Key.ToUpperInvariant() + "   ·   " +
            (a.ConfirmedDue == null ? "provjeriti rok " : "potvrđeni rok ") + Date(a.ConfirmedDue ?? a.Dates?.ProposedDue)).ToArray();
        var reason = f.Receipts?.Date == schedule.LostOn ? "Prekoračenje primitaka" : "Upis u registar obveznika PDV-a";
        var cutoff = Date(v.Cutoff);
        string Counts(string side) => n.Items.Count(r => r.Side == side && r.Open > 0).ToString(hr);
        files["01-Sazetak.pdf"] = InvoicePdf.Handover(status, "Prijelaz na poslovne knjige", title, [
            ("Datum razgraničenja", [$"Početak dana {cutoff}   ·   {reason}", .. obligations]),
            ("Otvorene stavke za TO i KPI", [$"Izdani računi   {Counts("in")}     /     Primljeni računi   {Counts("out")}",
                "Provjera kupaca i dobavljača   " + (n.Customers && n.Suppliers ? "potvrđena" : "nepotpuna"), Note(n.Coverage)]),
            ("Radni pregled za PO-SD", ["KPR prije prijelaza   " + Eur(v.Collected), "Zasebno na dan prijelaza   " + Eur(v.Boundary),
                "Predujmovi prije prijelaza   " + Eur(v.Advances), "Provjeriti razdoblje, razred, važeći obrazac i rok. " +
                "Ovaj pregled nije konačni obračun.", "Izvodi   " + Note(n.Bank), "PKK   " + Note(n.Pkk)]),
            ("Imovina i godišnje obveze", ["DI   " + Note(n.Assets), "DOH   " + Note(n.Annual),
                "Doprinosi   ·   " + data.Contributions.Length + " evidencija i verzija za godinu. Provjeriti važeće iznose i datume u Doprinosi.csv.",
                "Provjeriti razgraničenje i prijenos preostalih salda. Bez automatskog knjiženja."]),
            ("Provjera izvora", [.. v.Warnings, "Pravila   " + f.Rules + "   ·   predmet v" + t.Version])
        ]);
        string Crossing(CrossingFacts? c) => c == null ? "Nije utvrđeno" :
            Date(c.Date) + "   ·   prije " + Eur(c.BeforeEur) + "   ·   poslije " + Eur(c.AfterEur) + "   ·   višak " + Eur(c.ExcessEur);
        files["Nacrti/RPO.pdf"] = InvoicePdf.Handover(status, "RPO · promjena načina oporezivanja", title, [
            ("Podaci za pripremu prijave", [data.Owner.Address, "Ispostava   " + Note(n.Office), "Obrt nastavlja raditi pod istim OIB-om."]),
            ("Osnova promjene", [reason + "   ·   " + Date(schedule.LostOn), "Primici prije prijelaza   " + Eur(v.Collected),
                f.Receipts == null ? "" : "Prekoračenje primitaka   " + Crossing(f.Receipts),
                schedule.VatFrom == null ? "Upis u PDV nije utvrđen ovim predmetom." :
                    (f.Registration == null ? "Predloženi upis u PDV   " : "Evidentirani upis u PDV   ") + Date(schedule.VatFrom), "Predloženi početak knjiga   " + cutoff,
                "Predujmovi po rješenju od   " + Date(schedule.AdvancesFrom), .. obligations]),
            ("Dokazi za provjeru", ["KPR, zbirne evidencije i izvori u paketu.", Note(n.Bank), Note(n.Pkk),
                f.RegistrationEvidence ?? "", .. t.History.Where(h => h.Evidence != "").Select(h => Date(h.On) + "   " + h.Task.ToUpperInvariant() + "   ·   " + h.Evidence)])
        ]);
        if (v.Vat)
        {
            files["Nacrti/P-PDV.pdf"] = InvoicePdf.Handover(status, "P-PDV · priprema zahtjeva", title, [
                ("Domaći promet", [data.Owner.Address, "Ispostava   " + Note(n.Office), "Članak 90. Zakona o PDV-u",
                    Crossing(f.Domestic), "Predloženi upis   " + Date(schedule.VatFrom), .. obligations]),
                ("Izvori", [f.SupplyEvidence ?? "Provjeriti obuhvat", "Pregled stavaka u Isporuke.csv",
                    .. f.Supplies.Select(s => s.Number + "   ·   " + Eur(s.AmountEur))])]);
            files["Nacrti/Isporuke.csv"] = Csv("Izvor;Broj;Datum;EUR;Postupanje;Napomena",
                data.Monitor.Lines.Select(s => new object?[] { s.Source, s.Number, s.Date, s.AmountEur, s.Treatment, s.Note }));
        }
        foreach (var side in new[] { "in", "out" })
            files[side == "in" ? "TO-KPI/Izdani.csv" : "TO-KPI/Primljeni.csv"] =
                Csv("Na početku dana;ID;Broj;Partner;Izdano;Primljeno;Dospijeće;Valuta;Izvorno;Podmireno;Odobrenja;Otvoreno;Dokaz",
                    n.Items.Where(r => r.Side == side && r.Open > 0).Select(r => new object?[] {
                        v.Cutoff, r.Key, r.Number, r.Partner, r.Issued, r.ReceivedOn, r.Due, r.Currency, r.Original, r.Paid, r.Credits, r.Open, r.Evidence }));
        files["Dokazi/KPR.csv"] = Csv("ID;Datum;Razdoblje;Broj;Referenca;Valuta;Iznos;Tečaj;Datum tečaja;Dokaz;EUR;Uključeno;Izuzeće;Storno",
            data.Receipts.Select(r => new object?[] { r.Id, r.ReceivedOn, r.ReceivedOn == v.Cutoff ? "granica" : "prije",
                r.DocumentNumber, r.Reference, r.Currency, r.Amount, r.EuroPerUnit, r.RateDate, r.RateEvidence, r.EuroAmount,
                r.Included ? "da" : "ne", r.ExclusionReason, r.Reversal?.Reason }));
        files["Dokazi/Revolut.csv"] = Csv("ID;Datum;GBP;Naknada;Referenca;ID primitka;SHA256",
            data.Bank.Select(b => new object?[] { b.TransactionId, b.Date, b.AmountGbp, b.FeeGbp, b.Reference,
                b.Shares == null ? b.ReceiptId?.ToString() : string.Join(", ", b.Shares.Select(p => p.ReceiptId)), b.StatementSha256 }));
        if (data.Bank.Any(b => b.Shares != null))
            files["Dokazi/Raspodjele.csv"] = Csv("ID;ID primitka;Dokument;GBP;EUR;Neraspoređeno GBP",
                data.Bank.Where(b => b.Shares != null).SelectMany(b => b.Shares!.Select((p, index) =>
                    new object?[] { b.TransactionId, p.ReceiptId, p.Document, p.AmountGbp, p.EuroAmount,
                        index == 0 ? b.RemainingGbp : null })));
        files["Dokazi/Predujmovi.csv"] = Csv("ID;Datum;EUR;PKK;Banka;Ispravak", data.Payments.Select(p =>
            new object?[] { p.Id, p.PaidOn, p.AmountEur, p.PkkReference, p.BankReference, p.Correction?.Reason }));
        files["Dokazi/Doprinosi.csv"] = Csv("ID;Verzija;Mjesec;Dospijeće;Zaduženje EUR;Stanje na;Plaćeno EUR;Dokaz",
            data.Contributions.Select(p => new object?[] { p.Id, p.Version, p.Facts.Calculation.Month, p.Facts.DueOn,
                p.Facts.Assessed.Total, p.Facts.Settlement?.AsOf, p.Facts.Settlement?.Paid.Total, p.Facts.Evidence }));
        files["Dokazi/Izvori.json"] = JsonSerializer.SerializeToUtf8Bytes(new { v.Items, cmd.Notes, t.Facts, t.Tasks, t.History, v.Warnings });
        files["manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(new { schema = 1, version, status, actor, now,
            data.Owner.Oib, v.Year, v.Cutoff, cmd.Source, t.Facts.Rules, caseVersion = t.Version,
            files = files.Select(pair => new { path = pair.Key, sha256 = Hash(pair.Value) }).ToArray() });
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
            foreach (var file in files)
            {
                using var stream = zip.CreateEntry(file.Key).Open();
                stream.Write(file.Value);
            }
        return buffer.ToArray();
    }
}

public sealed partial class InvoicePdf
{
    internal static byte[] Handover(string status, string title, string owner, (string Heading, string[] Body)[] groups)
    {
        var document = new Document();
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = "Noto Sans";
        normal.Font.Size = 10;
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(5);
        var page = document.AddSection();
        page.PageSetup.PageFormat = PageFormat.A4;
        page.PageSetup.TopMargin = Unit.FromCentimeter(2.6);
        page.PageSetup.BottomMargin = Unit.FromCentimeter(2.5);
        var header = page.Headers.Primary.AddParagraph("CroLedger    /    " + status);
        header.Format.Font.Bold = true;
        header.Format.Font.Color = Colors.Teal;
        var footer = page.Footers.Primary.AddParagraph("Interni radni dokument   ·   nije obrazac za predaju      /      ");
        footer.AddPageField();
        footer.Format.Font.Size = 9;
        var heading = page.AddParagraph(title);
        heading.Format.Font.Size = 19;
        heading.Format.Font.Bold = true;
        static string Wrap(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"(\S{32})(?=\S)", "$1 ");
        page.AddParagraph(Wrap(owner));
        foreach (var (label, lines) in groups)
        {
            var h = page.AddParagraph(label);
            h.Format.SpaceBefore = Unit.FromPoint(10);
            h.Format.Font.Size = 12;
            h.Format.Font.Bold = true;
            h.Format.Font.Color = Colors.Teal;
            h.Format.KeepWithNext = true;
            foreach (var line in lines.Where(l => !string.IsNullOrWhiteSpace(l))) page.AddParagraph(Wrap(line));
        }
        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var pdf = renderer.PdfDocument;
        using var output = new MemoryStream();
        pdf.Save(output, closeStream: false);
        return output.ToArray();
    }
}
