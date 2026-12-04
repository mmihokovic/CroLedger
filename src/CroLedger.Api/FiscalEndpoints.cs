using CroLedger.Application;
using CroLedger.Infrastructure;

namespace CroLedger.Api;

internal static class FiscalEndpoints
{
    public static void MapFiscalisation(this RouteGroupBuilder company)
    {
        company.MapPost("/vat/eu-service", (EuServicePurchaseInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.RecordEuService(input, http.User.Identity!.Name!, ct));
        company.MapGet("/vat/{year:int}/{month:int}", (int year, int month, CompanyLedger books, CancellationToken ct) =>
            books.VatPeriod(year, month, ct));
        company.MapGet("/vat/{year:int}/{month:int}/csv", async (int year, int month, CompanyLedger books,
            InstallationMode mode, CancellationToken ct) =>
        {
            var report = await books.VatPeriod(year, month, ct);
            var csv = new BusinessEndpoints.Csv("record,document,date,vat_id,flow,rate,net_eur,output_vat_eur,deductible_vat_eur");
            foreach (var line in report.Lines)
                csv.Add("PDV", line.Number, line.Date, line.PartnerVatId, line.Flow, line.Rate, line.Net, line.OutputVat, line.DeductibleVat);
            foreach (var line in report.Zp)
                csv.Add("ZP", null, null, line.VatId, VatFlow.EuServiceSale, null, line.Services);
            foreach (var line in report.PdvS)
                csv.Add("PDV-S", null, null, line.VatId, VatFlow.EuServicePurchase, null, line.Services);
            foreach (var line in report.Review)
                csv.Add("REVIEW", line.Number, null, null, line.Reason);
            return csv.File($"vat-workpaper-{year:D4}-{month:D2}", mode);
        });
        var route = company.MapGroup("/fiscalisation");
        route.MapPost("/route", (DomesticRouteRequest input, ElectronicInvoicing service, CancellationToken ct) => service.Classify(input, ct));
        route.MapGet("/invoices", (int? page, ElectronicInvoicing service, CancellationToken ct) => service.List(page ?? 1, ct));
        route.MapGet("/invoices/{id:guid}/collections", (Guid id, ElectronicInvoicing service, CancellationToken ct) => service.Collections(id, ct));
        route.MapPost("/prepare", (ElectronicDraft input, ElectronicInvoicing service, HttpContext http, CancellationToken ct) =>
            service.Prepare(input, http.User.Identity!.Name!, ct));
        route.MapPost("/receive", (ElectronicIntake input, ElectronicInvoicing service, HttpContext http, CancellationToken ct) =>
            service.Receive(input, http.User.Identity!.Name!, ct));
        route.MapGet("/invoices/{id:guid}/xml", async (Guid id, ElectronicInvoicing service, CancellationToken ct) =>
        {
            var file = await service.Xml(id, ct);
            return Results.File(file.Content, "application/xml", file.Name);
        });
        route.MapPost("/invoices/{id:guid}/evidence", (Guid id, FiscalEvidenceInput input, ElectronicInvoicing service, HttpContext http, CancellationToken ct) =>
            service.RecordEvidence(id, input, http.User.Identity!.Name!, ct));
        route.MapPost("/invoices/{id:guid}/post", (Guid id, ElectronicPosting input, ElectronicInvoicing service, HttpContext http, CancellationToken ct) =>
            service.Post(id, input, http.User.Identity!.Name!, ct));
        route.MapPost("/invoices/{id:guid}/payload", (Guid id, FiscalPayloadInput input, ElectronicInvoicing service, CancellationToken ct) =>
            service.Payload(id, input, ct));
    }
}
