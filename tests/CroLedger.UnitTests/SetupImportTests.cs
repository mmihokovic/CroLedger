using System.Text;
using System.Text.Json.Nodes;
using CroLedger.Application;
using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class SetupImportTests
{
    private static string Example => Encoding.UTF8.GetString(SetupImport.Example);

    [Theory]
    [InlineData("11000000004","11000000005","business.oib")]
    [InlineData("GB96DEMO00000000001234","GB00DEMO00000000001234","accounts[0].iban")]
    [InlineData("DEMOGB20","123","accounts[0].bic")]
    [InlineData("00-00-00","12","accounts[0].sortCode")]
    [InlineData("2026-01-01","2026-02-30","tax.from")]
    [InlineData("GBP","USD","accounts[0].currency")]
    [InlineData("outsideRegister","registered","tax")]
    public void FlagsInvalidValues(string original,string replacement,string path)
    {
        Assert.Contains(SetupImport.Check(Example.Replace(original,replacement),null).Errors,e=>e.Path==path);
    }

    [Fact]
    public void RejectsUnknownStructureAndAmbiguousAccountIdentity()
    {
        foreach (var json in new[] { Example.Replace("1.0\"", "2.0\""), Example.Replace("\"version\"", "\"version\":\"1.0\",\"version\""),
            Example.Replace("\"name\"", "\"command\""), Example.Replace("\"currency\": \"GBP\"", "\"currency\": 10"),
            new string('x',65537),"{\"format\":[]}", "[[[[[[{}]]]]]]" })
            Assert.Throws<RuleViolation>(()=>SetupImport.Check(json,null));
        var owner = SetupImport.Check(Example,null).Profile!;
        var banks = SetupImport.Check(Encoding.UTF8.GetString(SetupImport.BankExample),owner);
        Assert.Empty(banks.Errors);
        Assert.Equal(owner.GbpBank!.Iban,banks.Profile!.Iban);
        var data = JsonNode.Parse(Example)!;
        var accounts = data["accounts"]!.AsArray();
        var second = accounts[0]!.DeepClone().AsObject();
        accounts.Add(second);
        SetupCheck Check() => SetupImport.Check(data.ToJsonString(),null);
        Assert.Contains(Check().Errors,e=>e.Code=="setupDuplicate");
        second["currency"]="EUR";
        second["route"]="sepa";
        second.Remove("sortCode");
        second.Remove("accountNumber");
        var same = Check();
        Assert.Empty(same.Errors);
        Assert.Equal("GB96DEMO00000000001234",same.Profile!.Iban);
        Assert.Equal(same.Profile.Iban,same.Profile.GbpBank!.Iban);
        second["ownerOib"]="00000000000";
        Assert.Contains(Check().Errors,e=>e.Path=="accounts[1].ownerOib");
    }
}
