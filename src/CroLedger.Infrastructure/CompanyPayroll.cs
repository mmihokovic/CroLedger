using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CompanyLedger
{
    public async Task<IReadOnlyList<PayrollPersonView>> People(CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        var records = await db.PayrollPeople.AsNoTracking().ToListAsync(ct);
        return records.Select(Person).OrderBy(row => row.Profile.Name, StringComparer.CurrentCulture).ToArray();
    }

    public async Task<PayrollPersonView> SavePerson(PayrollPersonInput input, string actor, CancellationToken ct)
    {
        var name = Validation.Require(input.Name, 150, "name");
        var address = Validation.Require(input.Address, 250, "address");
        var oib = Validation.Require(input.Oib, 11, "oib");
        var municipality = Code(input.MunicipalityCode, 5);
        var evidence = Validation.Require(input.InsuranceEvidence, 250, "insuranceEvidence");
        var iban = input.Iban.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        if (!Validation.ValidOib(oib) || oib == "00000000000" || input.Id == Guid.Empty)
            throw new RuleViolation("oib");
        if (!Validation.ValidCroatianIban(iban) && (iban.Length != 0 || Salaried(input.Basis)))
            throw new RuleViolation("iban");
        if (input.From.Year < 2000 || input.To < input.From || input.From.Year > 2099)
            throw new RuleViolation("bookDate");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var person = await db.PayrollPeople.FindAsync([input.Id], ct);
        if ((person is not null && person.Oib != oib) ||
            await db.PayrollPeople.AnyAsync(row => row.Id != input.Id && row.Oib == oib, ct))
            throw new RuleViolation("payrollPersonExists", 409);
        var profile = input with { Name = name, Oib = oib, Address = address, Iban = iban,
            MunicipalityCode = municipality, InsuranceEvidence = evidence };
        var json = JsonSerializer.Serialize(profile);
        if (person is null)
        {
            person = new() { Id = input.Id, Oib = oib, Profile = json, UpdatedBy = actor };
            db.PayrollPeople.Add(person);
        }
        else
        {
            person.Profile = json;
            person.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Person(person);
    }

    public async Task<PayrollDocument> PreviewPayroll(PayrollRunInput input, CancellationToken ct)
    {
        var company = await directory.RequireCompany(ct);
        return await CalculatePayroll(input, company, ct);
    }

    public async Task<PayrollRunView> PostPayroll(PayrollRunInput input, string actor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        var company = await directory.RequireCompany(ct);
        if (input.Id == Guid.Empty)
            throw new RuleViolation("bookReference");
        var digest = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        var prior = await db.PayrollRuns.FindAsync([input.Id], ct);
        if (prior is not null)
        {
            if (prior.InputDigest != digest)
                throw new RuleViolation("payrollDuplicate", 409);
            return Run(prior);
        }
        if (await db.PayrollRuns.AnyAsync(row => row.Year == input.Year && row.Month == input.Month && row.ReversalId == null, ct))
            throw new RuleViolation("payrollDuplicate", 409);
        await RequireBookDate(input.BookedOn, ct);
        var document = await CalculatePayroll(input, company, ct);
        var accounts = input.Accounts;
        var totals = document.Payslips.Select(line => line.Amounts).ToArray();
        var lines = new List<BookLine>();
        foreach (var (account, value) in new (string, decimal)[]
        {
            (accounts.Wages, totals.Sum(row => row.Gross)), (accounts.EmployerCost, totals.Sum(row => row.Health)),
            (accounts.NetPayable, -totals.Sum(row => row.Net)), (accounts.IncomeTax, -totals.Sum(row => row.IncomeTax)),
            (accounts.PensionOne, -totals.Sum(row => row.PensionOne)), (accounts.PensionTwo, -totals.Sum(row => row.PensionTwo)),
            (accounts.Health, -totals.Sum(row => row.Health))
        })
        {
            if (value != 0m)
                lines.Add(BookLine.FromAmount(await RequireGeneralAccount(account, ct), value));
        }
        var journal = AddEntry(EntryKind.Payroll, input.Id, input.BookedOn,
            FormattableString.Invariant($"Plaće {input.Year:D4}-{input.Month:D2}"), "Obračun plaća", actor, lines);
        var run = new PayrollRunRecord
        {
            Id = input.Id, Year = input.Year, Month = input.Month, JournalId = journal.Id,
            Document = JsonSerializer.Serialize(document), InputDigest = digest, PostedBy = actor
        };
        db.PayrollRuns.Add(run);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Run(run);
    }

    public async Task<IReadOnlyList<PayrollRunView>> PayrollRuns(CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return (await db.PayrollRuns.AsNoTracking().OrderByDescending(row => row.Year).ThenByDescending(row => row.Month)
            .ThenByDescending(row => row.Id).Take(24).ToListAsync(ct)).Select(Run).ToArray();
    }

    public async Task<PayrollRunView> PayrollRun(Guid id, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return Run(await RequirePayrollRun(id, ct));
    }

    public async Task<PayrollRunView> RecordPayrollFiling(Guid id, PayrollFilingInput input, CancellationToken ct)
    {
        var reference = Validation.Require(input.Reference, 250, "bookReference");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var run = await RequirePayrollRun(id, ct);
        var document = BusinessDirectory.FromJson<PayrollDocument>(run.Document);
        if (input.FiledOn < document.BookedOn || input.FiledOn > clock.Today)
            throw new RuleViolation("bookDate");
        if (run.FiledOn is not null && (run.FiledOn != input.FiledOn || run.FilingReference != reference))
            throw new RuleViolation("payrollDuplicate", 409);
        run.FiledOn = input.FiledOn;
        run.FilingReference = reference;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Run(run);
    }

    public async Task<PayrollRunView> ReversePayroll(Guid id, ReverseAdjustmentInput input, string actor, CancellationToken ct)
    {
        var reason = Validation.Require(input.Reason, 300, "bookDescription");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var run = await RequirePayrollRun(id, ct);
        var original = await GetEntry(run.JournalId, ct);
        await RequireBookDate(input.Date, ct);
        if (input.Date < original.Date)
            throw new RuleViolation("bookDate");
        if (run.ReversalId is { } reversalId)
        {
            var prior = await GetEntry(reversalId, ct);
            if (prior.Date != input.Date || prior.Description != reason)
                throw new RuleViolation("payrollDuplicate", 409);
            return Run(run);
        }
        var lines = original.Lines.Select(line => new BookLine(line.Account, line.Credit, line.Debit)).ToArray();
        var reversed = AddEntry(EntryKind.Reversal, original.Id, input.Date, original.Reference, reason, actor, lines);
        run.ReversalId = reversed.Id;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Run(run);
    }

    private async Task<PayrollDocument> CalculatePayroll(PayrollRunInput input, TaxpayerDetails company, CancellationToken ct)
    {
        if (input.Year is not (2026 or 2027) || input.Month is < 1 or > 12 || input.Lines.Count is < 1 or > 100)
            throw new RuleViolation("payrollInputs");
        var start = new DateOnly(input.Year, input.Month, 1);
        var following = start.AddMonths(1);
        var end = following.AddDays(-1);
        var reference = Validation.Require(input.Reference, 250, "bookReference");
        if (input.BookedOn < end || input.Lines.Any(line => line is null) ||
            input.Lines.Select(line => line.PersonId).Distinct().Count() != input.Lines.Count)
            throw new RuleViolation("payrollInputs");
        var people = (await db.PayrollPeople.AsNoTracking().ToListAsync(ct)).Select(row => Person(row).Profile)
            .Where(person => Salaried(person.Basis) && person.From <= end && (person.To == null || person.To >= start))
            .ToDictionary(person => person.Id);
        var slips = new List<PayrollSlip>();
        foreach (var line in input.Lines)
        {
            if (!people.TryGetValue(line.PersonId, out var person) || person.From > start || person.To < end ||
                line.Hours is <= 0m or > 744m || Money.Round(line.Hours) != line.Hours)
                throw new RuleViolation("payrollInsuranceBasis");
            var director = person.Basis == InsuranceBasis.EmployedDirector;
            if (director && input.Year != 2026)
                Validation.Require(line.DirectorBaseEvidence, 250, "directorBaseRequired");
            var verified = line with { TaxEvidence = Validation.Require(line.TaxEvidence, 250, "payrollTaxEvidence"),
                RecipientCode = Code(line.RecipientCode, 4), IncomeCode = Code(line.IncomeCode, 4) };
            var amounts = Payroll.Calculate(new(input.Year, line.Gross, line.WorkFraction, director, director && people.Count == 1,
                person.SecondPillar, line.Allowance, line.LowerRate, line.UpperRate, line.TotalMonthlyGross, line.ReviewedDirectorBase));
            slips.Add(new(person, verified, amounts));
        }
        return new(input.Year, input.Month, input.BookedOn, following.AddDays(14), reference, company.Name, company.Oib,
            company.Address, slips);
    }

    private Task<PayrollRunRecord?> FindPayroll(Guid id, CancellationToken ct) => db.PayrollRuns.FindAsync([id], ct).AsTask();

    private async Task<PayrollRunRecord> RequirePayrollRun(Guid id, CancellationToken ct) => await FindPayroll(id, ct)
        ?? throw new RuleViolation("payrollMissing", 404);

    private static PayrollRunView Run(PayrollRunRecord row) => new(row.Id, BusinessDirectory.FromJson<PayrollDocument>(row.Document),
        row.JournalId, row.ReversalId, row.FiledOn, row.FilingReference, row.PostedBy);

    private static PayrollPersonView Person(PayrollPersonRecord row) => new(BusinessDirectory.FromJson<PayrollPersonInput>(row.Profile), row.UpdatedBy);

    private static bool Salaried(InsuranceBasis basis) => basis is InsuranceBasis.Employee or InsuranceBasis.EmployedDirector;

    private static string Code(string value, int digits)
    {
        var code = Validation.Require(value, digits, "payrollCode");
        return code.Length == digits && code.All(char.IsAsciiDigit) ? code : throw new RuleViolation("payrollCode");
    }
}
