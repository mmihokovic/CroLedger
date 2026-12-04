using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class CompanyBooksTests
{
    [Fact]
    public void OpeningCapitalBalancesWithoutRevenue()
    {
        BookLine[] entry = [BookLine.FromAmount("1000", 1m), BookLine.FromAmount("9000", -1m)];

        DoubleEntry.Validate(entry);

        Assert.Equal(1m, entry[0].Debit);
        Assert.Equal(1m, entry[1].Credit);
    }

    [Fact]
    public void UnbalancedOrTwoSidedLinesAreRejected()
    {
        var unbalanced = Assert.Throws<RuleViolation>(() => DoubleEntry.Validate(
            [BookLine.FromAmount("1000", 1m), BookLine.FromAmount("9000", -2m)]));
        var twoSided = Assert.Throws<RuleViolation>(() => DoubleEntry.Validate(
            [new("1000", 1m, 1m), new("9000", 1m, 1m)]));

        Assert.Equal("unbalancedEntry", unbalanced.Code);
        Assert.Equal("bookAmounts", twoSided.Code);
    }

    [Fact]
    public void PartialSettlementsConsumeTheExactOriginalCarryingAmount()
    {
        var first = DoubleEntry.CarryingAmount(3m, 10.01m, 3m, 10.01m, 1m);
        var second = DoubleEntry.CarryingAmount(3m, 10.01m, 2m, 10.01m - first, 1m);
        var final = DoubleEntry.CarryingAmount(3m, 10.01m, 1m, 10.01m - first - second, 1m);

        Assert.Equal(3.34m, first);
        Assert.Equal(3.33m, second);
        Assert.Equal(10.01m, first + second + final);
    }

    [Fact]
    public void AnAllocationCannotExceedTheOpenDocumentAmount()
    {
        var error = Assert.Throws<RuleViolation>(() => DoubleEntry.CarryingAmount(3m, 10m, 1m, 3m, 1.01m));

        Assert.Equal("allocationAmount", error.Code);
    }

    [Theory]
    [InlineData("DE", CrossBorderVatTreatment.EuReverseCharge)]
    [InlineData("GB", CrossBorderVatTreatment.NonEuReverseCharge)]
    public void RegisteredCompanyCanIssueSupportedServiceInvoices(string country, CrossBorderVatTreatment treatment)
    {
        Assert.Equal(InvoiceRoute.Ordinary, InvoiceEligibility.Classify(CustomerKind.Business, country, country,
            CroatianVatScope.OutsideScope, VatStatus.Registered, true, treatment, TaxpayerForm.Jdoo));
        Assert.Equal(InvoiceRoute.Unsupported, InvoiceEligibility.Classify(CustomerKind.Business, country, country,
            CroatianVatScope.OutsideScope, VatStatus.Registered, true, treatment));
    }

    [Fact]
    public void CompanyDomesticInvoiceUsesTheSeparateWorkflow()
    {
        Assert.Equal(InvoiceRoute.DomesticUnsupported, InvoiceEligibility.Classify(CustomerKind.Business, "HR", "HR",
            CroatianVatScope.WithinScope, VatStatus.Registered, true, CrossBorderVatTreatment.Unconfirmed, TaxpayerForm.Jdoo));
    }
}
