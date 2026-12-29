using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;

namespace CroLedger.Api;

public sealed record OwnerRequest(string? Oib, byte[][]? Files = null, string? Text = null);
public sealed record RegistryRequest(string Oib, string Register, Guid? Excluding = null,
    byte[][]? Files = null, string? Text = null);
public sealed record RegistryPreview(RegistryEntry[] Entries, bool Duplicate);

public sealed class RegistryLookup(HttpClient client, IConfiguration config, InstallationMode mode)
{
    // A private, bounded snapshot only. Never send an owner's OIB to the company register.
    public async Task<RegistryEntry[]> Owner(OwnerRequest request, CancellationToken ct)
    {
        var oib = request.Oib;
        if (oib is null || !Validation.ValidOib(oib) || oib == "00000000000") throw new RuleViolation("oib");
        if (mode.IsDemo) throw new RuleViolation("ownerUnavailable", 503);
        if (request.Files is not null || request.Text is not null)
            return Documents(request.Files, request.Text, ct).Select(t => RegistryExtract.OwnerDocument(t, oib))
                .OfType<RegistryEntry>().Distinct().OrderBy(e => e.Number).ToArray();
        var state = config["CroLedger:StatePath"] ?? ".local/state";
        var folder = new DirectoryInfo(Path.Combine(state, "trade-register"));
        try
        {
            if (!folder.Exists || folder.LinkTarget != null) throw new RuleViolation("ownerUnavailable", 503);
            var files = folder.EnumerateFiles()
                .Where(f => f.Extension.ToLowerInvariant() is ".txt" or ".pdf").Take(7).ToArray();
            if (files.Length is 0 or > 6 || files.Any(f => f.LinkTarget != null) || files.Sum(f => f.Length) > 1_000_000)
                throw new RuleViolation("ownerUnavailable", 503);
            var entries = new List<RegistryEntry>();
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                var bytes = await File.ReadAllBytesAsync(file.FullName, ct);
                var text = file.Extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                    ? RegistryExtract.Text(bytes, ct) : new UTF8Encoding(false, true).GetString(bytes);
                if (RegistryExtract.OwnerDocument(text, oib) is { } entry) entries.Add(entry);
            }
            return entries.Distinct().OrderBy(e => e.Number).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException or RuleViolation)
        {
            throw new RuleViolation("ownerUnavailable", 503);
        }
    }

    private static string[] Documents(byte[][]? input, string? text, CancellationToken ct)
    {
        var files = input ?? [];
        if (files.Length > 6 || files.Any(f => f == null) || files.Sum(f => f.Length) > 1_000_000 ||
            files.Length > 0 && text != null) throw new RuleViolation("registerExtractInvalid");
        string[] texts = text != null ? [text] : files.Select(f => RegistryExtract.Text(f, ct)).ToArray();
        if (texts.Length == 0) throw new RuleViolation("registerExtractInvalid");
        return texts;
    }

    public async Task<RegistryEntry[]> Find(RegistryRequest request, CancellationToken ct)
    {
        if (!Validation.ValidOib(request.Oib) || request.Oib == "00000000000") throw new RuleViolation("oib");
        if (request.Register == "trade")
        {
            var texts = Documents(request.Files, request.Text, ct);
            return texts.Select(t => RegistryExtract.Trade(t, request.Oib)).OfType<RegistryEntry>()
                .DistinctBy(r => r.Number).ToArray();
        }
        if (request.Register != "court" || request.Files != null || request.Text != null)
            throw new RuleViolation("invalidRequest");
        var id = config["CroLedger:Sudreg:ClientId"];
        var secret = config["CroLedger:Sudreg:ClientSecret"];
        if (mode.IsDemo || string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(secret))
            throw new RuleViolation("registerNotConfigured", 503);
        try
        {
            using var auth = new HttpRequestMessage(HttpMethod.Post, "https://sudreg-data.gov.hr/api/oauth/token");
            auth.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(id + ":" + secret)));
            auth.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials" });
            using var response = await client.SendAsync(auth, ct);
            response.EnsureSuccessStatusCode();
            using var credentials = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            var token = Field(credentials.RootElement, "access_token");
            if (token.Length == 0) throw new JsonException();
            using var lookup = new HttpRequestMessage(HttpMethod.Get,
                "https://sudreg-data.gov.hr/api/javni/detalji_subjekta?tip_identifikatora=oib&identifikator=" +
                request.Oib + "&no_data_error=0&expand_relations=false&only_active=true");
            lookup.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            lookup.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var result = await client.SendAsync(lookup, ct);
            result.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await result.Content.ReadAsByteArrayAsync(ct));
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Null || root.ValueKind == JsonValueKind.Object && !root.EnumerateObject().Any()) return [];
            var oib = Identifier(root, "potpuni_oib", "oib", 11);
            if (oib != request.Oib) throw new JsonException();
            var mbs = Identifier(root, "potpuni_mbs", "mbs", 9);
            var name = Field(root.GetProperty("tvrtka"), "ime");
            if (name.Length is 0 or > 150) throw new JsonException();
            var seat = root.GetProperty("sjediste");
            var street = (Field(seat, "ulica") + " " + Field(seat, "kucni_broj") + Field(seat, "kucni_podbroj")).Trim();
            var place = Field(seat, "naziv_naselja");
            if (place == "") place = Field(seat, "naselje_van_sifrarnika");
            return [new(mbs, name, street, Field(seat, "postanski_broj"), place, Field(root, "status"),
                Field(root, "glavna_djelatnost"), Field(root, "datum_osnivanja").Split('T')[0])];
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or JsonException or
            InvalidOperationException or KeyNotFoundException or FormatException or OperationCanceledException)
        {
            throw new RuleViolation("registerUnavailable", 503);
        }
    }

    private static string Field(JsonElement root, string key) =>
        root.TryGetProperty(key, out var value) && value.ValueKind is JsonValueKind.Number or JsonValueKind.String
            ? value.ToString().Trim() : "";

    private static string Identifier(JsonElement root, string key, string numeric, int length)
    {
        var value = Field(root, key);
        var digits = Field(root, numeric);
        if (value.Length == 0 && digits.Length > 0) value = digits.PadLeft(length, '0');
        if (value.Length != length || !value.All(char.IsAsciiDigit) || digits.Length > 0 && digits.PadLeft(length, '0') != value)
            throw new JsonException();
        return value;
    }
}
