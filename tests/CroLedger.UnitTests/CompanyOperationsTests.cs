using System.Xml.Linq;
using CroLedger.Application;
using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class CompanyOperationsTests
{
    [Theory]
    [InlineData(2026, 12, 31, FiscalRoute.Ordinary)]
    [InlineData(2027, 1, 1, FiscalRoute.ElectronicInvoice)]
    public void CompanyOutsideVatRegisterReceivesIn2026AndIssuesFrom2027(int year, int month, int day, FiscalRoute issue)
    {
        var date = new DateOnly(year, month, day);
        Assert.Equal(issue, Fiscalisation.Classify(date, VatStatus.OutsideRegister, OpenItemKind.Receivable,
            InvoiceAudience.Business, true, InvoicePaymentMethod.Transfer, false));
        Assert.Equal(FiscalRoute.ElectronicInvoice, Fiscalisation.Classify(date, VatStatus.OutsideRegister, OpenItemKind.Payable,
            InvoiceAudience.Business, true, InvoicePaymentMethod.Transfer, false));
    }

    [Fact]
    public void DomesticTransferConsumerUsesF1AndArticle39RequiresCashOrCard()
    {
        var date = new DateOnly(2026, 1, 1);
        Assert.Equal(FiscalRoute.ConsumerFiscalisation, Fiscalisation.Classify(date, VatStatus.OutsideRegister,
            OpenItemKind.Receivable, InvoiceAudience.Consumer, true, InvoicePaymentMethod.Transfer, false));
        Assert.Equal(FiscalRoute.Article39Receipt, Fiscalisation.Classify(date, VatStatus.Registered,
            OpenItemKind.Receivable, InvoiceAudience.Business, true, InvoicePaymentMethod.Card, true));
        var failure = Assert.Throws<RuleViolation>(() => Fiscalisation.Classify(date, VatStatus.Registered,
            OpenItemKind.Receivable, InvoiceAudience.Business, true, InvoicePaymentMethod.Transfer, true));
        Assert.Equal("article39Conditions", failure.Code);
    }

    [Theory]
    [InlineData(2026, 4, 2, 2026, 4, 10)]
    [InlineData(2026, 12, 29, 2027, 1, 7)]
    public void ReceiptDeadlineSkipsCroatianPublicHolidays(int year, int month, int day, int dueYear, int dueMonth, int dueDay) =>
        Assert.Equal(new DateOnly(dueYear, dueMonth, dueDay), Fiscalisation.ReceiptDeadline(new(year, month, day)));

    [Theory]
    [InlineData(OpenItemKind.Receivable, "I")]
    [InlineData(OpenItemKind.Payable, "U")]
    public void FiscalPacketIncludesNetPerLineAndSellerOperator(OpenItemKind direction, string expectedKind)
    {
        var (input, supplier) = Fixture(true);
        var xml = CroatianUbl.Write(input, supplier, true);
        var document = CroatianUbl.Read(xml);
        Assert.Equal(181.50m, document.Payable);
        var bytes = CroatianUbl.FiscalisationPayload(xml, direction, Guid.NewGuid(), new(2026, 12, 4, 12, 0, 0));
        using var buffer = new MemoryStream(bytes);
        var request = XDocument.Load(buffer).Root!;
        var ns = request.Name.Namespace;
        var lines = request.Descendants(ns + "StavkaERacuna").ToArray();
        Assert.Equal(expectedKind, (string?)request.Descendants(ns + "vrstaERacuna").Single());
        Assert.Equal(input.OperatorOib, (string?)request.Descendants(ns + "oibOperatera").Single());
        Assert.Equal(new[] { 100m, 50m }, lines.Select(line => (decimal)line.Element(ns + "neto")!));
    }

    [Fact]
    public void SmallEnterpriseUblUsesSellerTaxRegistrationAndExemption()
    {
        var (input, supplier) = Fixture(false);
        var xml = CroatianUbl.Write(input, supplier, true);
        var document = CroatianUbl.Read(xml);
        Assert.Equal(150m, document.Payable);
        Assert.Equal("E", Assert.Single(document.Vat).Category);
        using var buffer = new MemoryStream(xml);
        var invoice = XDocument.Load(buffer);
        XNamespace aggregate = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
        XNamespace basic = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";
        var seller = invoice.Descendants(aggregate + "AccountingSupplierParty").Single();
        Assert.Equal("FRE", (string?)seller.Descendants(aggregate + "TaxScheme").Single().Element(basic + "ID"));
    }

    [Fact]
    public void StandardPayrollAndEmployedDirectorUseDifferentContributionBases()
    {
        var salary = new WageFacts(2026, 1_200m, 1m, false, false, true, 600m, 20m, 30m, 1_200m, null);
        var employee = Payroll.Calculate(salary);
        Assert.Equal(894m, employee.Net);
        Assert.Equal(50m, employee.PensionReduction);
        Assert.Equal(1_200m, employee.ContributionBase);
        Assert.Equal(1_295.45m, Payroll.Calculate(salary with { Director = true }).ContributionBase);
    }

    [Fact]
    public void AnnualTaxBoundaryRequiresReviewedRateAndReserveUsesPreviousLoss()
    {
        Assert.Equal(10m, AnnualAccounts.ProfitTax(2026, 999_999.99m, 10_000m, 0m, 0m, 100m, null).Rate);
        Assert.Equal(18m, AnnualAccounts.ProfitTax(2026, 1_000_000.01m, 10_000m, 0m, 0m, 100m, null).Rate);
        var failure = Assert.Throws<RuleViolation>(() => AnnualAccounts.ProfitTax(2026, 1_000_000m, 10_000m, 0m, 0m, 100m, null));
        Assert.Equal("corporateTaxBoundary", failure.Code);
        Assert.Equal(900m, AnnualAccounts.ProfitTax(2026, 1_000_000m, 10_000m, 0m, 0m, 100m, 10m).AmountToSettle);
        Assert.Equal(2_000m, AnnualAccounts.Reserve(10_000m, 2_000m));
    }

    [Fact]
    public void CompanyTaxFrom2027AppliesTheInclusiveLowerRate()
    {
        Assert.Equal(10m, AnnualAccounts.ProfitTax(2027, 999_999.99m, 10_000m, 0m, 0m, 0m, null).Rate);
        Assert.Equal(10m, AnnualAccounts.ProfitTax(2027, 1_000_000m, 10_000m, 0m, 0m, 0m, null).Rate);
        Assert.Equal(10m, AnnualAccounts.ProfitTax(2027, 1_000_000m, 10_000m, 0m, 0m, 0m, 18m).Rate);
        Assert.Equal(18m, AnnualAccounts.ProfitTax(2027, 1_000_000.01m, 10_000m, 0m, 0m, 0m, null).Rate);
    }

    [Theory]
    [InlineData("PriceAmount", "999")]
    [InlineData("InvoicedQuantity", "99")]
    [InlineData("Percent", "7")]
    public void IncomingInvoiceRejectsInconsistentLinesEvenWhenTotalsAreUnchanged(string field, string value)
    {
        var (input, supplier) = Fixture(true);
        var xml = XElement.Load(new MemoryStream(CroatianUbl.Write(input, supplier, true)));
        xml.Descendants().First(e => e.Name.LocalName == field).Value = value;
        var error = Assert.Throws<RuleViolation>(() => CroatianUbl.Read(System.Text.Encoding.UTF8.GetBytes(xml.ToString())));
        Assert.Equal("electronicInvoiceTotals", error.Code);
    }

    [Fact]
    public void TradeInvoicesValidateTheApplicableKpdEditionAndKeepCreditAndAdvanceReferences()
    {
        Assert.True(Kpd.Valid("63.10.20", 2026));
        Assert.False(Kpd.Valid("63.10.20", 2027));
        Assert.False(Kpd.Valid("63.10.21", 2026));
        Assert.True(Kpd.Valid("63.10.21", 2027));
        var (draft, company) = Fixture(false);
        var supplier = company with { Form = TaxpayerForm.Obrt, Company = null };
        var originalDate = draft.IssueDate.AddDays(-1);
        var bad = draft with { Lines = [draft.Lines[0] with { Kpd = "63.10.20" }] };
        Assert.Equal("electronicInvoiceLine", Assert.Throws<RuleViolation>(() => CroatianUbl.Write(bad, supplier, true)).Code);
        var advance = draft with { Kind = ElectronicKind.Advance, Lines = [draft.Lines[0] with { Kpd = "" }] };
        var saved = CroatianUbl.Read(CroatianUbl.Write(advance, supplier, true));
        Assert.Equal(ElectronicKind.Advance, saved.Kind);
        Assert.Equal(0m, saved.Payable);
        Assert.Equal(100m, saved.Prepaid);
        var final = draft with { Kind = ElectronicKind.Final, OriginalDate = originalDate, OriginalNumber = "1/P1/2", Prepaid = 100m };
        var doc = CroatianUbl.Read(CroatianUbl.Write(final, supplier, true));
        Assert.Equal(ElectronicKind.Final, doc.Kind);
        Assert.Equal(50m, doc.Payable);
        var credit = final with { Kind = ElectronicKind.Credit, Prepaid = 0m };
        var xml = CroatianUbl.Write(credit, supplier, true);
        var credited = CroatianUbl.Read(xml);
        Assert.Equal(ElectronicKind.Credit, credited.Kind);
        Assert.Equal(originalDate, credited.OriginalDate);
        var request = CroatianUbl.FiscalisationPayload(xml, OpenItemKind.Receivable, Guid.NewGuid(), new(2027, 1, 4));
        var root = XDocument.Load(new MemoryStream(request)).Root!;
        Assert.Equal("381", root.Descendants(root.Name.Namespace + "vrstaDokumenta").Single().Value);
        Assert.Equal("1/P1/2", root.Descendants(root.Name.Namespace + "PrethodniERacun").Single().Elements().First().Value);
    }

    private static (ElectronicDraft Input, TaxpayerDetails Supplier) Fixture(bool registered)
    {
        const string sellerOib = "11000000004";
        const string buyerOib = "12345123454";
        var date = new DateOnly(2027, 1, 4);
        var address = new PostalAddress("Primjer 1", "Zagreb", "10000");
        var input = new ElectronicDraft(Guid.NewGuid(), "1/P1/1", date, new(12, 0), date, date,
            InvoiceAudience.Business, new("Synthetic buyer", buyerOib, address, "HR" + buyerOib), address, "23456123457",
            "Operator", null, null, [new("Service 1", "HUR", 1m, 100m, "62.20.20", registered ? 25m : 0m),
                new("Service 2", "HUR", 1m, 50m, "62.20.20", registered ? 13m : 0m)]);
        var supplier = new TaxpayerDetails("Synthetic seller", "Primjer 1", sellerOib,
            registered ? VatStatus.Registered : VatStatus.OutsideRegister, "demo@example.invalid", "HR1210010051863000160",
            "NBHRHR2XXXX", "DEMO", 1, "EUR", "hr", 30, registered ? "HR" + sellerOib : null, TaxpayerForm.Jdoo,
            new("Zagreb", "Zagreb", "012345678", "Director", "Synthetic bank", "Zagreb", 1m, 1m));
        return (input, supplier);
    }
}
