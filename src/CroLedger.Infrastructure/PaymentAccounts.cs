using System.Text.Json;
using System.Text.Json.Nodes;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record BankChoice(string Id, string Currency, string Label, bool Primary, bool Local, bool Swift);

internal sealed record PaymentAccount(string Currency, string Name, bool Primary, string Iban, string Bic,
    GbpBankDetails? Gbp)
{
    // Bind a saved choice to its actual payment instructions, never an array position.
    public string Id => ClifReader.Digest(JsonSerializer.SerializeToUtf8Bytes(new { Currency, Iban, Bic, Gbp }));
    public BankChoice Choice()
    {
        var number = Gbp?.AccountNumber ?? Iban;
        return new(Id,Currency,$"{Name} · {Currency} •••• {number[^Math.Min(4,number.Length)..]}",
            Primary,Gbp?.SortCode != null,Gbp?.Iban != null);
    }

    public TaxpayerDetails Apply(TaxpayerDetails profile) => Gbp == null
        ? profile with { Iban = Iban, Bic = Bic } : profile with { GbpBank = Gbp };

    public static PaymentAccount Read(JsonObject entry)
    {
        string? Value(string key) => entry[key]?.ToString() is { Length: > 0 } value ? value : null;
        var currency = Value("currency")!;
        var iban = Value("iban")?.Replace(" ","").ToUpperInvariant();
        var bic = Value("bic")?.ToUpperInvariant();
        var gbp = currency == "GBP" ? new GbpBankDetails(Value("beneficiary")!,
            Value("sortCode")?.Replace("-","").Replace(" ",""),Value("accountNumber"),iban,bic,
            Value("correspondentBic")?.ToUpperInvariant()) : null;
        return new(currency,Value("bankName") ?? bic ?? Value("beneficiary")!,Value("primary")=="yes",
            iban ?? "",bic ?? "",gbp);
    }
}

public sealed partial class BusinessDirectory
{
    private async Task<JsonArray> BankEntries(TaxpayerDetails profile, CancellationToken ct)
    {
        var raw = await db.Taxpayers.AsNoTracking().Select(r=>r.DetailsJson).SingleAsync(ct);
        var evidence = JsonNode.Parse(raw)!["SetupEvidence"];
        var result = new JsonArray();
        foreach (var currency in new[] { "EUR", "GBP" })
        {
            var gbp = currency=="GBP" ? profile.GbpBank : null;
            if (currency=="GBP" ? gbp==null : profile.Iban.Length==0) continue;
            var saved = evidence?[currency]?["accounts"]?.AsArray() ?? [];
            var current = new JsonObject {
                ["currency"]=currency, ["beneficiary"]=gbp?.Beneficiary ?? profile.Name, ["ownerOib"]=profile.Oib,
                ["primary"]="yes", ["iban"]=gbp==null ? profile.Iban : gbp.Iban, ["bic"]=gbp==null ? profile.Bic : gbp.Bic,
                ["sortCode"]=gbp?.SortCode, ["accountNumber"]=gbp?.AccountNumber, ["correspondentBic"]=gbp?.CorrespondentBic,
                ["route"]=gbp==null ? "international" : gbp.SortCode==null ? "swift" : gbp.Iban==null ? "local" : "both"
            };
            var key = PaymentAccount.Read(current).Id;
            var prior = saved.OfType<JsonObject>().FirstOrDefault(a=>PaymentAccount.Read(a).Id==key);
            if (prior != null) current = prior.DeepClone().AsObject();
            current["primary"]="yes";
            current["active"]="yes";
            result.Add(current);
            foreach (var extra in saved.OfType<JsonObject>().Where(a=>a["primary"]?.ToString()!="yes" && PaymentAccount.Read(a).Id!=key))
                result.Add(extra.DeepClone());
        }
        return result;
    }

    public async Task<JsonObject> BankDraft(CancellationToken ct)
    {
        if (mode.IsDemo) throw new RuleViolation("demoProfile",409);
        var profile = await RequireObrtProfile(ct);
        return new() { ["format"]="CroLedgerSetup", ["version"]="1.0", ["scope"]="banks",
            ["business"]=new JsonObject { ["oib"]=profile.Oib }, ["accounts"]=await BankEntries(profile,ct) };
    }

    public async Task<BankChoice[]> Choices(TaxpayerDetails profile,CancellationToken ct) =>
        (await BankList(profile,ct)).Select(b=>b.Choice()).ToArray();

    internal async Task<PaymentAccount[]> BankList(TaxpayerDetails profile,CancellationToken ct) =>
        (await BankEntries(profile,ct)).OfType<JsonObject>().Where(a=>a["active"]?.ToString()!="no")
            .Select(PaymentAccount.Read).ToArray();
}
