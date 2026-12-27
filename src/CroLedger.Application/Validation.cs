using System.Globalization;
using System.Net.Mail;
using CroLedger.Domain;

namespace CroLedger.Application;

public static class Validation
{
    private static readonly HashSet<string> Countries = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
        .Select(culture => new RegionInfo(culture.Name).TwoLetterISORegionName)
        .ToHashSet(StringComparer.Ordinal);

    public static string InvoiceSeries(string input, int firstNumber)
    {
        var series = Require(input, 12, "series").ToUpperInvariant();
        if (!series.All(IsAlphanumeric) || firstNumber is < 1 or > 999_999)
            throw new RuleViolation("series");
        return series;
    }

    public static TaxpayerDetails Taxpayer(TaxpayerDetails input)
    {
        var oib = Require(input.Oib, 11, "oib");
        var iban = WithoutSpaces(input.Iban);
        var bic = WithoutSpaces(input.Bic);
        var series = InvoiceSeries(input.Series, input.FirstNumber);
        var email = Require(input.Email, 150, "email");
        var gbpBank = GbpBank(input.GbpBank);
        var vatId = Optional(input.VatIdentifier, 32, "supplierVatId");
        if (vatId is not null)
            vatId = WithoutSpaces(vatId);
        if (!ValidOib(oib) || oib == "00000000000")
            throw new RuleViolation("oib");
        if (vatId is not null && vatId != "HR" + oib)
            throw new RuleViolation("supplierVatId");
        if (input.Form == TaxpayerForm.Jdoo || gbpBank is null || iban.Length > 0 || bic.Length > 0)
        {
            var domestic = input.Form == TaxpayerForm.Jdoo || iban.StartsWith("HR", StringComparison.Ordinal);
            if (domestic ? !ValidCroatianIban(iban) : !ValidInternationalIban(iban))
                throw new RuleViolation("iban");
            if (!ValidBic(bic) || (domestic && bic[4..6] != "HR"))
                throw new RuleViolation("bic");
        }
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email)
            throw new RuleViolation("email");

        return input with
        {
            Name = Require(input.Name, 150, "name"), Address = Require(input.Address, 250, "address"),
            Oib = oib, VatIdentifier = vatId, Email = email, Iban = iban, Bic = bic, Series = series,
            Currency = Currency(input.Currency), Language = Language(input.Language), PaymentTermsDays = Terms(input.PaymentTermsDays),
            Company = input.Form == TaxpayerForm.Jdoo ? Company(input.Company) : null,
            GbpBank = gbpBank
        };
    }

    private static GbpBankDetails? GbpBank(GbpBankDetails? input)
    {
        if (input is null)
            return null;

        var sortCode = Optional(input.SortCode, 12, "gbpLocalDetails")?.Replace("-", "", StringComparison.Ordinal)
            .Replace(" ", "", StringComparison.Ordinal);
        var account = Optional(input.AccountNumber, 8, "gbpLocalDetails");
        var iban = WithoutSpaces(input.Iban ?? "");
        var bic = WithoutSpaces(input.Bic ?? "");
        var correspondent = WithoutSpaces(input.CorrespondentBic ?? "");
        var local = sortCode is not null || account is not null;
        var swift = iban.Length > 0 || bic.Length > 0 || correspondent.Length > 0;
        if (!local && !swift && string.IsNullOrWhiteSpace(input.Beneficiary))
            return null;

        var beneficiary = Require(input.Beneficiary, 150, "gbpBeneficiaryRequired");
        if (beneficiary.Any(char.IsControl))
            throw new RuleViolation("gbpBeneficiaryRequired");
        if (!local && !swift)
            throw new RuleViolation("gbpDetailsRequired");
        if (local && (sortCode is not { Length: 6 } || !sortCode.All(char.IsAsciiDigit) ||
            account is not { Length: 8 } || !account.All(char.IsAsciiDigit)))
            throw new RuleViolation("gbpLocalDetails");
        if (swift && (!ValidInternationalIban(iban) || !ValidBic(bic) || (correspondent.Length > 0 && !ValidBic(correspondent))))
            throw new RuleViolation("gbpSwiftDetails");
        return new(beneficiary, sortCode, account, swift ? iban : null, swift ? bic : null,
            correspondent.Length > 0 ? correspondent : null);
    }

    public static void RequireInvoicePaymentAccount(TaxpayerDetails taxpayer, DraftInput draft)
    {
        var complete = draft.GbpPaymentRoute switch
        {
            null => taxpayer.Iban.Length > 0 && taxpayer.Bic.Length > 0,
            GbpPaymentRoute.Local => taxpayer.GbpBank is { SortCode: not null, AccountNumber: not null },
            GbpPaymentRoute.Swift => taxpayer.GbpBank is { Iban: not null, Bic: not null },
            _ => false
        };
        if (!complete)
            throw new RuleViolation(draft.GbpPaymentRoute is null ? "paymentAccountRequired" : "gbpPaymentAccountRequired", 409);
    }

    private static CompanyProfile Company(CompanyProfile? input)
    {
        if (input is null)
            throw new RuleViolation("companyProfileRequired");
        if (input.ShareCapital is < 1m or > 100_000_000_000_000m ||
            Money.Round(input.ShareCapital) != input.ShareCapital ||
            input.PaidCapital < 0m || input.PaidCapital > input.ShareCapital ||
            Money.Round(input.PaidCapital) != input.PaidCapital)
            throw new RuleViolation("companyCapital");
        return input with
        {
            RegisteredSeat = Require(input.RegisteredSeat, 150, "companyProfileRequired"),
            RegistryCourt = Require(input.RegistryCourt, 150, "companyProfileRequired"),
            RegistryNumber = Require(input.RegistryNumber, 40, "companyProfileRequired"),
            Directors = Require(input.Directors, 200, "companyProfileRequired"),
            BankName = Require(input.BankName, 150, "companyProfileRequired"),
            BankSeat = Require(input.BankSeat, 150, "companyProfileRequired")
        };
    }

    private static string? BankKey(string? id) => id is null || id.Length == 64 && id.All(char.IsAsciiHexDigit)
        ? id : throw new RuleViolation("bankChanged");

    public static CustomerDetails Customer(CustomerDetails input) => input with
    {
        Name = Require(input.Name, 150, "name"),
        Address = Require(input.Address, 250, "address"),
        EurAccount = BankKey(input.EurAccount), GbpAccount = BankKey(input.GbpAccount),
        BillingCountry = Country(input.BillingCountry, "billingCountry"),
        TaxEstablishment = OptionalCountry(input.TaxEstablishment),
        BusinessIdentifier = Optional(input.BusinessIdentifier, 80, "businessIdentifier"),
        VatIdentifier = Optional(input.VatIdentifier, 80, "vatIdentifier"),
        Currency = Currency(input.Currency),
        Language = Language(input.Language),
        PaymentTermsDays = Terms(input.PaymentTermsDays)
    };

    public static DraftInput Draft(DraftInput input)
    {
        if (input.ServiceDate.Year is < 2000 or > 2099)
            throw new RuleViolation("serviceDate");
        if (input.GbpPaymentRoute is { } route && (input.Currency != "GBP" || !Enum.IsDefined(route)))
            throw new RuleViolation("gbpPaymentCurrency");
        Money.Price(input.Lines);
        var lines = input.Lines.Select(line => line with
        {
            Description = Require(line.Description, 300, "description"),
            Unit = Require(line.Unit, 30, "unit")
        }).ToArray();

        return input with
        {
            Currency = Currency(input.Currency), Language = Language(input.Language),
            LegalNote = Optional(input.LegalNote, 500, "legalNote"),
            ServiceRecipientCountry = OptionalCountry(input.ServiceRecipientCountry),
            ExchangeRate = input.Currency == "EUR" ? null : ExchangeRate(input.ExchangeRate),
            AccountingRate = input.Currency == "EUR" ? null : ExchangeRate(input.AccountingRate),
            VatVerification = Optional(input.VatVerification, 250, "vatVerificationRequired"),
            PaymentAccount = BankKey(input.PaymentAccount), PaymentTermsDays = Terms(input.PaymentTermsDays), Lines = lines
        };
    }

    public static InvoiceExchangeRate? ExchangeRate(InvoiceExchangeRate? input)
    {
        if (input is null)
            return null;
        if (input.EuroPerUnit is { } rate && !Money.IsValidEuroRate(rate) ||
            input.EffectiveOn is { Year: < 2000 or > 2099 })
            throw new RuleViolation("invoiceRateInvalid");
        return input with { Evidence = Optional(input.Evidence, 250, "invoiceRateEvidence") };
    }

    public static void RequireCrossBorderIdentifiers(DraftInput draft, TaxpayerDetails supplier, CustomerDetails customer)
    {
        if (supplier.Form == TaxpayerForm.Jdoo && supplier.VatStatus == VatStatus.Registered &&
            supplier.VatIdentifier != "HR" + supplier.Oib)
            throw new RuleViolation("supplierVatIdRequired");
        if (draft.VatTreatment == CrossBorderVatTreatment.EuReverseCharge)
        {
            if (supplier.VatIdentifier != "HR" + supplier.Oib)
                throw new RuleViolation("supplierVatIdRequired");
            var prefix = InvoiceEligibility.EuVatPrefix(draft.ServiceRecipientCountry!);
            var customerId = customer.VatIdentifier is null ? "" : WithoutSpaces(customer.VatIdentifier);
            if (prefix is null || customerId.Length is < 3 or > 14 ||
                !customerId.StartsWith(prefix, StringComparison.Ordinal) || !customerId[2..].All(IsAlphanumeric))
                throw new RuleViolation("customerEuVatIdRequired");
            if (supplier.Form == TaxpayerForm.Jdoo)
                Require(draft.VatVerification, 250, "vatVerificationRequired");
        }
        else if (customer.BusinessIdentifier is null && customer.VatIdentifier is null)
        {
            throw new RuleViolation("missingBusinessIdentifier");
        }
    }

    public static string Require(string? value, int maximum, string code) =>
        Optional(value, maximum, code) ?? throw new RuleViolation(code);

    public static string? Optional(string? value, int maximum, string code)
    {
        var trimmed = value?.Trim();
        if (trimmed is null or "")
            return null;
        if (trimmed.Length > maximum || trimmed.Any(character => char.IsControl(character) && character != '\n' && character != '\r'))
            throw new RuleViolation(code);
        return trimmed;
    }

    public static bool ValidOib(string oib)
    {
        if (oib.Length != 11 || !oib.All(char.IsAsciiDigit))
            return false;
        var accumulator = 10;
        foreach (var digit in oib[..10])
        {
            accumulator = (accumulator + digit - '0') % 10;
            accumulator = (accumulator == 0 ? 10 : accumulator) * 2 % 11;
        }
        return (11 - accumulator) % 10 == oib[^1] - '0';
    }

    public static bool ValidCroatianIban(string iban) =>
        iban.Length == 21 && iban.StartsWith("HR", StringComparison.Ordinal) && iban[2..].All(char.IsAsciiDigit) &&
        HasIbanChecksum(iban);

    public static bool ValidInternationalIban(string iban)
    {
        if (iban.Length is < 15 or > 34 || !iban[..2].All(IsUpper) || !iban[2..4].All(char.IsAsciiDigit) ||
            !iban[4..].All(IsAlphanumeric))
            return false;
        if (iban.StartsWith("GB", StringComparison.Ordinal) &&
            (iban.Length != 22 || !iban[4..8].All(IsUpper) || !iban[8..].All(char.IsAsciiDigit)))
            return false;
        return HasIbanChecksum(iban);
    }

    private static bool HasIbanChecksum(string iban)
    {
        var remainder = 0;
        foreach (var character in string.Concat(iban.AsSpan(4), iban.AsSpan(0, 4)))
        {
            remainder = char.IsAsciiDigit(character)
                ? (remainder * 10 + character - '0') % 97
                : (remainder * 100 + character - 'A' + 10) % 97;
        }
        return remainder == 1;
    }

    public static bool ValidBic(string bic) =>
        bic.Length is 8 or 11 && bic[..6].All(IsUpper) && bic[6..].All(IsAlphanumeric);

    private static string WithoutSpaces(string value) => value.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
    private static bool IsUpper(char character) => character is >= 'A' and <= 'Z';
    private static bool IsAlphanumeric(char character) => IsUpper(character) || char.IsAsciiDigit(character);

    private static string Country(string value, string error)
    {
        var country = value.Trim().ToUpperInvariant();
        return country.Length == 2 && Countries.Contains(country) ? country : throw new RuleViolation(error);
    }

    private static string? OptionalCountry(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : Country(value, "taxCountry");

    public static string Currency(string value) =>
        value is "GBP" or "EUR" or "USD" ? value : throw new RuleViolation("currency");
    private static string Language(string value) =>
        value is "hr" or "en" ? value : throw new RuleViolation("language");
    private static int Terms(int days) =>
        days is >= 0 and <= 365 ? days : throw new RuleViolation("paymentTerms");
}
