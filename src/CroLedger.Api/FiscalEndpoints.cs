using CroLedger.Application;
using CroLedger.Domain;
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
        MapDocuments(route, TaxpayerForm.Jdoo);
    }

    public static void MapTradeFiscalisation(this WebApplication app)
    {
        var route = app.MapGroup("/api/trade/fiscalisation").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        MapDocuments(route, TaxpayerForm.Obrt);
        route.MapGet("/sales/{year:int}", (int year, TradeSales service, CancellationToken ct) => service.List(year, ct));
        route.MapPost("/sales", (ArchiveTradeSale input, TradeSales service, HttpContext http, CancellationToken ct) =>
            service.Save(input, http.User.Identity!.Name!, ct));
        route.MapPost("/sales/{id:guid}/confirm", (Guid id, ReconnectSale input, TradeSales service, CancellationToken ct) =>
            service.Confirm(id, input, ct));
        route.MapGet("/sales/{id:guid}/pdf", async (Guid id, TradeSales service, CancellationToken ct) =>
            Results.File(await service.Pdf(id, ct), "application/pdf", $"original-{id:N}.pdf"));
    }

    private static void MapDocuments(RouteGroupBuilder route, TaxpayerForm form)
    {
        route.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var profile = await http.RequestServices.GetRequiredService<BusinessDirectory>().GetTaxpayer(http.RequestAborted);
            if (profile?.Form != form) throw new RuleViolation(form == TaxpayerForm.Obrt ? "obrtOnly" : "companyOnly", 409);
            return await next(context);
        });
        route.MapPost("/route", (DomesticRouteRequest input, ElectronicInvoicing service, CancellationToken ct) => service.Classify(input, ct));
        route.MapGet("/invoices", (int? page, ElectronicInvoicing service, CancellationToken ct) => service.List(page ?? 1, ct));
        route.MapGet("/invoices/{id:guid}", (Guid id, ElectronicInvoicing service, CancellationToken ct) => service.Detail(id, ct));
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
        if (form == TaxpayerForm.Jdoo) route.MapPost("/invoices/{id:guid}/post", (Guid id, ElectronicPosting input, ElectronicInvoicing service, HttpContext http, CancellationToken ct) =>
            service.Post(id, input, http.User.Identity!.Name!, ct));
        route.MapPost("/invoices/{id:guid}/payload", (Guid id, FiscalPayloadInput input, ElectronicInvoicing service, CancellationToken ct) =>
            service.Payload(id, input, ct));
    }
}
