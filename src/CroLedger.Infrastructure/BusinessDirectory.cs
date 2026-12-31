using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record InstallationMode(bool IsDemo, TaxpayerForm DemoForm = TaxpayerForm.Obrt);

public sealed partial class BusinessDirectory(CroLedgerDb db, InstallationMode mode)
{
    internal static readonly Guid DemoCustomerId = new("e5d7a47c-6cb2-4bbc-97f6-4d5575e7977b");
    internal static readonly Guid DemoEuCustomerId = new("a28a0f82-0cd3-4059-960a-19217f7b0638");
    private const string DemoVatIdentifier = "HR00000000000";
    private const string DemoCompanyOib = "11000000004";

    public async Task Initialize(CancellationToken ct)
    {
        await db.Database.MigrateAsync(ct);
        var installation = await db.Installations.SingleOrDefaultAsync(ct);
        if (installation is not null)
        {
            if (installation.IsDemo != mode.IsDemo ||
                (mode.IsDemo && (await GetTaxpayer(ct))?.Form != mode.DemoForm))
                throw new InvalidOperationException("The database belongs to a different CroLedger mode.");
        }
        else
        {
            db.Installations.Add(new() { Id = 1, IsDemo = mode.IsDemo });
            if (mode.IsDemo)
            {
                var taxpayer = new TaxpayerDetails(
                    "Primjer Digital Studio", "Primjerna ulica 1\n10000 Zagreb, Hrvatska", "00000000000",
                    VatStatus.OutsideRegister, "studio@example.invalid", "HR0000000000000000000", "DEMOHR22",
                    "DEV", 1, "EUR", "hr", 30, DemoVatIdentifier);
                if (mode.DemoForm == TaxpayerForm.Jdoo)
                {
                    taxpayer = taxpayer with
                    {
                        Form = TaxpayerForm.Jdoo, Name = "Primjer Digital Studio j.d.o.o.", Oib = DemoCompanyOib,
                        VatIdentifier = "HR" + DemoCompanyOib, VatStatus = VatStatus.Registered,
                        Company = new("Zagreb", "Primjerni trgovački sud", "DEMO-MBS", "Iva Primjer",
                            "Primjerna banka d.d.", "Zagreb", 1m, 1m)
                    };
                    db.BookAccounts.AddRange(CompanyLedger.SuggestedAccounts());
                }
                db.Taxpayers.Add(new() { Id = 1, DetailsJson = JsonSerializer.Serialize(taxpayer) });
                var customer = new CustomerDetails(
                    "Northbridge Sandbox Ltd", "Example House\nLondon", "GB", "GB", CustomerKind.Business,
                    "DEMO-GB-001", null, "GBP", "en", 30);
                db.Customers.Add(NewCustomer(DemoCustomerId, customer));
            }
            await db.SaveChangesAsync(ct);
        }

        if (mode.IsDemo)
            await EnsureDemoFixtures(ct);
    }

    private async Task EnsureDemoFixtures(CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var taxpayer = await db.Taxpayers.SingleAsync(ct);
        var details = FromJson<TaxpayerDetails>(taxpayer.DetailsJson);
        var updated = details with
        {
            VatIdentifier = details.VatIdentifier ?? (details.Form == TaxpayerForm.Jdoo ? "HR" + details.Oib : DemoVatIdentifier),
            GbpBank = details.GbpBank ?? (details.Form == TaxpayerForm.Obrt
                ? new GbpBankDetails(details.Name, "000000", "00001234", "GB00DEMO00000000000000", "DEMOGB20", "DEMOGB21")
                : null)
        };
        if (updated != details)
            taxpayer.DetailsJson = JsonSerializer.Serialize(updated);

        if (!await db.Customers.AnyAsync(row => row.Id == DemoEuCustomerId, ct))
        {
            var customer = new CustomerDetails(
                "Beispiel Sandbox GmbH", "Beispielhaus\nBerlin", "DE", "DE", CustomerKind.Business,
                "DEMO-DE-001", "DE000000000", "EUR", "en", 30);
            db.Customers.Add(NewCustomer(DemoEuCustomerId, customer));
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<TaxpayerDetails?> GetTaxpayer(CancellationToken ct)
    {
        var taxpayer = await db.Taxpayers.AsNoTracking().SingleOrDefaultAsync(ct);
        return taxpayer is null ? null : FromJson<TaxpayerDetails>(taxpayer.DetailsJson);
    }

    public async Task<TaxpayerDetails> UpdateTaxpayer(TaxpayerDetails input, CancellationToken ct)
    {
        if (mode.IsDemo)
            throw new RuleViolation("demoProfile", 409);
        var details = Validation.Taxpayer(input);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var taxpayer = await db.Taxpayers.SingleOrDefaultAsync(ct);
        if (taxpayer is null)
        {
            db.Taxpayers.Add(new() { Id = 1, DetailsJson = JsonSerializer.Serialize(details) });
        }
        else
        {
            var previous = FromJson<TaxpayerDetails>(taxpayer.DetailsJson);
            var hasBooks = await db.Journal.AnyAsync(ct);
            if ((previous.Oib != details.Oib || previous.Form != details.Form) &&
                (hasBooks || await db.InvoiceSequences.AnyAsync(ct) || await db.SupplyReviews.AnyAsync(ct) || await db.ImportBatches.AnyAsync(ct) || await db.ElectronicInvoices.AnyAsync(ct) || await db.TradeSales.AnyAsync(ct) || await db.YearRevisions.AnyAsync(ct) || await db.TradeRevisions.AnyAsync(ct) || await db.Documents.AnyAsync(ct) || await db.CompanyUsers.AnyAsync(ct) ||
                    await db.FlatRateReports.AnyAsync(ct) || await db.StandaloneReceipts.AnyAsync(ct) ||
                    await db.RevolutTransactions.AnyAsync(ct) || await db.AdvanceAssessments.AnyAsync(ct) ||
                    await db.TaxPayments.AnyAsync(ct) || await db.ContributionPeriods.AnyAsync(ct) ||
                    await db.PosdDeadlines.AnyAsync(ct) || await db.ImportedCustomers.AnyAsync(ct)))
                throw new RuleViolation("fixedTaxpayer", 409);
            if (hasBooks && previous.Iban != details.Iban)
                throw new RuleViolation("fixedBookAccount", 409);
            taxpayer.DetailsJson = WithSetup(details, previous.Oib == details.Oib && previous.Form == details.Form
                ? System.Text.Json.Nodes.JsonNode.Parse(taxpayer.DetailsJson)!["SetupEvidence"] : null);
        }
        if (details.Form == TaxpayerForm.Jdoo && !await db.BookAccounts.AnyAsync(ct))
            db.BookAccounts.AddRange(CompanyLedger.SuggestedAccounts());
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return details;
    }

    internal async Task<TaxpayerDetails> RequireCompany(CancellationToken ct)
    {
        var profile = await GetTaxpayer(ct);
        return profile?.Form == TaxpayerForm.Jdoo ? profile : throw new RuleViolation("companyOnly", 409);
    }

    internal async Task RequireObrt(CancellationToken ct)
    {
        if ((await GetTaxpayer(ct))?.Form == TaxpayerForm.Jdoo)
            throw new RuleViolation("obrtOnly", 409);
    }

    internal async Task<TaxpayerDetails> RequireObrtProfile(CancellationToken ct)
    {
        var taxpayer = await GetTaxpayer(ct) ?? throw new RuleViolation("profileRequired", 409);
        return taxpayer.Form == TaxpayerForm.Obrt ? taxpayer : throw new RuleViolation("obrtOnly", 409);
    }

    public async Task<Page<CustomerView>> FindCustomers(string? search, int? page, CancellationToken ct)
    {
        var query = db.Customers.AsNoTracking();
        var pattern = SearchPattern(search);
        if (pattern is not null)
            query = query.Where(customer => EF.Functions.ILike(customer.SearchText, pattern, "\\"));

        var pageNumber = PageNumber(page);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderBy(customer => customer.Name).ThenBy(customer => customer.Id)
            .Skip((pageNumber - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(rows.Select(customer => new CustomerView(customer.Id, FromJson<CustomerDetails>(customer.DetailsJson))).ToList(),
            pageNumber, PageSize, count);
    }

    public async Task<CustomerView> GetCustomer(Guid id, CancellationToken ct)
    {
        var customer = await db.Customers.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new RuleViolation("customerNotFound", 404);
        return new(customer.Id, FromJson<CustomerDetails>(customer.DetailsJson));
    }

    public async Task<CustomerView> SaveCustomer(Guid? id, CustomerDetails input, CancellationToken ct)
    {
        var details = Validation.Customer(input);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        if (id is null)
        {
            var created = NewCustomer(Guid.CreateVersion7(), details);
            db.Customers.Add(created);
            id = created.Id;
        }
        else
        {
            var customer = await db.Customers.SingleOrDefaultAsync(row => row.Id == id, ct)
                ?? throw new RuleViolation("customerNotFound", 404);
            customer.Name = details.Name;
            customer.SearchText = CustomerSearch(details);
            customer.DetailsJson = JsonSerializer.Serialize(details);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(id.Value, details);
    }

    internal static CustomerRecord NewCustomer(Guid id, CustomerDetails details) => new()
    {
        Id = id, Name = details.Name, SearchText = CustomerSearch(details),
        DetailsJson = JsonSerializer.Serialize(details)
    };

    private static string CustomerSearch(CustomerDetails details) =>
        string.Join(" ", details.Name, details.BillingCountry, details.BusinessIdentifier, details.VatIdentifier);

    internal const int PageSize = 25;

    internal static int PageNumber(int? page) => page is null ? 1 :
        page is >= 1 and <= 1_000_000 ? page.Value : throw new RuleViolation("page");

    internal static string? SearchPattern(string? search)
    {
        var term = Validation.Optional(search, 150, "search");
        return term is null ? null : "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
    }

    internal static T FromJson<T>(string value) =>
        JsonSerializer.Deserialize<T>(value) ?? throw new InvalidOperationException("Stored business data is missing.");

    public Task<bool> IsSetupRequired(CancellationToken ct) =>
        db.Installations.AnyAsync(row => row.AdminHash == null, ct);

    public Task<string?> AdminHash(CancellationToken ct) =>
        db.Installations.Select(row => row.AdminHash).SingleAsync(ct);

    public async Task SetInitialAdminHash(string hash, CancellationToken ct)
    {
        var changed = await db.Installations.Where(row => row.AdminHash == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.AdminHash, hash), ct);
        if (changed != 1)
            throw new RuleViolation("alreadySetUp", 409);
    }
}
