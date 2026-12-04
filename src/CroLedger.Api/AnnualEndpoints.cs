using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;

namespace CroLedger.Api;

internal static class AnnualEndpoints
{
    public static void MapAnnualAccounts(this RouteGroupBuilder company)
    {
        var assets = company.MapGroup("/assets");
        assets.MapGet("", (CompanyLedger books, CancellationToken ct) => books.Assets(ct));
        assets.MapPost("", (AssetInput input, CompanyLedger books, HttpContext http, CancellationToken ct) => books.RegisterAsset(input, Actor(http), ct));
        assets.MapPost("/depreciation", (DepreciationInput input, CompanyLedger books, HttpContext http, CancellationToken ct) => books.Depreciate(input, Actor(http), ct));
        assets.MapPost("/{id:guid}/dispose", (Guid id, DisposalInput input, CompanyLedger books, HttpContext http, CancellationToken ct) => books.DisposeAsset(id, input, Actor(http), ct));

        var stock = company.MapGroup("/stock");
        stock.MapGet("", (CompanyLedger books, CancellationToken ct) => books.StockItems(ct));
        stock.MapPost("", (StockItemInput input, CompanyLedger books, CancellationToken ct) => books.CreateStockItem(input, ct));
        stock.MapGet("/{id:guid}/movements", (Guid id, CompanyLedger books, CancellationToken ct) => books.StockHistory(id, ct));
        stock.MapPost("/{id:guid}/movements", (Guid id, StockMovementInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.MoveStock(id, input, Actor(http), ct));

        var annual = company.MapGroup("/annual");
        annual.MapGet("", (CompanyLedger books, CancellationToken ct) => books.ClosedYears(ct));
        annual.MapPost("/preview", (AnnualCloseInput input, CompanyLedger books, CancellationToken ct) => books.PreviewAnnual(input, ct));
        annual.MapPost("/close", (AnnualCloseInput input, CompanyLedger books, HttpContext http, CancellationToken ct) => books.CloseAnnual(input, Actor(http), ct))
            .RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        annual.MapGet("/{year:int}", (int year, CompanyLedger books, CancellationToken ct) => books.Annual(year, ct));
        annual.MapPost("/{year:int}/reserve", (int year, ReserveAllocationInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.AllocateReserve(year, input, Actor(http), ct)).RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        annual.MapPost("/{year:int}/filings", (int year, AnnualFilingInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.RecordAnnualFiling(year, input, Actor(http), ct));
        annual.MapGet("/{year:int}/filings/{purpose}", async (int year, AnnualFilingPurpose purpose, CompanyLedger books, CancellationToken ct) =>
        {
            var file = await books.AnnualEvidence(year, purpose, ct);
            return Results.File(file.Content, "application/octet-stream", file.Name);
        });
        annual.MapGet("/{year:int}/gfi-workpaper", async (int year, CompanyLedger books, InstallationMode mode, CancellationToken ct) =>
        {
            var record = await books.Annual(year, ct);
            var csv = new BusinessEndpoints.Csv("year,group,account,aop,name,balance_eur");
            foreach (var line in record.Report.FinancialLines)
                csv.Add(year, line.Group, line.Account, line.Aop, line.Name, line.Balance);
            return csv.File($"gfi-workpaper-{year}", mode);
        });
        annual.MapGet("/{year:int}/pd-workpaper", async (int year, CompanyLedger books, InstallationMode mode, CancellationToken ct) =>
        {
            var record = await books.Annual(year, ct);
            var figures = record.Report.ProfitTax!;
            var csv = new BusinessEndpoints.Csv("item,amount,evidence");
            csv.Add("PretaxProfit", figures.PretaxProfit, record.Decisions.ApprovalReference);
            csv.Add("RevenueForRate", figures.Revenue, record.Decisions.TaxEvidence);
            foreach (var adjustment in record.Decisions.Adjustments)
                csv.Add(adjustment.Description, adjustment.Deduction ? -adjustment.Amount : adjustment.Amount, adjustment.Evidence);
            csv.Add("TaxableProfit", figures.TaxableProfit);
            csv.Add("TaxRatePercent", figures.Rate);
            csv.Add("Tax", figures.Tax);
            csv.Add("Advances", figures.Advances);
            csv.Add("AmountToSettle", figures.AmountToSettle);
            return csv.File($"pd-workpaper-{year}", mode);
        });
    }

    private static string Actor(HttpContext http) => http.User.Identity!.Name!;
}
