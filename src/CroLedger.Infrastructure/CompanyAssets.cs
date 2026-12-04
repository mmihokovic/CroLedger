using System.Security.Cryptography;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed partial class CompanyLedger
{
    public async Task<IReadOnlyList<AssetView>> Assets(CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return (await db.Assets.AsNoTracking().OrderBy(row => row.Code).ToListAsync(ct)).Select(Asset).ToArray();
    }

    public async Task<AssetView> RegisterAsset(AssetInput input, string actor, CancellationToken ct)
    {
        var normalized = input with
        {
            Code = Validation.Require(input.Code, 40, "bookReference"), Name = Validation.Require(input.Name, 150, "name"),
            Evidence = Validation.Require(input.Evidence, 250, "bookReference")
        };
        if (input.Id == Guid.Empty || input.AcquiredOn.Year < 2000 || input.InServiceOn < input.AcquiredOn ||
            input.InServiceOn > clock.Today || input.DepreciationFrom.Day != 1 ||
            input.DepreciationFrom.Year < 2000 || input.DepreciationFrom.AddMonths(1) <= input.InServiceOn ||
            input.LifeMonths is < 1 or > 1200 || input.Cost <= 0m || input.Residual < 0m || input.Residual >= input.Cost ||
            input.OpeningDepreciation < 0m || input.OpeningDepreciation > input.Cost - input.Residual ||
            !DoubleEntry.IsMoney(input.Cost) || !DoubleEntry.IsMoney(input.Residual) || !DoubleEntry.IsMoney(input.OpeningDepreciation))
            throw new RuleViolation("assetInputs");
        var snapshot = JsonSerializer.Serialize(normalized);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var prior = await db.Assets.FindAsync([input.Id], ct);
        if (prior is not null)
        {
            if (BusinessDirectory.FromJson<AssetInput>(prior.Snapshot) != normalized)
                throw new RuleViolation("assetConflict", 409);
            return Asset(prior);
        }
        if (await db.Assets.AnyAsync(row => row.Code == normalized.Code, ct))
            throw new RuleViolation("assetConflict", 409);
        foreach (var account in new[] { input.AssetAccount, input.AccumulatedAccount, input.ExpenseAccount })
            await RequireGeneralAccount(account, ct);
        if (new[] { input.AssetAccount, input.AccumulatedAccount, input.ExpenseAccount }.Distinct().Count() != 3)
            throw new RuleViolation("bookAccount");
        var purchase = await GetEntry(input.AcquisitionEntryId, ct);
        var debit = purchase.Lines.Where(line => line.Account == input.AssetAccount).Sum(line => line.Debit - line.Credit);
        var allocated = await db.Assets.Where(row => row.AcquisitionEntryId == purchase.Id && row.AssetAccount == input.AssetAccount)
            .SumAsync(row => row.Cost, ct);
        if (input.Cost > debit - allocated || purchase.Date < input.AcquiredOn ||
            input.OpeningDepreciation != 0m && purchase.Kind != EntryKind.Opening)
            throw new RuleViolation("assetAcquisition");
        if (input.OpeningDepreciation > 0m)
        {
            var booked = purchase.Lines.Where(line => line.Account == input.AccumulatedAccount).Sum(line => line.Credit - line.Debit);
            var registered = await db.Assets.Where(row => row.AcquisitionEntryId == purchase.Id).Select(row => row.Snapshot).ToListAsync(ct);
            var consumed = registered.Select(BusinessDirectory.FromJson<AssetInput>)
                .Where(asset => asset.AccumulatedAccount == input.AccumulatedAccount).Sum(asset => asset.OpeningDepreciation);
            if (input.OpeningDepreciation > booked - consumed)
                throw new RuleViolation("assetAcquisition");
        }
        var record = new AssetRecord { Id = input.Id, Code = normalized.Code, Snapshot = snapshot, AcquisitionEntryId = purchase.Id,
            AssetAccount = input.AssetAccount, Cost = input.Cost, Accumulated = input.OpeningDepreciation, RecordedBy = actor };
        db.Assets.Add(record);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Asset(record);
    }

    public async Task<IReadOnlyList<DepreciationView>> Depreciate(DepreciationInput input, string actor, CancellationToken ct)
    {
        if (input.Year is < 2000 or > 2099 || input.Month is < 1 or > 12)
            throw new RuleViolation("bookPeriod");
        var period = new DateOnly(input.Year, input.Month, 1);
        var end = period.AddMonths(1).AddDays(-1);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        await RequireBookDate(end, ct);
        var existing = await db.Depreciation.Where(row => row.Month == period).ToListAsync(ct);
        var assets = await db.Assets.Where(row => row.DisposedOn == null).ToListAsync(ct);
        foreach (var asset in assets)
        {
            var facts = BusinessDirectory.FromJson<AssetInput>(asset.Snapshot);
            if (period < facts.DepreciationFrom || existing.Any(row => row.AssetId == asset.Id))
                continue;
            if (asset.DepreciatedThrough > period)
                throw new RuleViolation("assetDepreciationOrder");
            var start = facts.DepreciationFrom;
            var months = (period.Year - start.Year) * 12 + period.Month - start.Month + 1;
            var cumulative = Money.Round((facts.Cost - facts.Residual) * Math.Min(months, facts.LifeMonths) / facts.LifeMonths);
            var amount = cumulative - asset.Accumulated;
            if (amount <= 0m)
                continue;
            var id = Guid.CreateVersion7();
            var journal = AddEntry(EntryKind.Depreciation, id, end, facts.Code, facts.Name, actor,
                [BookLine.FromAmount(facts.ExpenseAccount, amount), BookLine.FromAmount(facts.AccumulatedAccount, -amount)]);
            var record = new DepreciationRecord { Id = id, AssetId = asset.Id, AssetCode = asset.Code, Month = period,
                Amount = amount, JournalId = journal.Id };
            db.Depreciation.Add(record);
            existing.Add(record);
            asset.Accumulated += amount;
            asset.DepreciatedThrough = period;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return existing.OrderBy(row => row.AssetCode, StringComparer.Ordinal).Select(row =>
            new DepreciationView(row.Id, row.AssetId, row.AssetCode, row.Month, row.Amount, row.JournalId)).ToArray();
    }

    public async Task<AssetView> DisposeAsset(Guid id, DisposalInput input, string actor, CancellationToken ct)
    {
        var evidence = Validation.Require(input.Evidence, 250, "bookReference");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        await RequireBookDate(input.Date, ct);
        var asset = await db.Assets.FindAsync([id], ct) ?? throw new RuleViolation("assetMissing", 404);
        var facts = BusinessDirectory.FromJson<AssetInput>(asset.Snapshot);
        if (asset.DisposedOn is not null || input.Date < facts.InServiceOn ||
            asset.DepreciatedThrough?.AddMonths(1).AddDays(-1) > input.Date)
            throw new RuleViolation("assetConflict", 409);
        var loss = await RequireGeneralAccount(input.LossAccount, ct);
        if (loss == facts.AssetAccount || loss == facts.AccumulatedAccount)
            throw new RuleViolation("bookAccount");
        var lines = new List<BookLine> { BookLine.FromAmount(facts.AssetAccount, -asset.Cost) };
        if (asset.Accumulated > 0m)
            lines.Add(BookLine.FromAmount(facts.AccumulatedAccount, asset.Accumulated));
        if (asset.Cost > asset.Accumulated)
            lines.Add(BookLine.FromAmount(loss, asset.Cost - asset.Accumulated));
        var journal = AddEntry(EntryKind.Disposal, asset.Id, input.Date, evidence, facts.Name, actor, lines);
        asset.DisposedOn = input.Date;
        asset.DisposalEntryId = journal.Id;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Asset(asset);
    }

    public async Task<IReadOnlyList<StockItemView>> StockItems(CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return (await db.StockItems.AsNoTracking().OrderBy(row => row.Code).ToListAsync(ct)).Select(Stock).ToArray();
    }

    public async Task<StockItemView> CreateStockItem(StockItemInput input, CancellationToken ct)
    {
        var item = input with { Code = Validation.Require(input.Code, 40, "bookReference"),
            Name = Validation.Require(input.Name, 150, "name"), Unit = Validation.Require(input.Unit, 30, "unit") };
        if (input.Id == Guid.Empty)
            throw new RuleViolation("bookReference");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        await RequireGeneralAccount(item.InventoryAccount, ct);
        var previous = await db.StockItems.FindAsync([item.Id], ct);
        if (previous is not null)
        {
            if (BusinessDirectory.FromJson<StockItemInput>(previous.Snapshot) != item)
                throw new RuleViolation("stockConflict", 409);
            return Stock(previous);
        }
        if (await db.StockItems.AnyAsync(row => row.Code == item.Code, ct))
            throw new RuleViolation("stockConflict", 409);
        var record = new StockItemRecord { Id = input.Id, Code = item.Code, Snapshot = JsonSerializer.Serialize(item) };
        db.StockItems.Add(record);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Stock(record);
    }

    public async Task<StockMovementView> MoveStock(Guid id, StockMovementInput input, string actor, CancellationToken ct)
    {
        var evidence = Validation.Require(input.Evidence, 250, "bookReference");
        if (input.Id == Guid.Empty || input.Quantity < 0m || input.Quantity > 1_000_000_000m ||
            decimal.Round(input.Quantity, 4) != input.Quantity || input.Quantity == 0m && input.Action != StockAction.Count)
            throw new RuleViolation("stockQuantity");
        var signature = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockInstallation(ct);
        await directory.RequireCompany(ct);
        var item = await db.StockItems.FindAsync([id], ct) ?? throw new RuleViolation("stockMissing", 404);
        var previous = await db.StockMovements.FindAsync([input.Id], ct);
        if (previous is not null)
        {
            if (previous.ItemId != id || previous.Signature != signature)
                throw new RuleViolation("stockConflict", 409);
            return Movement(previous);
        }
        await RequireBookDate(input.Date, ct);
        if (input.Date < item.UpdatedOn)
            throw new RuleViolation("stockOrder");
        var delta = input.Action switch { StockAction.Receive => input.Quantity, StockAction.Issue => -input.Quantity,
            StockAction.Count => input.Quantity - item.Quantity, _ => throw new RuleViolation("stockQuantity") };
        if (item.Quantity + delta < 0m)
            throw new RuleViolation("stockQuantity");
        var value = delta switch
        {
            > 0m => StockReceiptValue(input.UnitCost, delta),
            < 0m => -Money.Round(-delta / item.Quantity * item.Value),
            _ => 0m
        };
        var product = BusinessDirectory.FromJson<StockItemInput>(item.Snapshot);
        JournalEntry? journal = null;
        if (value != 0m)
        {
            var offset = await RequireGeneralAccount(input.OffsetAccount, ct);
            if (offset == product.InventoryAccount)
                throw new RuleViolation("bookAccount");
            journal = AddEntry(EntryKind.Stock, input.Id, input.Date, evidence, product.Name, actor,
                [BookLine.FromAmount(product.InventoryAccount, value), BookLine.FromAmount(offset, -value)]);
        }
        item.Quantity += delta;
        item.Value += value;
        item.UpdatedOn = input.Date;
        var record = new StockMovementRecord { Id = input.Id, ItemId = id, Action = input.Action, Date = input.Date,
            Quantity = input.Quantity, QuantityChange = delta, ValueChange = value, Evidence = evidence, Signature = signature,
            JournalId = journal?.Id, RecordedBy = actor };
        db.StockMovements.Add(record);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Movement(record);
    }

    public async Task<IReadOnlyList<StockMovementView>> StockHistory(Guid id, CancellationToken ct)
    {
        await directory.RequireCompany(ct);
        return (await db.StockMovements.AsNoTracking().Where(row => row.ItemId == id)
            .OrderByDescending(row => row.Date).ThenByDescending(row => row.Id).Take(200).ToListAsync(ct)).Select(Movement).ToArray();
    }

    private static decimal StockReceiptValue(decimal? price, decimal quantity)
    {
        if (price is not { } unit || unit <= 0m || unit > 1_000_000m || decimal.Round(unit, 6) != unit)
            throw new RuleViolation("stockCost");
        var value = Money.Round(unit * quantity);
        if (value <= 0m || !DoubleEntry.IsMoney(value))
            throw new RuleViolation("stockCost");
        return value;
    }

    private static AssetView Asset(AssetRecord row) => new(BusinessDirectory.FromJson<AssetInput>(row.Snapshot), row.Accumulated,
        row.DisposedOn is null ? row.Cost - row.Accumulated : 0m, row.DisposedOn);

    private static StockItemView Stock(StockItemRecord row) => new(BusinessDirectory.FromJson<StockItemInput>(row.Snapshot),
        row.Quantity, row.Value, row.UpdatedOn);

    private static StockMovementView Movement(StockMovementRecord row) => new(row.Id, row.ItemId, row.Action, row.Date,
        row.Quantity, row.QuantityChange, row.ValueChange, row.Evidence, row.JournalId, row.RecordedBy);
}
