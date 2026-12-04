using CroLedger.Application;
using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class CrossBorderInvoices
{
    [Theory]
    [InlineData("DE", "DE", CrossBorderVatTreatment.EuReverseCharge, InvoiceRoute.Ordinary)]
    [InlineData("US", "DE", CrossBorderVatTreatment.EuReverseCharge, InvoiceRoute.Ordinary)]
    [InlineData("GR", "GR", CrossBorderVatTreatment.EuReverseCharge, InvoiceRoute.Ordinary)]
    [InlineData("MC", "MC", CrossBorderVatTreatment.EuReverseCharge, InvoiceRoute.Ordinary)]
    [InlineData("GB", "GB", CrossBorderVatTreatment.NonEuReverseCharge, InvoiceRoute.Ordinary)]
    [InlineData("US", "US", CrossBorderVatTreatment.NonEu, InvoiceRoute.Ordinary)]
    [InlineData("FI", "AX", CrossBorderVatTreatment.NonEu, InvoiceRoute.Ordinary)]
    [InlineData("DE", "DE", CrossBorderVatTreatment.NonEu, InvoiceRoute.ReviewVatTerritory)]
    [InlineData("GB", "GB", CrossBorderVatTreatment.EuReverseCharge, InvoiceRoute.ReviewVatTerritory)]
    [InlineData("GB", "HR", CrossBorderVatTreatment.NonEu, InvoiceRoute.ReviewVatTerritory)]
    [InlineData("DE", "DE", CrossBorderVatTreatment.Unconfirmed, InvoiceRoute.NeedsClassification)]
    public void RoutesByConfirmedTreatmentAndReceivingEstablishment(
        string buyerCountry, string receivingCountry, CrossBorderVatTreatment treatment, InvoiceRoute expected)
    {
        Assert.Equal(expected, InvoiceEligibility.Classify(CustomerKind.Business, buyerCountry, receivingCountry,
            CroatianVatScope.OutsideScope, VatStatus.OutsideRegister, true, treatment));
    }

    [Theory]
    [InlineData(CustomerKind.Business, "HR", CroatianVatScope.WithinScope, InvoiceRoute.DomesticUnsupported)]
    [InlineData(CustomerKind.Business, "DE", CroatianVatScope.WithinScope, InvoiceRoute.Unsupported)]
    [InlineData(CustomerKind.Consumer, "US", CroatianVatScope.OutsideScope, InvoiceRoute.ConsumerUnsupported)]
    [InlineData(CustomerKind.Unknown, "US", CroatianVatScope.OutsideScope, InvoiceRoute.NeedsClassification)]
    public void KeepsDomesticAndUnclassifiedFlowsOutsideOrdinaryIssuance(
        CustomerKind customerKind, string country, CroatianVatScope scope, InvoiceRoute expected)
    {
        Assert.Equal(expected, InvoiceEligibility.Classify(customerKind, country, null, scope,
            VatStatus.OutsideRegister, false, CrossBorderVatTreatment.Unconfirmed));
    }

    [Theory]
    [InlineData("DE", "DE123456789", "HR00000000000", null)]
    [InlineData("GR", "EL123456789", "HR00000000000", null)]
    [InlineData("MC", "FR00123456789", "HR00000000000", null)]
    [InlineData("DE", "DE123456789", null, "supplierVatIdRequired")]
    [InlineData("DE", null, "HR00000000000", "customerEuVatIdRequired")]
    [InlineData("GR", "GR123456789", "HR00000000000", "customerEuVatIdRequired")]
    [InlineData("DE", "GB123456789", "HR00000000000", "customerEuVatIdRequired")]
    public void EuReverseChargeRequiresBothVatIdentifiers(
        string country, string? customerVatId, string? supplierVatId, string? expectedError)
    {
        var supplier = new TaxpayerDetails("Supplier", "Example", "00000000000", VatStatus.OutsideRegister,
            "studio@example.invalid", "HR0000000000000000000", "DEMOHR22", "INV", 1, "EUR", "hr", 30, supplierVatId);
        var customer = new CustomerDetails("Customer", "Example", country, country, CustomerKind.Business,
            "DEMO-BUSINESS-ID", customerVatId, "EUR", "en", 30);
        var draft = new DraftInput(Guid.Empty, "EUR", "en", new(2026, 12, 4), 30, CroatianVatScope.OutsideScope,
            country, null, [], true, CrossBorderVatTreatment.EuReverseCharge);

        if (expectedError is null)
            Validation.RequireCrossBorderIdentifiers(draft, supplier, customer);
        else
            Assert.Equal(expectedError,
                Assert.Throws<RuleViolation>(() => Validation.RequireCrossBorderIdentifiers(draft, supplier, customer)).Code);
    }
}
