using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;

namespace CroLedger.Api;

internal static class KprEndpoints
{
    internal static void MapKpr(this RouteGroupBuilder api)
    {
        api.MapGet("/receipts/{year:int}/kpr", (int year, ReceiptService receipts, CancellationToken ct) => receipts.Kpr(year, ct));
        api.MapGet("/receipts/{year:int}/kpr/export", Export);
        api.MapPost("/receipts/standalone", (StandaloneReceiptInput input, ReceiptService receipts, HttpContext http, CancellationToken ct) =>
                receipts.RecordStandalone(input, http.User.Identity!.Name!, ct))
            .RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        api.MapPost("/receipts/standalone/{id:guid}/reverse", async (Guid id, ReceiptReversalInput input,
            ReceiptService receipts, HttpContext http, CancellationToken ct) =>
        {
            await receipts.Reverse(null, id, input, http.User.Identity!.Name!, ct);
            return Results.NoContent();
        }).RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        api.MapPost("/invoices/{invoiceId:guid}/payments/{id:guid}/reverse", async (Guid invoiceId, Guid id, ReceiptReversalInput input,
            ReceiptService receipts, HttpContext http, CancellationToken ct) =>
        {
            await receipts.Reverse(invoiceId, id, input, http.User.Identity!.Name!, ct);
            return Results.NoContent();
        }).RequireAuthorization(SessionEndpoints.AdministratorPolicy);
    }

    private static async Task<IResult> Export(int year, ReceiptService receipts, BusinessDirectory directory,
        InstallationMode mode, CancellationToken ct)
    {
        var book = await receipts.Kpr(year, ct);
        var taxpayer = await directory.GetTaxpayer(ct) ?? throw new RuleViolation("profileRequired", 409);
        var csv = new BusinessEndpoints.Csv("redni_broj,datum,temeljnica,opis,gotovina_i_cekovi_eur,bezgotovinski_eur,ukupno_eur,mode,year,oib,registered_name,registered_address,entry_id,correction_of,reference,recorded_utc,currency,amount,eur_per_unit,rate_date,rate_evidence,recorded_by");
        var number = 0;
        foreach (var row in book.Entries.Where(row => row.Treatment == ReceiptTreatment.Turnover))
        {
            AddRow(row, row.Id, null, row.DocumentNumber, row.Description, row.Reference, row.RecordedAt, row.Amount, row.EuroAmount, row.RecordedBy);
            if (row.Reversal is { } reversal)
                AddRow(row, reversal.Id, row.Id, reversal.Reference, reversal.Reason, reversal.Reference,
                    reversal.RecordedAt, -row.Amount, -row.EuroAmount, reversal.RecordedBy);
        }
        return csv.File($"kpr-{year}", mode);

        void AddRow(KprEntry row, Guid id, Guid? original, string document, string description, string reference,
            DateTimeOffset recordedAt, decimal amount, decimal euro, string? actor)
        {
            csv.Add(++number, row.ReceivedOn, document, description, row.Channel == ReceiptChannel.Cash ? euro : 0m,
                row.Channel == ReceiptChannel.NonCash ? euro : 0m, euro, mode.IsDemo ? "DEMO" : "LOCAL", year,
                taxpayer.Oib, taxpayer.Name, taxpayer.Address, id, original, reference, recordedAt, row.Currency,
                amount, row.EuroPerUnit, row.RateDate, row.RateEvidence, actor);
        }
    }
}
