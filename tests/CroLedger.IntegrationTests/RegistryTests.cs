using System.Net;
using CroLedger.Api;
using CroLedger.Domain;
using CroLedger.Infrastructure;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace CroLedger.IntegrationTests;

public sealed class RegistryTests
{
    private const string Oib = "00000000010";
    internal const string Extract = """
        IZVADAK IZ OBRTNOG REGISTRA
        MBO 12345678 Br. obrtnice 001
        Stanje obrta U radu
        Naziv obrta Test obrt
        Datum početka obav. obrta 01.01.2026.
        Sjedište obrta
        Ptt broj 10000
        Ptt ured Zagreb
        Općina/grad - Naselje ZAGREB - ZAGREB
        Ulica i kućni broj Primjer 1
        Vlasnik / ortaci
        Osoba Test (OIB: 00000000010)
        Pretežita djelatnost (NKD 2025) 62.10
        Poslovođa (OIB: 11000000004)
        """;
    internal const string Certificate = """
        OBRTNICA
        11000000004
        Vlasnik obrta
        Primjer Vlasnik
        Privatna ulica 9
        OIB vlasnika 00000000010
        Matični broj obrta 12345678
        Tvrtka
        Studio, obrt za usluge,
        vl. Primjer Vlasnik, Zagreb, Radna 1
        Datum upisa u Obrtni registar
        10.02.2025.
        Datum početka obavljanja obrta
        17.02.2025.
        Djelatnosti prema NKD 2025:
        62.10 - Programiranje
        62.20 - Savjetovanje
        Djelatnosti prema NKD 2007:
        62.01
        """;

    [Fact]
    public void CertificateUsesLabelledOwnerAndBusinessSeatOnly()
    {
        var entry = Assert.IsType<RegistryEntry>(RegistryExtract.OwnerDocument(Certificate, Oib));
        Assert.True(entry.Certificate);
        Assert.Equal("12345678", entry.Number);
        Assert.Equal("Studio, obrt za usluge, vl. Primjer Vlasnik, Zagreb, Radna 1", entry.Name);
        Assert.Equal("Radna 1", entry.Street);
        Assert.Equal("Zagreb", entry.Place);
        Assert.Empty(entry.Postal);
        Assert.Empty(entry.Status);
        Assert.Equal("17.02.2025.", entry.Started);
        Assert.Equal("62.10 - Programiranje 62.20 - Savjetovanje", entry.Activity);
        Assert.Null(RegistryExtract.OwnerDocument(Certificate, "11000000004"));
        Assert.Throws<RuleViolation>(() => RegistryExtract.Trade(Certificate, Oib));
        var unclear = RegistryExtract.OwnerDocument(Certificate.Replace("vl.", "owner"), Oib);
        Assert.Empty(unclear!.Street);
        Assert.Empty(unclear.Place);
        foreach (var invalid in new[] { Certificate + "\nOIB vlasnika 11000000004",
            Certificate + "\nMatični broj obrta 12345679", Certificate.Replace("OIB vlasnika", "OIB"),
            Certificate.Replace("17.02.2025.", "31.02.2025."), Certificate + "\n" + Extract })
            Assert.Throws<RuleViolation>(() => RegistryExtract.OwnerDocument(invalid, Oib));
    }

    private const string Company = """
        {"oib":10,"mbs":1234567,"tvrtka":{"ime":"Synthetic d.o.o."},"sjediste":{"ulica":"Test","kucni_broj":3,
        "kucni_podbroj":"A","postanski_broj":10000,"naziv_naselja":"Zagreb"},"datum_osnivanja":"2025-01-01T10:00:00"}
        """;

    private sealed class Reply(string json) : HttpMessageHandler
    {
        public int Count { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Count++;
            Assert.Equal("sudreg-data.gov.hr", request.RequestUri!.Host);
            Assert.Equal("https", request.RequestUri.Scheme);
            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal("/api/oauth/token", request.RequestUri.AbsolutePath);
                Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent("""{"access_token":"synthetic"}""") });
            }
            Assert.Equal("/api/javni/detalji_subjekta", request.RequestUri.AbsolutePath);
            Assert.Contains("tip_identifikatora=oib&identifikator=" + Oib, request.RequestUri.Query);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }

    private static IConfiguration Settings() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["CroLedger:Sudreg:ClientId"] = "mock", ["CroLedger:Sudreg:ClientSecret"] = "mock"
    }).Build();

    [Fact]
    public async Task IsolateSourcesAndValidateBeforeCalling()
    {
        var ct = TestContext.Current.CancellationToken;
        var reply = new Reply(Company);
        using var client = new HttpClient(reply);
        var registry = new RegistryLookup(client, Settings(), new(false));
        var entry = Assert.Single(await registry.Find(new(Oib, "trade", Text: Extract), ct));
        Assert.Equal("12345678", entry.Number);
        Assert.Equal("Test obrt", entry.Name);
        Assert.Equal("Primjer 1", entry.Street);
        Assert.Equal("10000", entry.Postal);
        Assert.Equal("ZAGREB", entry.Place);
        Assert.Equal("62.10", entry.Activity);
        Assert.Equal("01.01.2026.", entry.Started);
        await Assert.ThrowsAsync<RuleViolation>(() => registry.Find(new(Oib, "trade", Text: Extract + "\nMBO 87654321"), ct));
        Assert.Empty(await registry.Find(new("11000000004", "trade", Text: Extract), ct));
        await Assert.ThrowsAsync<RuleViolation>(() => registry.Find(new("00000000000", "court"), ct));
        await Assert.ThrowsAsync<RuleViolation>(() => registry.Find(new("00000000011", "court"), ct));
        await Assert.ThrowsAsync<RuleViolation>(() => registry.Find(new(Oib, "court", Text: Extract), ct));
        await Assert.ThrowsAsync<RuleViolation>(() => registry.Find(new(Oib, "trade", Files: [[1,2,3]]), ct));
        var demo = new RegistryLookup(client, Settings(), new(true));
        await Assert.ThrowsAsync<RuleViolation>(() => demo.Find(new(Oib, "court"), ct));
        var disabled = new RegistryLookup(client, new ConfigurationBuilder().Build(), new(false));
        await Assert.ThrowsAsync<RuleViolation>(() => disabled.Find(new(Oib, "court"), ct));
        Assert.Equal(0, reply.Count);
        var company = Assert.Single(await registry.Find(new(Oib, "court"), ct));
        Assert.Equal(2, reply.Count);
        Assert.Equal("001234567", company.Number);
        Assert.Equal("Synthetic d.o.o.", company.Name);
        Assert.Equal("Test 3A", company.Street);
        Assert.Equal("Zagreb", company.Place);
    }

    [Fact]
    public async Task RejectUnrelatedCompanyAndAcceptEmptyResults()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = new HttpClient(new Reply(Company.Replace("\"oib\":10", "\"oib\":11")));
        var registry = new RegistryLookup(client, Settings(), new(false));
        var error = await Assert.ThrowsAsync<RuleViolation>(() => registry.Find(new(Oib, "court"), ct));
        Assert.Equal("registerUnavailable", error.Code);
        using var empty = new HttpClient(new Reply("{}"));
        Assert.Empty(await new RegistryLookup(empty, Settings(), new(false)).Find(new(Oib, "court"), ct));
    }
}
