using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CroLedger.Domain;

namespace CroLedger.Application;

public sealed record SetupCheck(JsonObject Data, List<ImportIssue> Errors, TaxpayerDetails? Profile, TradeTimeline? Tax);
public static class SetupImport
{
    public static byte[] Schema => ClifSchema.Resource("setup-1.0.schema.json");
    public static byte[] Example => ClifSchema.Resource("setup-1.0.example.json");
    public static byte[] BankExample => ClifSchema.Resource("setup-1.0.banks.json");
    private static readonly JsonObject Fields = JsonNode.Parse(Schema)!["properties"]!.AsObject();

    public static SetupCheck Check(string json, TaxpayerDetails? current)
    {
        if (string.IsNullOrWhiteSpace(json) || Encoding.UTF8.GetByteCount(json) > 65536)
            throw new RuleViolation("setupFormat");
        JsonObject doc;
        try
        {
            using var parsed = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 5, AllowDuplicateProperties = false });
            doc = JsonNode.Parse(parsed.RootElement.GetRawText()) as JsonObject ?? throw new JsonException();
        }
        catch (JsonException) { throw new RuleViolation("setupFormat"); }
        if (doc.Any(p => !Fields.ContainsKey(p.Key)) || Text(doc,"format") != "CroLedgerSetup" ||
            Text(doc,"version") != "1.0" || Text(doc,"scope") is not ("full" or "banks"))
            throw new RuleViolation("setupFormat");
        var banksOnly = Text(doc,"scope") == "banks";
        if (banksOnly && (current?.Form != TaxpayerForm.Obrt || doc.ContainsKey("tax")))
            throw new RuleViolation("setupBanksOnly");
        var errors = new List<ImportIssue>();
        void Error(string path, string code = "setupValue") => errors.Add(new(path, code));
        var paths = new HashSet<string>();
        void Group(JsonObject group, JsonObject definition, string path, string required)
        {
            var props = definition["properties"]!.AsObject();
            foreach (var k in props) paths.Add(path + "." + k.Key);
            foreach (var (name, value) in group)
            {
                if (!props.ContainsKey(name)) throw new RuleViolation("setupFormat");
                if (value is null) continue;
                var text = Text(group,name);
                var rule = props[name]!;
                if (text.Length > 500 || text.Any(char.IsControl)) throw new RuleViolation("setupFormat");
                if (text.Length > 0 && ((rule["enum"] is JsonArray options && !options.Any(v => v?.ToString() == text)) ||
                    (rule["format"] != null && !DateOnly.TryParseExact(text,"yyyy-MM-dd",CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out _)))) Error(path + "." + name);
            }
            foreach (var name in required.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (Text(group,name).Length == 0) Error(path + "." + name,"clifRequired");
        }
        doc["business"] ??= new JsonObject();
        doc["accounts"] ??= new JsonArray();
        if (doc["business"] is not JsonObject business || doc["accounts"] is not JsonArray accounts || accounts.Count > 12)
            throw new RuleViolation("setupFormat");
        if (banksOnly && business.Any(p => p.Key != "oib")) throw new RuleViolation("setupBanksOnly");
        Group(business,Fields["business"]!.AsObject(),"business",banksOnly ? "oib" :
            "oib name address email currency language series firstNumber terms");
        var oib = Text(business,"oib");
        if (!Validation.ValidOib(oib) || oib == "00000000000") Error("business.oib","oib");
        if (current != null && (current.Oib != oib || current.Form != TaxpayerForm.Obrt)) Error("business.oib","fixedTaxpayer");
        if (!banksOnly)
        {
            doc["tax"] ??= new JsonObject();
            if (doc["tax"] is not JsonObject tax) throw new RuleViolation("setupFormat");
            Group(tax, Fields["tax"]!.AsObject(),"tax","from to regime state insurance joint vat relief activities units residence evidence");
        }
        if (!banksOnly && business["started"] != null && doc["tax"]!["from"] != null &&
            string.CompareOrdinal(Text(business,"started"), Text(doc["tax"]!.AsObject(),"from")) > 0) Error("tax.from");
        if (accounts.Count == 0) Error("accounts","clifRequired");
        var keys = new HashSet<string>();
        var currencies = new HashSet<string>();
        var selected = new HashSet<string>();
        var gbp = current?.GbpBank;
        var iban = current?.Iban ?? "";
        var bic = current?.Bic ?? "";
        for (var i = 0; i < accounts.Count; ++i)
        {
            var path = $"accounts[{i}]";
            if (accounts[i] is not JsonObject bank) throw new RuleViolation("setupFormat");
            Group(bank,Fields["accounts"]!["items"]!.AsObject(),path,"currency beneficiary primary route");
            string B(string key) => Text(bank,key);
            var currency = B("currency");
            if (B("beneficiary").Length > 150) Error(path+".beneficiary");
            if (B("sortCode").Length > 12) Error(path+".sortCode");
            if (B("issued") != "" && string.CompareOrdinal(B("opened"),B("issued")) > 0) Error(path+".opened");
            currencies.Add(currency);
            if (B("ownerOib").Length > 0 && B("ownerOib") != oib) Error(path+".ownerOib","fixedTaxpayer");
            var route = B("route");
            var local = route is "local" or "both";
            var swift = route is "swift" or "both" or "sepa" or "international";
            if ((currency == "EUR") != (route is "sepa" or "international")) Error(path+".route");
            var sort = B("sortCode").Replace("-", "").Replace(" ", "");
            var account = B("accountNumber");
            var international = B("iban").Replace(" ","").ToUpperInvariant();
            var code = B("bic").ToUpperInvariant();
            if (local)
            {
                if (sort.Length != 6 || !sort.All(char.IsAsciiDigit)) Error(path+".sortCode");
                if (account.Length != 8 || !account.All(char.IsAsciiDigit)) Error(path+".accountNumber");
                if (!keys.Add(currency + "/" + sort + "/" + account)) Error(path+".accountNumber","setupDuplicate");
            }
            else if (sort.Length + account.Length > 0) Error(path+".route");
            if (swift)
            {
                if (!(international.StartsWith("HR",StringComparison.Ordinal) ? Validation.ValidCroatianIban(international)
                    : Validation.ValidInternationalIban(international))) Error(path+".iban","iban");
                if (!Validation.ValidBic(code)) Error(path+".bic","bic");
                if (!keys.Add(currency + "/" + international)) Error(path+".iban","setupDuplicate");
                if (B("correspondentBic") != "" && !Validation.ValidBic(B("correspondentBic").ToUpperInvariant()))
                    Error(path+".correspondentBic","bic");
            }
            else if (international.Length + code.Length + B("correspondentBic").Length > 0) Error(path+".route");
            if (B("primary") != "yes") continue;
            if (!selected.Add(currency)) Error(path+".primary","setupDuplicate");
            if (currency == "EUR") { iban = international; bic = code; }
            else gbp = new(B("beneficiary"), Optional(bank,"sortCode"),Optional(bank,"accountNumber"),
                Optional(bank,"iban"),Optional(bank,"bic"),Optional(bank,"correspondentBic"));
        }
        if (!selected.SetEquals(currencies)) Error("accounts","setupPrimary");
        if (doc.ContainsKey("sources"))
        {
            if (doc["sources"] is not JsonObject sources || sources.Count > 240) throw new RuleViolation("setupFormat");
            foreach (var (key, value) in sources)
                if (!paths.Contains(key) || value is null || Text(sources,key).Length is 0 or > 250 ||
                    Text(sources,key).Any(char.IsControl)) throw new RuleViolation("setupFormat");
        }
        if (errors.Count != 0) return new(doc,errors,null,null);
        try
        {
            if (banksOnly) return new(doc,errors,Validation.Taxpayer(current! with { Iban = iban, Bic = bic, GbpBank = gbp }),null);
            var tax = doc["tax"]!.AsObject();
            string T(string key) => Text(tax,key);
            string F(string key) => Text(business,key);
            int Integer(string key)
            {
                if (int.TryParse(F(key),NumberStyles.None,CultureInfo.InvariantCulture,out var number)) return number;
                Error("business."+key);
                return -1;
            }
            var vat = Enum.Parse<VatStatus>(T("vat"),true);
            var vatId = Optional(tax,"vatId");
            if (!selected.Contains(F("currency"))) Error("business.currency","setupPrimary");
            var profile = Validation.Taxpayer(new(F("name"),F("address"),oib,vat,F("email"),iban,bic,F("series"),
                Integer("firstNumber"),F("currency"),F("language"),Integer("terms"),vatId,GbpBank:gbp));
            var period = new TradePeriod(DateOnly.ParseExact(T("from"),"yyyy-MM-dd",CultureInfo.InvariantCulture),
                DateOnly.ParseExact(T("to"),"yyyy-MM-dd",CultureInfo.InvariantCulture),Enum.Parse<TradeRegime>(T("regime"),true),
                Enum.Parse<TradeState>(T("state"),true),Enum.Parse<TradeInsurance>(T("insurance"),true),T("joint")=="yes",
                vat,vatId,Enum.Parse<FlatRateRelief>(T("relief"),true),T("activities"),T("units"),T("residence"),T("evidence"));
            var timeline = new TradeTimeline([period],null);
            timeline.Validate(oib);
            return new(doc,errors,profile,timeline);
        }
        catch (RuleViolation ex)
        {
            Error(ex.Code switch {
                "tradeInvalid" => "tax", "supplierVatId" => "tax.vatId", "paymentTerms" => "business.terms",
                "iban" or "bic" or "gbpSwiftDetails" or "gbpLocalDetails" or "gbpBeneficiaryRequired" => "accounts",
                _ => "business."+ex.Code },ex.Code);
            return new(doc,errors,null,null);
        }
    }

    private static string Text(JsonObject obj,string name)
    {
        if (obj[name] == null) return "";
        if (obj[name] is not JsonValue value || !value.TryGetValue<string>(out var text) || text != text.Trim())
            throw new RuleViolation("setupFormat");
        return text;
    }

    private static string? Optional(JsonObject obj,string key) => Text(obj,key) is {Length: > 0} text ? text : null;
}
