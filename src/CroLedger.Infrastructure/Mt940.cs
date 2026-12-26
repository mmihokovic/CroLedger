using System.Globalization;
using System.Text.RegularExpressions;
using CroLedger.Domain;

namespace CroLedger.Infrastructure;

// Single final statement, no SWIFT envelope. Dates in this subset are booking dates.
internal static partial class Mt940
{
    [GeneratedRegex(@"^:6[02]F:([CD])([0-9]{6})(GBP|EUR|USD)([0-9]{1,12},[0-9]{2})$")]
    private static partial Regex Balance();
    [GeneratedRegex(@"^:61:([0-9]{6})([CD])([0-9]{1,12},[0-9]{2})(N[A-Z]{3})([^/]{1,16})//([A-Za-z0-9-]{1,16})$")]
    private static partial Regex Movement();

    private static RuleViolation Invalid() => new("mtInvalid");
    private static DateOnly Day(string text) => DateOnly.TryParseExact("20" + text, "yyyyMMdd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : throw Invalid();
    private static decimal Money(string sign, string text) =>
        (sign == "D" ? -1 : 1) * decimal.Parse(text.Replace(',', '.'), CultureInfo.InvariantCulture);

    internal static ParsedStatement Read(string text, string account)
    {
        var lines = text.TrimStart('\uFEFF').ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        if (lines.Length is < 5 or > 3005 || !lines[0].StartsWith(":20:", StringComparison.Ordinal) ||
            lines[1] != ":25:" + account || !lines[2].StartsWith(":28C:", StringComparison.Ordinal) ||
            !lines[3].StartsWith(":60F:", StringComparison.Ordinal) || !lines[^1].StartsWith(":62F:", StringComparison.Ordinal))
            throw Invalid();
        var start = Balance().Match(lines[3]);
        var end = Balance().Match(lines[^1]);
        if (!start.Success || !end.Success || start.Groups[3].Value != end.Groups[3].Value) throw Invalid();
        var currency = start.Groups[3].Value;
        var opening = Money(start.Groups[1].Value, start.Groups[4].Value);
        var closing = Money(end.Groups[1].Value, end.Groups[4].Value);
        var rows = new List<StatementLine>();
        var ids = new HashSet<string>();
        var running = opening;
        foreach (var line in lines[4..^1])
        {
            var match = Movement().Match(line);
            var g = match.Groups;
            if (!match.Success || !ids.Add(g[6].Value) || g[6].Value == "NONREF") throw Invalid();
            var net = Money(g[2].Value, g[3].Value);
            running += net;
            rows.Add(new(1, Day(g[1].Value), currency, g[4].Value, g[5].Value, net, running, g[6].Value));
        }
        if (running != closing) throw new RuleViolation("statementBalance");
        return new(rows, [new(currency, opening, rows.Sum(r => Math.Max(0, r.Net)),
            rows.Sum(r => Math.Max(0, -r.Net)), closing)], 0, Day(start.Groups[2].Value), Day(end.Groups[2].Value));
    }
}
