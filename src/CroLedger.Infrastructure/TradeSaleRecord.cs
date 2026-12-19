namespace CroLedger.Infrastructure;

internal sealed class TradeSaleRecord
{
    public Guid Id { get; init; }
    public int Year { get; init; }
    public required string Number { get; init; }
    public required string Snapshot { get; init; }
    public required string Digest { get; init; }
    public required byte[] Original { get; init; }
    public Guid? Jir { get; set; }
    public string? Confirmation { get; set; }
    public required string Actor { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}
