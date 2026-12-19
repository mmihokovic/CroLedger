using System.Globalization;
using System.Text.RegularExpressions;

namespace CroLedger.Domain;

public sealed record SeriesChoice(string Suffix, int Last, string Next);

public static partial class HistoricalNumbering
{
    [GeneratedRegex(@"^([1-9][0-9]{0,5})(-[A-Za-z0-9]{1,20}-[0-9]{1,20})$")]
    private static partial Regex Legacy();

    public static string Format(int year, string series, int value, string suffix) =>
        suffix == "" ? FormattableString.Invariant($"{year}-{series}-{value:D6}") :
            value.ToString(CultureInfo.InvariantCulture) + suffix;

    public static SeriesChoice[] Choices(int year, string series, int previous, IEnumerable<string> numbers, string? mapped)
    {
        var prefix = FormattableString.Invariant($"{year}-{series}-");
        var groups = new Dictionary<string, int>();
        foreach (var number in numbers)
        {
            string suffix;
            int value;
            if (number.StartsWith(prefix, StringComparison.Ordinal) && number.Length == prefix.Length + 6 &&
                int.TryParse(number.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out value))
                suffix = "";
            else if (Legacy().Match(number) is { Success: true } match)
            {
                suffix = match.Groups[2].Value;
                value = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            else continue;
            if (mapped != null && suffix != mapped) continue;
            groups[suffix] = Math.Max(value, groups.GetValueOrDefault(suffix, previous));
        }
        return groups.OrderBy(p => p.Key, StringComparer.Ordinal).Where(p => p.Value < 999999)
            .Select(p => new SeriesChoice(p.Key, p.Value, Format(year, series, p.Value + 1, p.Key))).ToArray();
    }
}
