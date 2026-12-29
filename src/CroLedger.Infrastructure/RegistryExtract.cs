using System.Text;
using System.Text.RegularExpressions;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;

namespace CroLedger.Infrastructure;

public sealed record RegistryEntry(string Number, string Name, string Street, string Postal, string Place,
    string Status, string Activity, string Started, bool Certificate = false);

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

    // Only the first-setup owner route accepts an obrtnica. Its serial number can
    // also contain eleven digits, so only the explicitly labelled owner ID counts.
    public static RegistryEntry? OwnerDocument(string text, string oib)
    {
        if (text.Length is 0 or > 120000 || !Validation.ValidOib(oib) || oib == "00000000000") throw Invalid();
        var lines = text.Normalize().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (!lines.Any(l => l.Equals("OBRTNICA", comparison))) return Trade(text, oib);

        int Unique(string label)
        {
            var index = Array.FindIndex(lines, l => l.StartsWith(label, comparison));
            if (index < 0 || lines.Skip(index + 1).Any(l => l.StartsWith(label, comparison))) throw Invalid();
            return index;
        }

        string Value(int index, string label) => lines[index][label.Length..].TrimStart(' ', ':', '\t');
        var title = Unique("OBRTNICA");
        var owner = Unique("Vlasnik obrta");
        var id = Unique("OIB vlasnika");
        var mbo = Unique("Matični broj obrta");
        var name = Unique("Tvrtka");
        var registered = Unique("Datum upisa u Obrtni registar");
        var started = Unique("Datum početka obavljanja obrta");
        if (!(title < owner && owner < id && id < mbo && mbo < name && name + 1 < registered &&
              registered < started && started + 1 < lines.Length) ||
            !lines[name].Equals("Tvrtka", comparison) || !lines[started].Equals("Datum početka obavljanja obrta", comparison) ||
            lines.Any(l => l.Contains("izvadak iz obrtnog registra", comparison))) throw Invalid();

        var identifier = Value(id, "OIB vlasnika");
        var number = Value(mbo, "Matični broj obrta");
        var business = string.Join(" ", lines[(name + 1)..registered]);
        var date = lines[started + 1];
        if (!Validation.ValidOib(identifier) || identifier == "00000000000" ||
            number.Length != 8 || !number.All(char.IsAsciiDigit) || business.Length is 0 or > 150 ||
            !DateOnly.TryParseExact(date, "d.M.yyyy.", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _)) throw Invalid();
        if (identifier != oib) return null;

        // Only split an unambiguous owner, town and street suffix. Never use the
        // owner's private address, infer a postal code or assert a current status.
        var parts = business.Split(',', StringSplitOptions.TrimEntries);
        var seat = parts.Length >= 4 && parts[^3].StartsWith("vl. ", comparison) &&
            parts[^2].Length > 0 && parts[^1].Length > 0;
        var activity = Array.FindIndex(lines, started + 2, l => l.Equals("Djelatnosti prema NKD 2025:", comparison));
        var end = activity < 0 ? -1 : Array.FindIndex(lines, activity + 1,
            l => l.Equals("Djelatnosti prema NKD 2007:", comparison));
        var activities = end > activity + 1 ? string.Join(" ", lines[(activity + 1)..end]) : "";
        return new(number, business, seat ? parts[^1] : "", "", seat ? parts[^2] : "", "",
            activities.Length <= 1500 ? activities : "", date, Certificate: true);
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
