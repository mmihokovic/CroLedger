using System.Globalization;
using CroLedger.Application;
using CroLedger.Domain;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace CroLedger.Infrastructure;

public sealed record BookUnit(string Name, string Address);

public sealed partial class InvoicePdf
{
    internal static byte[] Book(KprYear kpr, string oib, PosdFiler filer, BookUnit? unit,
        IEnumerable<KprEntry> entries, bool demo)
    {
        var hr = CultureInfo.GetCultureInfo("hr-HR");
        var doc = new Document();
        doc.Info.Title = $"Knjiga prometa {kpr.Year} · {unit?.Name ?? "Godišnji pregled"}";
        var normal = doc.Styles[StyleNames.Normal]!;
        normal.Font.Name = "Noto Sans";
        normal.Font.Size = 9;
        var section = doc.AddSection();
        var page = section.PageSetup;
        page.PageFormat = PageFormat.A4;
        page.Orientation = Orientation.Landscape;
        page.LeftMargin = page.RightMargin = Unit.FromCentimeter(1.5);
        page.TopMargin = page.BottomMargin = Unit.FromCentimeter(1.7);
        var header = section.Headers.Primary.AddParagraph((demo ? "DEMO · " : "") + "Obrazac KPR   /   " + kpr.Year + "   /   " + oib);
        header.Format.Font.Bold = true;
        var footer = section.Footers.Primary.AddParagraph("CroLedger   ·   Iznosi u eurima i centima   ·   ");
        footer.AddPageField();
        footer.AddText(" / ");
        footer.AddNumPagesField();
        footer.Format.Alignment = ParagraphAlignment.Right;
        var title = section.AddParagraph(doc.Info.Title);
        title.Format.Font.Size = 16;
        title.Format.Font.Bold = true;
        void Heading(string text)
        {
            var p = section.AddParagraph(text);
            p.Format.SpaceBefore = Unit.FromPoint(7);
            p.Format.Font.Bold = true;
        }
        Heading("I. OPĆI PODACI O POREZNOM OBVEZNIKU");
        section.AddParagraph($"Djelatnost   {filer.ActivityName}     Šifra   {filer.ActivityCode}");
        section.AddParagraph($"Poduzetnik / nositelj zajedničke djelatnosti   {filer.FirstName} {filer.LastName}     OIB   {oib}");
        section.AddParagraph($"Prebivalište / uobičajeno boravište   {filer.Street} {filer.HouseNumber}, {filer.Town}");
        Heading("II. PODACI O POSLOVNOJ JEDINICI");
        section.AddParagraph(unit is null ? "Zajednički godišnji pregled svih jedinica" :
            $"Naziv   {unit.Name}      Adresa   {unit.Address}").Format.SpaceAfter = Unit.FromPoint(8);
        var table = section.AddTable();
        table.Borders.Width = Unit.FromPoint(0.35);
        table.Borders.Color = Color.FromRgb(170, 182, 191);
        table.TopPadding = table.BottomPadding = Unit.FromPoint(3);
        foreach (var width in new[] { 1.4, 2.45, 3.9, 8.15, 3.45, 3.65, 3.5 })
            table.AddColumn(Unit.FromCentimeter(width));
        void Row(bool bold, params string[] values)
        {
            var row = table.AddRow();
            if (bold)
            {
                row.Shading.Color = Color.FromRgb(226, 238, 242);
                row.Format.Font.Bold = true;
            }
            for (var n = 0; n < values.Length; n++)
            {
                var cell = row.Cells[n].AddParagraph(values[n]);
                if (n >= 4) cell.Format.Alignment = ParagraphAlignment.Right;
            }
        }
        Row(true, "R. br.", "Nadnevak", "Broj temeljnice", "Opis isprava o primicima u gotovini",
            "Naplata u gotovini / čekovima", "Bezgotovinska naplata", "Ukupno naplaćeno");
        Row(true, "1", "2", "3", "4", "5", "6", "7 (5 + 6)");
        table.Rows[0].HeadingFormat = table.Rows[1].HeadingFormat = true;
        var ordinal = 0;
        decimal cash = 0, bank = 0;
        string Eur(decimal value) => value.ToString("N2", hr);
        foreach (var e in entries.Where(e => e.Treatment == ReceiptTreatment.Turnover))
        {
            void Line(string number, string description, decimal amount)
            {
                var c = e.Channel == ReceiptChannel.Cash ? amount : 0m;
                cash += c;
                bank += amount - c;
                Row(false, (++ordinal).ToString(hr), e.ReceivedOn.ToString("dd.MM.yyyy.", hr), number,
                    description, Eur(c), Eur(amount - c), Eur(amount));
            }
            Line(e.DocumentNumber, e.Description, e.EuroAmount);
            if (e.Reversal is { } r) Line(r.Reference, $"Storno {e.DocumentNumber} · {r.Reason}", -e.EuroAmount);
        }
        Row(true, "", "", "", "UKUPNO", Eur(cash), Eur(bank), Eur(cash + bank));
        var renderer = new PdfDocumentRenderer { Document = doc };
        renderer.RenderDocument();
        using var rendered = renderer.PdfDocument;
        using var stream = new MemoryStream();
        rendered.Save(stream, closeStream: false);
        return stream.ToArray();
    }
}
