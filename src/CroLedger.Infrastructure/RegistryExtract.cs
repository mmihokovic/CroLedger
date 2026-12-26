using System.Text;
using System.Text.RegularExpressions;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;

namespace CroLedger.Infrastructure;

public sealed record RegistryEntry(string Number, string Name, string Street, string Postal, string Place,
    string Status, string Activity, string Started);

public sealed partial class BusinessDirectory
{
    public async Task<bool> KnownPartner(string oib, Guid? excluding, CancellationToken ct)
    {
        if (await db.OpenItems.AnyAsync(i => i.PartnerIdentifier == oib || i.PartnerIdentifier == "HR" + oib, ct))
            return true;
        var rows = await db.Customers.AsNoTracking().Where(c => c.Id != excluding && c.SearchText.Contains(oib))
            .Select(c => c.DetailsJson).ToArrayAsync(ct);
        return rows.Select(FromJson<CustomerDetails>).Any(c => c.BillingCountry == "HR" &&
            (c.BusinessIdentifier == oib || c.BusinessIdentifier == "HR" + oib || c.VatIdentifier == "HR" + oib));
    }
}

public static class RegistryExtract
{
    private static RuleViolation Invalid() => new("registerExtractInvalid");

    public static string Text(byte[] bytes, CancellationToken ct)
    {
        if (bytes.Length is 0 or > 1_000_000 || !bytes.AsSpan().StartsWith("%PDF-"u8)) throw Invalid();
        try
        {
            using var pdf = PdfDocument.Open(bytes);
            if (pdf.IsEncrypted || pdf.NumberOfPages is < 1 or > 40) throw Invalid();
            var text = new StringBuilder();
            foreach (var page in pdf.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                if (page.Letters.Count > 25000) throw Invalid();
                foreach (var line in page.Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).OrderByDescending(l => l.Key))
                {
                    double? end = null;
                    foreach (var letter in line.OrderBy(l => l.StartBaseLine.X))
                    {
                        if (end != null && letter.StartBaseLine.X - end > 1.8) text.Append(' ');
                        text.Append(letter.Value);
                        end = letter.EndBaseLine.X;
                    }
                    text.AppendLine();
                    if (text.Length > 120000) throw Invalid();
                }
            }
            return text.ToString();
        }
        catch (Exception ex) when (ex is not (RuleViolation or OperationCanceledException or OutOfMemoryException))
        {
            throw Invalid();
        }
    }

    public static RegistryEntry? Trade(string text, string oib)
    {
        if (text.Length is 0 or > 120000 || !Validation.ValidOib(oib)) throw Invalid();
        var normalized = Regex.Replace(text.Normalize(), @"[^\S\n]+", " ", RegexOptions.None, TimeSpan.FromSeconds(1));
        var lines = normalized.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!normalized.Contains("obrtnog registra", StringComparison.OrdinalIgnoreCase)) throw Invalid();
        const RegexOptions flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
        string Read(string label, string pattern = ".+")
        {
            var regex = new Regex(@"(?:^|\s)(?:" + label + @")\s*[:|–—-]?\s*(?<v>" + pattern + ")", flags, TimeSpan.FromMilliseconds(250));
            foreach (var line in lines)
            {
                var match = regex.Match(line);
                if (match.Success) return match.Groups["v"].Value.Trim();
            }
            return "";
        }

        // Match only the owner/partners block. Never accept an OIB from a later employee or history section.
        var start = Array.FindIndex(lines, l => l.Contains("vlasnik", StringComparison.OrdinalIgnoreCase) ||
            l.Contains("ortaci", StringComparison.OrdinalIgnoreCase));
        if (start < 0) throw Invalid();
        var owners = string.Join(" ", lines.Skip(start).Take(20).TakeWhile(l =>
            !Regex.IsMatch(l, @"^(?:poslovođa|djelatnost|pretežita|izdvojeni|promjene|stručna)", flags)));
        var matches = Regex.Matches(owners, @"\bOIB\s*:?\s*([0-9]{11})\b", flags);
        if (matches.Count == 0) throw Invalid();
        if (!matches.Any(m => m.Groups[1].Value == oib)) return null;
        var number = Read("MBO", @"[0-9]{8}\b");
        var identifiers = Regex.Matches(normalized, @"\bMBO\s*[:|–—-]?\s*([0-9]{8})\b", flags);
        if (identifiers.Any(m => m.Groups[1].Value != number)) throw Invalid();
        var name = Read("Naziv obrta");
        if (number == "" || name.Length is 0 or > 150) throw Invalid();
        var street = Read(@"Ulica i kućni broj|Ulica i k\.br\.");
        var place = Read(@"Općina/grad\s*[-–]\s*Naselje|Naselje");
        if (place.Contains(" - ")) place = place.Split(" - ")[^1];
        if (place == "") place = Read("Ptt ured");
        return new(number, name, street, Read("Ptt broj|Poštanski broj", @"[0-9]{5}\b"), place,
            Read("Stanje obrta"), Read(@"Pretežita djelatnost(?:\s*\(NKD [0-9]{4}\))?"),
            Read(@"Datum početka (?:obav\.|obavljanja) obrta", @"[0-9.]+"));
    }
}
