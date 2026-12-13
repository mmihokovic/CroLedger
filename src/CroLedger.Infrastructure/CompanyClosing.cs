using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CompanyLedger
{
    public async Task<AnnualPreview> PreviewAnnual(AnnualCloseInput input, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        var saved = await db.AnnualCloses.FindAsync([input.Year], ct);
        return saved is null ? await CalculateAnnual(input, ct) : BusinessDirectory.FromJson<AnnualPreview>(saved.Report);
    }

    public async Task<AnnualCloseView> CloseAnnual(AnnualCloseInput input, string actor, CancellationToken ct)
    {
        var approval = Validation.Require(input.ApprovalReference, 250, "annualApproval");
        Validation.Require(input.InventoryEvidence, 250, "annualInventory");
        var end = YearEnd(input.Year);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var prior = await db.AnnualCloses.Include(row => row.Filings).SingleOrDefaultAsync(row => row.Year == input.Year, ct);
        if (prior is not null)
        {
            if (JsonSerializer.Serialize(BusinessDirectory.FromJson<AnnualCloseInput>(prior.Decisions)) != JsonSerializer.Serialize(input))
                throw new RuleViolation("closedPeriod", 409);
            return Close(prior);
        }
        await RequireBookDate(end, ct);
        var report = await CalculateAnnual(input, ct);
        if (report.MissingMappings.Count != 0 || report.Variances.Count != 0 || report.MissingStockCounts.Count != 0 ||
            report.UnpostedBankLines != 0 || report.ProfitTax is null)
            throw new RuleViolation("annualReconciliation", 409);
        foreach (var account in new[] { input.TaxExpenseAccount, input.TaxPayableAccount, input.RetainedAccount })
            await RequireGeneralAccount(account, ct);
        var groups = input.Accounts.ToDictionary(row => row.Account, row => row.Group);
        if (groups.GetValueOrDefault(input.TaxExpenseAccount) != FinancialGroup.Expenses ||
            groups.GetValueOrDefault(input.TaxPayableAccount) != FinancialGroup.Liabilities ||
            groups.GetValueOrDefault(input.RetainedAccount) != FinancialGroup.Equity)
            throw new RuleViolation("annualMappings");

        var expense = report.FinancialLines.SingleOrDefault(line => line.Account == input.TaxExpenseAccount)?.Balance ?? 0m;
        var delta = report.ProfitTax.Tax - expense;
        JournalEntry? taxJournal = null;
        var key = Guid.CreateVersion7();
        if (delta != 0m)
        {
            taxJournal = AddEntry(EntryKind.CorporateTax, key, end, approval, "Porez na dobit", actor,
                [BookLine.FromAmount(input.TaxExpenseAccount, delta), BookLine.FromAmount(input.TaxPayableAccount, -delta)]);
            await db.SaveChangesAsync(ct);
            report = await CalculateAnnual(input, ct);
        }
        var closingLines = report.FinancialLines.Where(row => row.Balance != 0m && row.Group is FinancialGroup.Income or FinancialGroup.Expenses)
            .Select(row => BookLine.FromAmount(row.Account, row.Group == FinancialGroup.Income ? row.Balance : -row.Balance)).ToList();
        var profit = closingLines.Sum(line => line.Debit - line.Credit);
        if (profit != 0m)
            closingLines.Add(BookLine.FromAmount(input.RetainedAccount, -profit));
        var closing = closingLines.Count == 0 ? null :
            AddEntry(EntryKind.Closing, key, end, approval, "Zaključak rezultata godine", actor, closingLines);
        var saved = new AnnualCloseRecord
        {
            Year = input.Year, Report = JsonSerializer.Serialize(report), Decisions = JsonSerializer.Serialize(input),
            TaxJournalId = taxJournal?.Id, ClosingJournalId = closing?.Id, ClosedBy = actor, ClosedAt = clock.Now
        };
        db.AnnualCloses.Add(saved);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Close(saved);
    }

    public async Task<IReadOnlyList<int>> ClosedYears(CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return await db.AnnualCloses.OrderByDescending(row => row.Year).Select(row => row.Year).ToListAsync(ct);
    }

    public async Task<AnnualCloseView> Annual(int year, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return Close(await RequireAnnual(year, ct));
    }

    public async Task<AnnualCloseView> AllocateReserve(int year, ReserveAllocationInput input, string actor, CancellationToken ct)
    {
        var decision = Validation.Require(input.DecisionReference, 250, "annualApproval");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var row = await RequireAnnual(year, ct);
        await RequireBookDate(input.Date, ct);
        if (input.Date <= YearEnd(year))
            throw new RuleViolation("bookDate");
        var report = BusinessDirectory.FromJson<AnnualPreview>(row.Report);
        var amount = report.LegalReserve.GetValueOrDefault();
        if (amount <= 0m || row.ReserveJournalId is not null)
            throw new RuleViolation("reserveUnavailable", 409);
        var prior = BusinessDirectory.FromJson<AnnualCloseInput>(row.Decisions);
        var reserve = await RequireGeneralAccount(input.ReserveAccount, ct);
        if (reserve == prior.RetainedAccount || prior.Accounts.SingleOrDefault(account => account.Account == reserve)?.Group != FinancialGroup.Equity)
            throw new RuleViolation("annualMappings");
        var entry = AddEntry(EntryKind.ProfitAllocation, Guid.CreateVersion7(), input.Date, decision,
            $"Zakonske rezerve {year}", actor, [BookLine.FromAmount(prior.RetainedAccount, amount), BookLine.FromAmount(reserve, -amount)]);
        row.ReserveJournalId = entry.Id;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Close(row);
    }

    public async Task<AnnualCloseView> RecordAnnualFiling(int year, AnnualFilingInput input, string actor, CancellationToken ct)
    {
        var file = ValidateDocument(input.Acknowledgement);
        var reference = Validation.Require(input.Reference, 250, "bookReference");
        if (input.AcceptedOn <= YearEnd(year) || input.AcceptedOn > clock.Today)
            throw new RuleViolation("bookDate");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var annual = await RequireAnnual(year, ct);
        var prior = annual.Filings.SingleOrDefault(row => row.Purpose == input.Purpose);
        if (prior is not null)
        {
            if (prior.AcceptedOn != input.AcceptedOn || prior.Reference != reference ||
                !prior.Original.AsSpan().SequenceEqual(input.Acknowledgement.Content))
                throw new RuleViolation("annualFilingConflict", 409);
            return Close(annual);
        }
        db.AnnualFilings.Add(new AnnualFilingRecord { Year = year, Purpose = input.Purpose, AcceptedOn = input.AcceptedOn,
            Reference = reference, FileName = file, Original = input.Acknowledgement.Content, RecordedBy = actor });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Close(annual);
    }

    public async Task<AttachmentInput> AnnualEvidence(int year, AnnualFilingPurpose purpose, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return await db.AnnualFilings.Where(row => row.Year == year && row.Purpose == purpose)
            .Select(row => new AttachmentInput(row.FileName, row.Original)).SingleOrDefaultAsync(ct)
            ?? throw new RuleViolation("bookDocumentNotFound", 404);
    }

    private async Task<AnnualPreview> CalculateAnnual(AnnualCloseInput input, CancellationToken ct)
    {
        var end = YearEnd(input.Year);
        var start = end.AddDays(1).AddYears(-1);
        var asOf = clock.Today < end ? clock.Today : end;
        if (asOf < start || input.Accounts.Count > 10_000 || input.Accounts.Any(row => row is null || string.IsNullOrEmpty(row.Account)) ||
            input.Accounts.Select(row => row.Account).Distinct(StringComparer.Ordinal).Count() != input.Accounts.Count)
            throw new RuleViolation("annualMappings");
        Validation.Require(input.TaxEvidence, 250, "annualTaxEvidence");
        if (input.Adjustments.Count > 500 || input.Adjustments.Any(row => row is null || row.Amount <= 0m || !DoubleEntry.IsMoney(row.Amount)))
            throw new RuleViolation("corporateTaxAmounts");
        foreach (var row in input.Adjustments)
        {
            Validation.Require(row.Description, 250, "bookDescription");
            Validation.Require(row.Evidence, 250, "bookReference");
        }
        var mapping = input.Accounts.ToDictionary(row => row.Account, StringComparer.Ordinal);
        var balance = await Balance(start, asOf, ct);
        var financial = new List<FinancialLine>();
        var missing = new List<string>();
        foreach (var row in balance.Lines)
        {
            var net = row.ClosingDebit - row.ClosingCredit;
            if (!mapping.TryGetValue(row.Account, out var group))
            {
                if (net != 0m || row.Debit != 0m || row.Credit != 0m)
                    missing.Add(row.Account);
                continue;
            }
            var value = group.Group is FinancialGroup.Liabilities or FinancialGroup.Equity or FinancialGroup.Income ? -net : net;
            financial.Add(new(row.Account, row.Name, group.Group, Validation.Optional(group.Aop, 8, "annualMappings"), value));
        }
        var unposted = await db.BankLines.CountAsync(row => row.Date <= asOf && row.EntryId == null, ct);
        var (variances, stockCounts) = await CheckRegisters(start, asOf, balance.Lines, ct);
        ProfitTaxAmounts? tax = null;
        decimal? profit = null;
        decimal? reserve = null;
        if (missing.Count == 0)
        {
            var income = financial.Where(row => row.Group == FinancialGroup.Income).Sum(row => row.Balance);
            var expenses = financial.Where(row => row.Group == FinancialGroup.Expenses && row.Account != input.TaxExpenseAccount)
                .Sum(row => row.Balance);
            tax = AnnualAccounts.ProfitTax(input.Year, input.RevenueForRate, income - expenses,
                input.Adjustments.Where(row => !row.Deduction).Sum(row => row.Amount),
                input.Adjustments.Where(row => row.Deduction).Sum(row => row.Amount), input.Advances, input.VerifiedBoundaryRate);
            profit = tax.PretaxProfit - tax.Tax;
            reserve = AnnualAccounts.Reserve(profit.Value, input.PrecedingLoss);
        }
        return new(input.Year, asOf, balance, financial, missing, variances, stockCounts, unposted, tax, profit, reserve,
            new DateOnly(input.Year + 1, 4, 30), end.AddMonths(6));
    }

    private async Task<(ReconciliationVariance[], string[])> CheckRegisters(DateOnly from, DateOnly to,
        IReadOnlyList<TrialBalanceLine> balance, CancellationToken ct)
    {
        var assets = await db.Assets.Where(row => row.DisposedOn == null || row.DisposedOn > to).AsNoTracking().ToListAsync(ct);
        var depreciation = await db.Depreciation.Where(row => row.Month <= to).GroupBy(row => row.AssetId)
            .Select(group => new { group.Key, Amount = group.Sum(row => row.Amount) }).ToDictionaryAsync(row => row.Key, row => row.Amount, ct);
        var values = new List<(string Account, decimal Value)>();
        foreach (var asset in assets)
        {
            var data = BusinessDirectory.FromJson<AssetInput>(asset.Snapshot);
            if (data.AcquiredOn > to)
                continue;
            values.Add((data.AssetAccount, data.Cost));
            values.Add((data.AccumulatedAccount, -data.OpeningDepreciation - depreciation.GetValueOrDefault(asset.Id)));
        }
        var movements = await db.StockMovements.Where(row => row.Date <= to).GroupBy(row => row.ItemId).Select(group => new
        {
            group.Key, Value = group.Sum(row => row.ValueChange), Quantity = group.Sum(row => row.QuantityChange),
            Counted = group.Any(row => row.Action == StockAction.Count && row.Date >= from)
        }).ToDictionaryAsync(row => row.Key, ct);
        var stock = await db.StockItems.AsNoTracking().Select(row => row.Snapshot).ToListAsync(ct);
        var missed = new List<string>();
        foreach (var item in stock.Select(BusinessDirectory.FromJson<StockItemInput>))
        {
            values.Add((item.InventoryAccount, movements.GetValueOrDefault(item.Id)?.Value ?? 0m));
            if (movements.TryGetValue(item.Id, out var movement) && movement.Quantity > 0m && !movement.Counted)
                missed.Add(item.Code);
        }
        var ledger = balance.ToDictionary(row => row.Account, row => row.ClosingDebit - row.ClosingCredit, StringComparer.Ordinal);
        var differences = values.GroupBy(row => row.Account, StringComparer.Ordinal).Select(group =>
            new ReconciliationVariance(group.Key, "inventory", group.Sum(row => row.Value), ledger.GetValueOrDefault(group.Key)))
            .Where(row => row.Register != row.Ledger).ToArray();
        return (differences, missed.ToArray());
    }

    private async Task<AnnualCloseRecord> RequireAnnual(int year, CancellationToken ct) => await db.AnnualCloses.Include(row => row.Filings)
        .SingleOrDefaultAsync(row => row.Year == year, ct) ?? throw new RuleViolation("annualMissing", 404);

    private static AnnualCloseView Close(AnnualCloseRecord row) => new(row.Year, BusinessDirectory.FromJson<AnnualPreview>(row.Report),
        BusinessDirectory.FromJson<AnnualCloseInput>(row.Decisions), row.TaxJournalId, row.ClosingJournalId, row.ReserveJournalId,
        row.ClosedBy, row.ClosedAt, row.Filings.Select(item => new AnnualFilingView(item.Purpose, item.AcceptedOn, item.Reference, item.FileName)).ToArray());

    private static DateOnly YearEnd(int year) => year is >= 2023 and <= 2099 ? new DateOnly(year, 12, 31) : throw new RuleViolation("bookPeriod");
}
