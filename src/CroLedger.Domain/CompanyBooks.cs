namespace CroLedger.Domain;

public enum EntryKind { Opening, Sale, Credit, Purchase, ExternalSale, Bank, Adjustment, Reversal, EuServicePurchase, Payroll, Depreciation, Stock, CorporateTax, ProfitAllocation, Closing, Disposal }
public enum OpenItemKind { Receivable, Payable }
public enum AccountPurpose { General, Bank, Receivables, Payables, Revenue, InputVat, OutputVat, ExchangeGain, ExchangeLoss }

public sealed record BookLine(string Account, decimal Debit, decimal Credit, Guid? OpenItemId = null)
{
    public static BookLine FromAmount(string account, decimal amount, Guid? openItemId = null) =>
        new(account, Math.Max(0m, amount), Math.Max(0m, -amount), openItemId);
}

public static class DoubleEntry
{
    public static bool IsMoney(decimal amount) =>
        Math.Abs(amount) <= 100_000_000_000_000m && amount == Money.Round(amount);

    public static void Validate(IReadOnlyList<BookLine> lines, bool allowEmpty = false)
    {
        if (allowEmpty && lines.Count == 0)
            return;
        if (lines.Count is < 2 or > 1000 || lines.Any(line => line is null ||
            !IsMoney(line.Debit) || !IsMoney(line.Credit) || line.Debit < 0m || line.Credit < 0m ||
            (line.Debit == 0m) == (line.Credit == 0m)))
            throw new RuleViolation("bookAmounts");
        if (lines.Sum(line => line.Debit) != lines.Sum(line => line.Credit))
            throw new RuleViolation("unbalancedEntry");
    }

    public static decimal CarryingAmount(decimal originalAmount, decimal originalEuro, decimal openAmount,
        decimal openEuro, decimal paidAmount)
    {
        if (paidAmount <= 0m || paidAmount > openAmount || !IsMoney(paidAmount))
            throw new RuleViolation("allocationAmount");
        if (paidAmount == openAmount)
            return openEuro;

        var amountSettled = originalAmount - openAmount + paidAmount;
        var euroSettled = originalEuro - openEuro;
        return Money.Round(amountSettled / originalAmount * originalEuro) - euroSettled;
    }
}
