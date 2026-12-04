using System.Globalization;
using CroCrap.Application;
using CroCrap.Domain;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp;
using PdfSharp.Fonts;

namespace CroCrap.Infrastructure;

public sealed class InvoicePdf : IInvoicePdf
{
    static InvoicePdf()
    {
        PdfSharpLicense.SetAgplLicense();
        GlobalFontSettings.FontResolver = new NotoSansResolver();
    }

    public byte[] Render(InvoiceDocument invoice)
    {
        var english = invoice.Draft.Language == "en";
        string Text(string en, string hr) => english ? en : hr;
        var culture = CultureInfo.GetCultureInfo(Text("en-GB", "hr-HR"));
        string Amount(decimal value) => value.ToString("N2", culture);
        string Date(DateOnly value) => value.ToString(Text("dd MMM yyyy", "dd.MM.yyyy."), culture);

        var heading = invoice.OriginalNumber is not null ? Text("Credit note", "Knjižno odobrenje")
            : invoice.Number is not null ? Text("Invoice", "Račun") : Text("Draft invoice", "Nacrt računa");
        var document = new Document();
        document.Info.Title = invoice.Number is null ? heading : heading + " " + invoice.Number;
        document.Info.Author = invoice.Supplier.Name;
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = "Noto Sans";
        normal.Font.Size = 9;
        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.LeftMargin = Unit.FromCentimeter(1.7);
        section.PageSetup.RightMargin = Unit.FromCentimeter(1.7);
        section.PageSetup.TopMargin = Unit.FromCentimeter(1.9);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(1.7);

        if (invoice.IsDemo)
        {
            var banner = section.Headers.Primary.AddParagraph(Text(
                "DEMO · Fictitious data · Do not pay", "DEMO · Izmišljeni podaci · Bez uplate"));
            banner.Format.Font.Bold = true;
            banner.Format.Font.Color = Color.FromRgb(146, 55, 16);
        }

        var footer = section.Footers.Primary.AddParagraph("CroCRAP  ·  ");
        footer.AddPageField();
        footer.Format.Alignment = ParagraphAlignment.Right;
        footer.Format.Font.Color = Color.FromRgb(78, 91, 105);

        var title = section.AddParagraph(document.Info.Title);
        title.Format.Font.Size = 22;
        title.Format.Font.Bold = true;
        title.Format.SpaceAfter = Unit.FromCentimeter(0.35);
        if (invoice.IssueDate is { } issueDate)
            section.AddParagraph(Text("Issued", "Datum izdavanja") + "  " + Date(issueDate));
        section.AddParagraph(Text("Service date", "Datum usluge") + "  " + Date(invoice.Draft.ServiceDate));
        if (invoice.DueDate is { } dueDate)
            section.AddParagraph(Text("Due", "Dospijeće") + "  " + Date(dueDate));
        if (invoice.OriginalNumber is not null)
        {
            section.AddParagraph(Text("Original invoice", "Izvorni račun") + "  " + invoice.OriginalNumber);
            section.AddParagraph(invoice.CreditReason!);
        }

        var parties = section.AddTable();
        parties.Format.SpaceBefore = Unit.FromCentimeter(0.55);
        parties.Format.SpaceAfter = Unit.FromCentimeter(0.12);
        parties.AddColumn(Unit.FromCentimeter(8.8));
        parties.AddColumn(Unit.FromCentimeter(8.8));
        var partyRow = parties.AddRow();
        var supplier = partyRow.Cells[0].AddParagraph();
        supplier.AddFormattedText(Text("Supplier", "Izdavatelj"), TextFormat.Bold);
        AddLines(supplier, invoice.Supplier.Name, invoice.Supplier.Address, "OIB " + invoice.Supplier.Oib, invoice.Supplier.Email);
        if (invoice.Draft.VatTreatment == CrossBorderVatTreatment.EuReverseCharge && invoice.Supplier.VatIdentifier is { } supplierVatId)
            AddLines(supplier, Text("VAT ID", "PDV ID") + "  " + supplierVatId);
        var customer = partyRow.Cells[1].AddParagraph();
        customer.AddFormattedText(Text("Customer", "Kupac"), TextFormat.Bold);
        AddLines(customer, invoice.Customer.Name, invoice.Customer.Address, invoice.Customer.BillingCountry);
        if (invoice.Customer.BusinessIdentifier is { } identifier)
            AddLines(customer, Text("Business ID", "Poslovni identifikator") + "  " + identifier);
        if (invoice.Customer.VatIdentifier is { } vatId)
            AddLines(customer, Text("VAT ID", "PDV ID") + "  " + vatId);
        section.AddParagraph().Format.SpaceAfter = Unit.FromCentimeter(0.2);

        var lines = section.AddTable();
        lines.Borders.Bottom.Width = Unit.FromPoint(0.4);
        lines.Borders.Color = Color.FromRgb(212, 221, 231);
        lines.Rows.LeftIndent = 0;
        var description = lines.AddColumn(Unit.FromCentimeter(6.6));
        description.Format.Alignment = ParagraphAlignment.Left;
        foreach (var width in new[] { 2.8, 2.8, 2.4, 3.0 })
            lines.AddColumn(Unit.FromCentimeter(width)).Format.Alignment = ParagraphAlignment.Right;
        var header = lines.AddRow();
        header.HeadingFormat = true;
        header.Format.Font.Bold = true;
        header.Shading.Color = Color.FromRgb(233, 242, 248);
        FillRow(header, Text("Description", "Opis"), Text("Quantity", "Količina"), Text("Unit price", "Jed. cijena"),
            Text("Discount", "Popust"), Text("Total", "Ukupno"));
        foreach (var line in invoice.Totals.Lines)
            FillRow(lines.AddRow(), line.Line.Description,
                line.Line.Quantity.ToString("0.####", culture) + " " + line.Line.Unit,
                line.Line.UnitPrice.ToString("#,0.00##", culture),
                line.Line.DiscountPercent.ToString("0.##", culture) + "%",
                Amount(line.Total));

        var totals = section.AddParagraph();
        totals.Format.SpaceBefore = Unit.FromCentimeter(0.35);
        totals.Format.Alignment = ParagraphAlignment.Right;
        var currency = invoice.Draft.Currency;
        totals.AddText(Text("Subtotal", "Međuzbroj") + "  " + Amount(invoice.Totals.Subtotal) + " " + currency);
        AddLines(totals, Text("Discount", "Popust") + "  " + Amount(invoice.Totals.Discount) + " " + currency);
        totals.AddLineBreak();
        totals.AddFormattedText(Text("Total", "Ukupno") + "  " + Amount(invoice.Totals.Total) + " " + currency, TextFormat.Bold);
        if (invoice.EuroTotal is { } euroTotal &&
            invoice.Draft.ExchangeRate is { EuroPerUnit: { } rate, EffectiveOn: { } rateDate, Evidence: { } evidence })
        {
            AddLines(totals, Text("EUR equivalent", "Protuvrijednost u EUR") + "  " + Amount(euroTotal) + " EUR");
            var rateLine = section.AddParagraph(
                "1 " + currency + " = " + rate.ToString("0.########", culture) + " EUR"
                + " · " + Date(rateDate) + " · " + evidence);
            rateLine.Format.Alignment = ParagraphAlignment.Right;
        }

        if (invoice.Draft.GeneralRuleServices && invoice.Draft.VatScope == CroatianVatScope.OutsideScope &&
            invoice.Draft.ServiceRecipientCountry is { } recipientCountry)
        {
            var placeOfSupply = section.AddParagraph(Text(
                "Place of supply (Croatian VAT Act, Article 17(1))", "Mjesto obavljanja usluge (čl. 17. st. 1. Zakona o PDV-u)")
                + " · " + recipientCountry);
            placeOfSupply.Format.SpaceBefore = Unit.FromCentimeter(0.25);
            if (invoice.Draft.VatTreatment is CrossBorderVatTreatment.EuReverseCharge or CrossBorderVatTreatment.NonEuReverseCharge)
                section.AddParagraph(Text("Reverse charge", "Prijenos porezne obveze")).Format.Font.Bold = true;
        }

        if (!string.IsNullOrWhiteSpace(invoice.Draft.LegalNote))
        {
            var note = section.AddParagraph(invoice.Draft.LegalNote);
            note.Format.SpaceBefore = Unit.FromCentimeter(0.25);
        }
        if (invoice.OriginalNumber is null)
        {
            var bank = section.AddParagraph(Text("Bank transfer", "Bankovna uplata"));
            bank.Format.SpaceBefore = Unit.FromCentimeter(0.35);
            AddLines(bank, "IBAN  " + invoice.Supplier.Iban, "SWIFT/BIC  " + invoice.Supplier.Bic);
            if (invoice.Number is not null)
                AddLines(bank, Text("Reference", "Poziv na broj / opis uplate") + "  " + invoice.Number);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var rendered = renderer.PdfDocument;
        using var stream = new MemoryStream();
        rendered.Save(stream, closeStream: false);
        return stream.ToArray();
    }

    private static void FillRow(Row row, params string[] values)
    {
        row.TopPadding = Unit.FromPoint(5);
        row.BottomPadding = Unit.FromPoint(5);
        for (var index = 0; index < values.Length; index++)
            row.Cells[index].AddParagraph(values[index]);
    }

    private static void AddLines(Paragraph paragraph, params string[] values)
    {
        foreach (var line in values.SelectMany(value => value.Replace("\r", "").Split('\n')))
        {
            paragraph.AddLineBreak();
            paragraph.AddText(line);
        }
    }

    private sealed class NotoSansResolver : IFontResolver
    {
        public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
            new(bold ? "NotoSans-Bold" : "NotoSans-Regular", false, italic);

        public byte[] GetFont(string faceName)
        {
            using var font = typeof(InvoicePdf).Assembly.GetManifestResourceStream("CroCrap.Infrastructure.Fonts." + faceName + ".ttf")
                ?? throw new InvalidOperationException("The invoice font is missing.");
            using var result = new MemoryStream();
            font.CopyTo(result);
            return result.ToArray();
        }
    }
}
