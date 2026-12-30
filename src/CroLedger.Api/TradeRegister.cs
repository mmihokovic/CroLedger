using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;
using Microsoft.Extensions.Caching.Memory;

namespace CroLedger.Api;

public sealed record TradeSearchRequest(string Oib);
public sealed record TradeSelection(string Oib, Guid Search, string Mbo);
public sealed record TradeMatch(string Mbo, string Name, string Status);
public sealed record TradeResults(Guid? Search, TradeMatch[] Matches);
public sealed record TradeActivity(string Code, string Name, bool Primary);
public sealed record TradeDetails(string Mbo, string Name, string Status, string Street, string Town,
    string Municipality, string County, string Start, string End, TradeActivity[] Activities);

internal sealed record TradeRow(long Id, TradeMatch Trade);
internal sealed record TradeSession(string Owner, CookieContainer Cookies, TradeRow[] Rows);

// One installation, administrator-only first setup. Never accept a portal ID or URL from a browser.
public sealed class TradeSearchCache : IDisposable
{
    private readonly MemoryCache searches = new(new MemoryCacheOptions { SizeLimit = 20 });
    internal Guid Add(TradeSession session)
    {
        var key = Guid.NewGuid();
        searches.Set(key, session, new MemoryCacheEntryOptions()
            .SetAbsoluteExpiration(TimeSpan.FromMinutes(2)).SetSize(1));
        return key;
    }

    internal TradeSession Find(TradeSelection input)
    {
        if (!searches.TryGetValue<TradeSession>(input.Search, out var session) || session?.Owner != input.Oib)
            throw new RuleViolation("tradeSearchExpired", 409);
        return session!;
    }

    public void Dispose() => searches.Dispose();
}

// Optional, user-initiated access to the Ministry form. No browser cookies or cross-origin navigation.
public sealed class TradeRegister(HttpClient client, TradeSearchCache cache,
    IConfiguration config, InstallationMode mode)
{
    private static readonly Uri Site = new("https://pretrazivac-obrta.gov.hr/");
    public bool Enabled => !mode.IsDemo && config.GetValue<bool>("CroLedger:TradeRegister:Enabled");

    public Task<TradeResults> Search(TradeSearchRequest input, CancellationToken ct) =>
        Run(input.Oib, async token =>
        {
            var cookies = new CookieContainer(16);
            var form = await Read("pretraga.htm", cookies, null, token);
            var query = TradePage.Advanced(form, input.Oib);
            var page = await Read("pretraga", cookies, query, token);
            var parameters = TradePage.Table(page);
            var json = await Read("pretraga?izvrsiDohvat", cookies, parameters, token);
            var rows = TradePage.Results(json);
            return new TradeResults(rows.Length == 0 ? null : cache.Add(new(input.Oib, cookies, rows)),
                rows.Select(r => r.Trade).ToArray());
        }, ct);

    public Task<TradeDetails> Select(TradeSelection input, CancellationToken ct) =>
        Run(input.Oib, async token =>
        {
            var session = cache.Find(input);
            var row = session.Rows.SingleOrDefault(r => r.Trade.Mbo == input.Mbo)
                ?? throw new RuleViolation("tradeSearchExpired", 409);
            var html = await Read("detalji.htm?id=" + row.Id.ToString(CultureInfo.InvariantCulture),
                session.Cookies, null, token);
            return TradePage.Detail(html, input.Oib, row.Trade);
        }, ct);

    private async Task<T> Run<T>(string oib, Func<CancellationToken,Task<T>> action, CancellationToken ct)
    {
        if (!Enabled) throw new RuleViolation("registerNotConfigured", 503);
        if (!Validation.ValidOib(oib) || oib == "00000000000") throw new RuleViolation("oib");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        try { return await action(limit.Token); }
        catch (RuleViolation) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException
            or JsonException or InvalidOperationException or FormatException or ArgumentException or RegexMatchTimeoutException)
        {
            throw new RuleViolation("registerUnavailable", 503);
        }
    }

    private async Task<string> Read(string path, CookieContainer cookies,
        List<KeyValuePair<string,string>>? fields, CancellationToken ct)
    {
        var target = new Uri(Site, path);
        using var request = new HttpRequestMessage(fields == null ? HttpMethod.Get : HttpMethod.Post, target);
        if (fields != null) request.Content = new FormUrlEncodedContent(fields);
        var cookie = cookies.GetCookieHeader(target);
        if (cookie.Length > 0) request.Headers.Add("Cookie", cookie);
        using var response = await client.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new RuleViolation("rateLimited", 429);
        if (response.StatusCode != HttpStatusCode.OK) throw new RuleViolation("registerUnavailable", 503);
        if (response.Headers.TryGetValues("Set-Cookie", out var headers))
            foreach (var header in headers) cookies.SetCookies(target, header);
        return await response.Content.ReadAsStringAsync(ct);
    }
}

internal static partial class TradePage
{
    private static void Check(bool ok)
    {
        if (!ok) throw new RuleViolation("registerUnavailable", 503);
    }

    private static IDocument Parse(string html)
    {
        // The standalone HTML parser never loads scripts, images or external resources.
        Check(html.Length is > 0 and <= 1_000_000);
        var document = new HtmlParser().ParseDocument(html);
        if (document.Title?.Contains("Request Rejected", StringComparison.OrdinalIgnoreCase) == true)
        {
            document.Dispose();
            throw new RuleViolation("registerUnavailable", 503);
        }
        return document;
    }

    internal static List<KeyValuePair<string,string>> Advanced(string html, string oib)
    {
        using var doc = Parse(html);
        var form = doc.QuerySelectorAll("form#naprednaPretraga").SingleOrDefault();
        Check(form?.GetAttribute("method")?.ToLowerInvariant() == "post" &&
            form.GetAttribute("action") is "pretraga" or "/pretraga");
        List<KeyValuePair<string,string>> fields = [];
        foreach (var control in form!.QuerySelectorAll("input[name],select[name],textarea[name],button[name]"))
        {
            if (control.HasAttribute("disabled")) continue;
            Check(control.LocalName == "input" || control.GetAttribute("name") != "vlasnikOib");
            var name = control.GetAttribute("name")!;
            var type = control.GetAttribute("type")?.ToLowerInvariant();
            if (type is "file" or "password") throw new RuleViolation("registerUnavailable", 503);
            if (type is "reset" or "button" || type == "submit" && name != "trazi") continue;
            if (type is "checkbox" or "radio" && !control.HasAttribute("checked")) continue;
            if (control.LocalName == "select")
            {
                var options = control.QuerySelectorAll("option:not([disabled])");
                var selected = options.Where(o => o.HasAttribute("selected")).ToArray();
                if (selected.Length == 0 && !control.HasAttribute("multiple") && options.Length > 0)
                    selected = [options[0]];
                foreach (var option in selected)
                    fields.Add(new(name, option.GetAttribute("value") ?? option.TextContent.Trim()));
                continue;
            }
            var value = control.GetAttribute("value") ?? (type is "checkbox" or "radio" ? "on" : "");
            if (name == "vlasnikOib")
            {
                Check(type == "text" && value.Length == 0);
                value = oib;
            }
            fields.Add(new(name, value));
        }
        Check(fields.Count <= 150 && fields.Single(f => f.Key == "vlasnikOib").Value == oib &&
            fields.Single(f => f.Key == "napredna").Value == "1");
        return fields;
    }

    internal static List<KeyValuePair<string,string>> Table(string html)
    {
        using var doc = Parse(html);
        var value = doc.QuerySelectorAll("input[type=hidden][name=searchParam]").SingleOrDefault()?.GetAttribute("value");
        Check(!string.IsNullOrWhiteSpace(value) && value.Length <= 16384);
        return [new("searchParam",value!), new("sEcho","1"), new("iColumns","6"),
            new("iDisplayStart","0"), new("iDisplayLength","10"),
            new("sortKolona","3"), new("sortSmjer","asc")];
    }

    internal static TradeRow[] Results(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement;
        if (!data.TryGetProperty("aaData", out var rows) ||
            !data.TryGetProperty("iTotalDisplayRecords", out var shown) ||
            !data.TryGetProperty("iTotalRecords", out var total)) throw new RuleViolation("registerUnavailable", 503);
        Check(rows.GetArrayLength() <= 10 && rows.GetArrayLength() == shown.GetInt32() &&
            total.GetInt32() == rows.GetArrayLength());
        List<TradeRow> matches = [];
        foreach (var row in rows.EnumerateArray())
        {
            Check(row.GetArrayLength() == 6);
            var id = row[0].GetInt64();
            var mbo = row[3].ToString();
            var name = row[4].GetString()?.Trim() ?? "";
            var status = row[5].GetString()?.Trim() ?? "";
            Check(id > 0 && mbo.Length == 8 && mbo.All(char.IsAsciiDigit) &&
                name.Length is > 0 and <= 150 && status.Length is > 0 and <= 60 &&
                matches.All(m => m.Id != id && m.Trade.Mbo != mbo));
            matches.Add(new(id, new(mbo, name, status)));
        }
        return matches.OrderByDescending(row => row.Trade.Status == "U radu").ToArray();
    }

    [GeneratedRegex(@"\s+", RegexOptions.NonBacktracking)]
    private static partial Regex Spaces();

    private static string Text(IElement element) => Spaces().Replace(element.TextContent, " ").Trim();

    private static IEnumerable<(string Label, string Value)> Section(IDocument doc, string title)
    {
        var section = doc.QuerySelectorAll(".detaljiParagraph")
            .Single(s => s.Children.Any(t => Text(t) == title));
        foreach (var row in section.QuerySelectorAll("tr"))
        {
            var cells = row.Children;
            for (var i = 0; i < cells.Length; i += 2)
                yield return (Text(cells[i]), i+1 < cells.Length ? Text(cells[i+1]) : "");
        }
    }

    private static string Date(string text)
    {
        if (text is "" or "-") return "";
        return DateOnly.ParseExact(text.TrimEnd('.'), "d.M.yyyy", CultureInfo.InvariantCulture)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"^([0-9]{2}(?:\.[0-9]+)+)\s*[-–]\s*(.+)$", RegexOptions.NonBacktracking)]
    private static partial Regex Activity();

    internal static TradeDetails Detail(string html, string oib, TradeMatch expected)
    {
        using var doc = Parse(html);
        Check(Section(doc, "Vlasnik").Single(pair => pair.Label == "OIB:").Value == oib);
        var seat = Section(doc, "Obrt - sjedište").ToArray();
        string Field(string label) => seat.SingleOrDefault(p => p.Label == label).Value ?? "";
        Check(Field("MBO:") == expected.Mbo && Field("Naziv obrta:") == expected.Name &&
            Field("Stanje obrta:") == expected.Status);
        var start = Date(Field("Početak obrta:"));
        var end = Date(Field("Prestanak obrta:"));
        var street = Field("Ulica:");
        var town = Field("Naselje:");
        Check(street.Length > 0 && town.Length > 0 && street.Length + town.Length <= 248 &&
            (end.Length == 0 || string.CompareOrdinal(start, end) <= 0));

        List<TradeActivity> activities = [];
        var current = false;
        const string marker = "(pretežita djelatnost)";
        foreach (var (label, value) in Section(doc, "Djelatnosti sjedišta"))
        {
            if (label.StartsWith("Prema NKD", StringComparison.Ordinal)) current = label == "Prema NKD 2025:";
            if (!current || label != "Djelatnost:") continue;
            var match = Activity().Match(value);
            var code = match.Groups[1].Value;
            var name = match.Groups[2].Value;
            var primary = name.EndsWith(marker, StringComparison.OrdinalIgnoreCase);
            if (primary) name = name[..^marker.Length].TrimEnd();
            Check(match.Success && name.Length is > 0 and <= 512 && activities.Count < 256 &&
                activities.All(a => a.Code != code && (!a.Primary || !primary)));
            activities.Add(new(code, name, primary));
        }
        Check(activities.Count > 0);
        return new(expected.Mbo, expected.Name, expected.Status, street, town, Field("Općina / grad:"),
            Field("Županija:"), start, end, activities.ToArray());
    }
}
