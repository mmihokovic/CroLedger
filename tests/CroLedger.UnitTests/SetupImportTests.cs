using System.Text;
using System.Text.Json.Nodes;
using CroLedger.Application;
using CroLedger.Domain;
using Xunit;

namespace CroLedger.UnitTests;

public sealed class SetupImportTests
{
    private static string Example => Encoding.UTF8.GetString(SetupImport.Example);

    [Fact]
    public void LatestActivePeriodDefaultsToOpenOnlyWhenBothChoicesAreAbsent()
    {
        var doc = JsonNode.Parse(Example)!;
        var tax = doc["tax"]!;
        SetupCheck Check() => SetupImport.Check(doc.ToJsonString(), null);
        Assert.Equal(new DateOnly(2026,12,31), Check().Tax!.Periods.Single().To);
        tax.AsObject().Remove("to");
        var current = Check();
        Assert.Equal(DateOnly.MaxValue, current.Tax!.Periods.Single().To);
        Assert.Equal("yes", current.Data["tax"]!["ongoing"]!.ToString());
        Assert.Null(current.Data["tax"]!["to"]);
        tax["ongoing"] = "no";
        Assert.Contains(Check().Errors, e => e.Path == "tax.to" && e.Code == "clifRequired");
        tax["to"] = "9999-12-31";
        Assert.Contains(Check().Errors, e => e.Code == "setupRealDate");
        tax["to"] = "2026-07-01";
        tax["ongoing"] = "yes";
        Assert.Contains(Check().Errors, e => e.Code == "setupEndConflict");
        Assert.Equal("2026-07-01", Check().Data["tax"]!["to"]!.ToString());
        tax["to"] = null;
        tax["state"] = "closed";
        tax["insurance"] = "none";
        Assert.Contains(Check().Errors, e => e.Code == "setupClosedPeriod");
        tax["ongoing"] = null;
        Assert.Contains(Check().Errors, e => e.Path == "tax.to" && e.Code == "clifRequired");
    }

    [Fact]
    public void EarlierOpenPeriodExplainsInsuranceChangeWithoutRewritingHistory()
    {
        var doc = JsonNode.Parse(Example)!;
        var latest = doc["tax"]!;
        latest["from"] = "2026-07-01";
        latest["ongoing"] = "yes";
        latest["to"] = null;
        var earlier = latest.DeepClone();
        earlier["from"] = "2025-01-01";
        earlier["insurance"] = "otherActivity";
        doc["history"] = new JsonArray(earlier);
        SetupCheck Check() => SetupImport.Check(doc.ToJsonString(), null);
        var invalid = Check();
        var issue = Assert.Single(invalid.Errors);
        Assert.Equal("history[0].to", issue.Path);
        Assert.Equal("setupEarlierPeriod", issue.Code);
        Assert.Null(invalid.Tax);
        Assert.Null(invalid.Data["history"]![0]!["to"]);
        earlier["ongoing"] = "no";
        earlier["to"] = "2026-07-01";
        Assert.Contains(Check().Errors, e => e.Code == "tradeOverlap");
        earlier["to"] = "2026-06-30";
        var valid = Check();
        Assert.Empty(valid.Errors);
        var periods = valid.Tax!.Periods;
        Assert.Equal(2, periods.Length);
        Assert.All(periods, p => Assert.Equal(TradeRegime.FlatRate, p.Regime));
        Assert.Equal(TradeInsurance.OtherActivity, periods[0].Insurance);
        Assert.Equal(new DateOnly(2026,6,30), periods[0].To);
        Assert.Equal(TradeInsurance.MainActivity, periods[1].Insurance);
        Assert.Equal(periods[0].To.AddDays(1), periods[1].From);
        Assert.Equal(DateOnly.MaxValue, periods[1].To);
        Assert.Equal(periods, SetupImport.Check(valid.Data.ToJsonString(),null).Tax!.Periods);
    }

    [Fact]
    public void GuidedSetupDefaultsListsAndOpenPeriodRoundTrip()
    {
        var doc = JsonNode.Parse(Example)!;
        var tax = doc["tax"]!;
        doc["business"]!["terms"] = null;
        tax["vat"] = null;
        tax["evidence"] = null;
        tax["activities"] = new JsonArray("Programming","Design");
        tax["units"] = new JsonArray("Zagreb","Split");
        tax["ongoing"] = "yes";
        tax["to"] = null;
        var first = tax.DeepClone();
        first["from"]="2025-01-01";
        first["to"]="2025-06-30";
        first["ongoing"]="no";
        var second = first.DeepClone();
        second["from"]="2025-07-01";
        second["to"]="2025-12-31";
        second["regime"]="income";
        second["vat"]="outsideRegister";
        doc["history"] = new JsonArray(first,second);
        var check = SetupImport.Check(doc.ToJsonString(),null);
        Assert.Empty(check.Errors);
        Assert.Equal(30,check.Profile!.PaymentTermsDays);
        Assert.Equal(VatStatus.OutsideRegister,check.Profile.VatStatus);
        Assert.Equal(check.Profile.Oib,check.Data["accounts"]![0]!["ownerOib"]!.ToString());
        var periods = check.Tax!.Periods;
        Assert.Equal(3,periods.Length);
        Assert.Equal(DateOnly.MaxValue,periods[2].To);
        Assert.Equal("Programming | Design",periods[2].Activities);
        Assert.Equal("Zagreb | Split",periods[2].Units);
        Assert.Equal(periods,SetupImport.Check(check.Data.ToJsonString(),null).Tax!.Periods);
        second["to"]="2026-01-01";
        Assert.Contains(SetupImport.Check(doc.ToJsonString(),null).Errors,e=>e.Code=="tradeOverlap");
    }

    [Fact]
    public void MultipleAccountsHaveOneActiveDefaultPerCurrency()
    {
        var doc = JsonNode.Parse(Example)!;
        var accounts = doc["accounts"]!.AsArray();
        for (var i=0;i<13;i++)
        {
            var row = accounts[0]!.DeepClone();
            row["route"]="local";
            row["iban"]=row["bic"]=null;
            row["accountNumber"]=i.ToString("D8");
            row["primary"]=null;
            accounts.Add(row);
        }
        Assert.Empty(SetupImport.Check(doc.ToJsonString(),null).Errors);
        accounts[0]!["active"]="no";
        Assert.Contains(SetupImport.Check(doc.ToJsonString(),null).Errors,e=>e.Code=="setupPrimary");
    }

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
