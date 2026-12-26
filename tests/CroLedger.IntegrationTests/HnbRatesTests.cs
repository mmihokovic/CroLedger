using System.Net;
using CroLedger.Api;
using CroLedger.Domain;
using Xunit;

namespace CroLedger.IntegrationTests;

public sealed class HnbRatesTests
{
    private sealed class Reply(string? body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("https://api.hnb.hr/tecajn-eur/v3?datum-primjene=2026-01-11&valuta=GBP", request.RequestUri!.AbsoluteUri);
            if (body == null) throw new HttpRequestException();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    [Fact]
    public async Task OnlyUseExactApplicationDateAndNeverInventWeekendFallback()
    {
        const string data = """[{"datum_primjene":"2026-01-11","valuta":"GBP","srednji_tecaj":"0,800000"}]""";
        var day = new DateOnly(2026, 1, 11);
        async Task<HnbSuggestion> Fetch(string? body)
        {
            using var client = new HttpClient(new Reply(body));
            return await new HnbRates(client).Suggest(day, TestContext.Current.CancellationToken);
        }
        Assert.Equal("1.25", (await Fetch(data)).EuroPerGbp);
        foreach (var body in new[] { null, "[]", data.Replace("11", "09"), data.Replace("GBP", "USD"), data.Replace("0,8", "0,0") })
            Assert.Equal("hnbUnavailable", (await Assert.ThrowsAsync<RuleViolation>(() => Fetch(body))).Code);
    }
}
