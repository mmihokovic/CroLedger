namespace CroLedger.Infrastructure;

public sealed class BusinessClock(TimeProvider time)
{
    private static readonly TimeZoneInfo Zagreb = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zagreb");

    public DateTimeOffset Now => time.GetUtcNow();
    public DateTime LocalNow => TimeZoneInfo.ConvertTime(Now, Zagreb).DateTime;
    public DateOnly Today => DateOn(Now);
    public static DateOnly DateOn(DateTimeOffset utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, Zagreb).DateTime);
}
