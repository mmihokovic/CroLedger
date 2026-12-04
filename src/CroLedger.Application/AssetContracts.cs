namespace CroLedger.Application;

public sealed record AssetInput(Guid Id, string Code, string Name, Guid AcquisitionEntryId, DateOnly AcquiredOn,
    DateOnly InServiceOn, DateOnly DepreciationFrom, decimal Cost, decimal Residual, int LifeMonths,
    decimal OpeningDepreciation, string AssetAccount, string AccumulatedAccount, string ExpenseAccount, string Evidence);
public sealed record AssetView(AssetInput Asset, decimal Accumulated, decimal CarryingAmount, DateOnly? DisposedOn);
public sealed record DepreciationInput(int Year, int Month);
public sealed record DepreciationView(Guid Id, Guid AssetId, string AssetCode, DateOnly Month, decimal Amount, Guid JournalId);
public sealed record DisposalInput(DateOnly Date, string LossAccount, string Evidence);

public enum StockAction { Receive, Issue, Count }
public sealed record StockItemInput(Guid Id, string Code, string Name, string Unit, string InventoryAccount);
public sealed record StockItemView(StockItemInput Item, decimal Quantity, decimal Value, DateOnly? UpdatedOn);
public sealed record StockMovementInput(Guid Id, StockAction Action, DateOnly Date, decimal Quantity, decimal? UnitCost,
    string OffsetAccount, string Evidence);
public sealed record StockMovementView(Guid Id, Guid ItemId, StockAction Action, DateOnly Date, decimal Quantity,
    decimal QuantityChange, decimal ValueChange, string Evidence, Guid? JournalId, string RecordedBy);
