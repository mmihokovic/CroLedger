using System.Net;
using System.Text;
using CroLedger.Api;
using CroLedger.Domain;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace CroLedger.IntegrationTests;

public sealed class TradeRegisterTests
{
    private const string Owner = "00000000010";
    private const string Other = "00000000028";
    private const string Active = """[71,3,"1.",12345678,"Example trade","U radu"]""";
    private const string Closed = """[83,4,"2.",12345679,"Old trade","Odjava"]""";
    private const string Rejected = "<title>Request Rejected</title>";
    private const string Form = """
        <form action="pretraga" method="post" id="naprednaPretraga">
          <input type="hidden" name="napredna" value="1">
          <input type="text" name="vlasnikOib">
          <input type="checkbox" name="status" value="open" checked>
          <input type="checkbox" name="status" value="closed" checked>
          <input type="checkbox" name="other" value="x">
          <input type="hidden" name="trazi" value="1">
          <input type="submit" name="trazi" value="Search">
        </form>
        """;
    private const string Detail = """
        <div class="detaljiParagraph"><div>Vlasnik</div>
          <table><tr><td>OIB:</td><td>00000000010</td></tr></table></div>
        <div class="detaljiParagraph"><div>Obrt - sjedište</div>
          <table>
            <tr><td>Naziv obrta:</td><td>Example trade</td></tr>
            <tr><td>Stanje obrta:</td><td>U radu</td><td>Broj reg. uloška:</td><td>45678</td></tr>
            <tr><td>MBO:</td><td>12345678</td></tr>
            <tr><td>Početak obrta:</td><td>02.03.2025.</td><td>Prestanak obrta:</td><td></td></tr>
            <tr><td>Ulica:</td><td>Test 1</td></tr><tr><td>Naselje:</td><td>Zagreb</td></tr>
          </table></div>
        <div class="detaljiParagraph"><span>Djelatnosti sjedišta</span>
          <table>
            <tr><td>Prema NKD 2025:</td></tr>
            <tr><td>Djelatnost:</td><td>62.10.9 - Test</td></tr>
            <tr><td>OIB:</td><td>00000000028</td></tr>
            <tr><td>Djelatnost:</td><td>95.10.0.01 - Testing (pretežita djelatnost)</td></tr>
            <tr><td>Prema NKD 2007:</td></tr>
            <tr><td>Djelatnost:</td><td>74.10 - Legacy</td></tr>
          </table></div>
        """;

    internal sealed class Portal : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string Landing { get; set; } = Form;
        public string Hidden { get; set; } = """<input name="searchParam" type="hidden" value="opaque&amp;new">""";
        public string Rows { get; set; } = Table(2, Closed + "," + Active);
        public string Record { get; set; } = Detail;
        public HttpStatusCode Code { get; set; } = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            var uri = request.RequestUri!;
            Assert.Equal("https://pretrazivac-obrta.gov.hr",uri.GetLeftPart(UriPartial.Authority));
            Assert.DoesNotContain(Owner,uri.Query);
            var path = uri.PathAndQuery;
            if (path == "/pretraga.htm")
            {
                Assert.False(request.Headers.Contains("Cookie"));
                var first = new HttpResponseMessage(Code) { Content = new StringContent(Landing) };
                first.Headers.Add("Set-Cookie","search=synthetic; Path=/; Secure");
                return first;
            }
            Assert.Equal("search=synthetic",Assert.Single(request.Headers.GetValues("Cookie")));
            if (request.Method == HttpMethod.Post)
            {
                var body = await request.Content!.ReadAsStringAsync(ct);
                if (path == "/pretraga")
                {
                    Assert.Contains("vlasnikOib=" + Owner,body);
                    Assert.Contains("status=open&status=closed",body);
                    Assert.DoesNotContain("other=",body);
                }
                else
                {
                    Assert.Contains("searchParam=opaque%26new",body);
                    Assert.DoesNotContain(Owner,body);
                }
            }
            var content = path switch
            {
                "/pretraga" => Hidden,
                "/pretraga?izvrsiDohvat" => Rows,
                "/detalji.htm?id=71" => Record,
                "/detalji.htm?id=83" => Record.Replace("Example trade","Old trade").Replace("12345678","12345679")
                    .Replace("U radu","Odjava").Replace("Prestanak obrta:</td><td></td>","Prestanak obrta:</td><td>12.04.2025</td>"),
                _ => throw new Exception("Unexpected destination")
            };
            return new HttpResponseMessage(Code) {Content = new StringContent(content,Encoding.UTF8)};
        }
    }

    private static string Table(int count, string data) =>
        $$"""{"iTotalDisplayRecords":{{count}},"iTotalRecords":{{count}},"aaData":[{{data}}]}""";

    private static TradeRegister Register(HttpClient client, TradeSearchCache cache, bool enabled=true, bool demo=false) =>
        new(client,cache,new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            {["CroLedger:TradeRegister:Enabled"]=enabled.ToString()}).Build(),new(demo));

    [Fact]
    public async Task ValidateAndIsolateEachLookup()
    {
        var ct=TestContext.Current.CancellationToken;
        var portal=new Portal();
        using var client=new HttpClient(portal);
        using var cache=new TradeSearchCache();
        var register=Register(client,cache);
        await Assert.ThrowsAsync<RuleViolation>(()=>Register(client,cache,false).Search(new(Owner),ct));
        await Assert.ThrowsAsync<RuleViolation>(()=>Register(client,cache,true,true).Search(new(Owner),ct));
        await Assert.ThrowsAsync<RuleViolation>(()=>register.Search(new("00000000011"),ct));
        Assert.Equal(0,portal.Calls);
        var results=await register.Search(new(Owner),ct);
        Assert.Equal(2,results.Matches.Length);
        Assert.Equal("U radu",results.Matches[0].Status);
        var selection=new TradeSelection(Owner,results.Search!.Value,"12345678");
        await Assert.ThrowsAsync<RuleViolation>(()=>register.Select(selection with { Oib=Other },ct));
        await Assert.ThrowsAsync<RuleViolation>(()=>register.Select(selection with { Mbo="99999999" },ct));
        await Assert.ThrowsAsync<RuleViolation>(()=>register.Select(selection with { Search=Guid.Empty },ct));
        Assert.Equal(3,portal.Calls);
        var trade=await register.Select(selection,ct);
        Assert.Equal("2025-03-02",trade.Start);
        Assert.Equal("Zagreb",trade.Town);
        Assert.Equal("Test 1",trade.Street);
        Assert.Equal(2,trade.Activities.Length);
        Assert.Equal("95.10.0.01",Assert.Single(trade.Activities,a=>a.Primary).Code);
        var closed=await register.Select(selection with { Mbo="12345679" },ct);
        Assert.Equal("Odjava",closed.Status);
        Assert.Equal("2025-04-12",closed.End);
        portal.Rows=Table(0,"");
        var empty=await register.Search(new(Owner),ct);
        Assert.Empty(empty.Matches);
        Assert.Null(empty.Search);
    }

    [Fact]
    public async Task RejectIncompleteAndUnrelatedData()
    {
        var ct=TestContext.Current.CancellationToken;
        var portal=new Portal {Landing=Rejected};
        using var client=new HttpClient(portal);
        using var cache=new TradeSearchCache();
        var register=Register(client,cache);
        async Task Fails(int status=503) => Assert.Equal(status,
            (await Assert.ThrowsAsync<RuleViolation>(()=>register.Search(new(Owner),ct))).Status);
        await Fails();
        Assert.Equal(1,portal.Calls);
        portal.Code=HttpStatusCode.TooManyRequests;
        await Fails(429);
        portal.Code=HttpStatusCode.OK;
        portal.Landing=Form.Replace("action=\"pretraga\"","action=\"https://test.invalid/\"");
        await Fails();
        Assert.Equal(3,portal.Calls);
        portal.Landing=Form;
        foreach(var data in new[]{Rejected,"{}",Table(2,Active),Table(2,Active+","+Active),
            Table(1,Active).Replace("iTotalRecords\":1","iTotalRecords\":2")})
        {
            portal.Rows=data;
            await Fails();
        }
        portal.Rows=Table(1,Active);
        var results=await register.Search(new(Owner),ct);
        Assert.Single(results.Matches);
        foreach (var html in new[]{Rejected,Detail.Replace(Owner,Other),Detail.Replace("12345678","12345679"),
            Detail.Replace("Example trade","Other"),Detail.Replace("U radu","Odjava"),Detail.Replace("02.03","31.02")})
        {
            portal.Record=html;
            await Assert.ThrowsAsync<RuleViolation>(()=>register.Select(new(Owner,results.Search!.Value,"12345678"),ct));
        }
    }
}
