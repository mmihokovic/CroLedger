using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CroLedger.Domain;

namespace CroLedger.Api;

public sealed record HnbSuggestion(DateOnly Date, string GbpPerEuro, string EuroPerGbp, string Evidence);

public sealed class HnbRates(HttpClient client)
{
    private sealed record Quote([property: JsonPropertyName("datum_primjene")] DateOnly Date,
        [property: JsonPropertyName("valuta")] string Currency,
        [property: JsonPropertyName("srednji_tecaj")] string Rate);

    public async Task<HnbSuggestion> Suggest(DateOnly date, CancellationToken ct)
    {
        static RuleViolation Unavailable() => new("hnbUnavailable", 503);
        if (date.Year is < 2023 or > 2099) throw Unavailable();
        var url = FormattableString.Invariant($"https://api.hnb.hr/tecajn-eur/v3?datum-primjene={date:yyyy-MM-dd}&valuta=GBP");
        try
        {
            var json = await client.GetStringAsync(new Uri(url), ct);
            if (JsonSerializer.Deserialize<Quote[]>(json) is not [{ Currency: "GBP", Rate: { } text } row] ||
                row.Date != date || text.Contains('.') || !decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var quote) || quote is < 0.1m or > 10m) throw Unavailable();
            var inverse = decimal.Round(1m / quote, 8, MidpointRounding.AwayFromZero);
            return new(date, text, inverse.ToString("0.########", CultureInfo.InvariantCulture),
                $"HNB {url} · 1 EUR = {text} GBP");
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            throw Unavailable();
        }
    }
}
