using CroLedger.Application;
using CroLedger.Infrastructure;

namespace CroLedger.Api;

internal static class RevolutEndpoints
{
    internal static void MapRevolut(this RouteGroupBuilder api)
    {
        var statements = api.MapGroup("/receipts/revolut").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        statements.MapGet("/pdf/{year:int}", (int year, RevolutStatements service, CancellationToken ct) => service.Credits(year, ct));
        statements.MapPost("/pdf", (ConfirmPdfCredit input, RevolutStatements service, HttpContext http, CancellationToken ct) =>
            service.Promote(input, http.User.Identity!.Name!, ct));
        statements.MapGet("/hnb", (DateOnly date, HnbRates rates, CancellationToken ct) => rates.Suggest(date, ct));
        statements.MapGet("/review/{year:int}", (int year, RevolutStatements service, CancellationToken ct) =>
            service.ReviewItems(year, ct));
        statements.MapPost("/review", (BankReviewInput input, RevolutStatements service, HttpContext http, CancellationToken ct) =>
            service.ReviewBank(input, http.User.Identity!.Name!, ct));
        statements.MapGet("/coverage", (string account, string currency, RevolutStatements service, CancellationToken ct) =>
            service.Coverage(account, currency, ct));
        statements.MapPost("/preview", (RevolutFileInput input, RevolutStatements service, CancellationToken ct) =>
            service.Preview(input, ct));
        statements.MapPost("/confirm", (ConfirmStatement input, RevolutStatements service, HttpContext http, CancellationToken ct) =>
            service.Confirm(input, http.User.Identity!.Name!, ct));
        statements.MapGet("/archive", (int page, RevolutStatements service, CancellationToken ct) => service.Archives(page, ct));
        statements.MapGet("/archive/{id:guid}", async (Guid id, RevolutStatements service, CancellationToken ct) =>
            (await service.Archive(id, ct)).View);
        statements.MapGet("/archive/{id:guid}/original", async (Guid id, RevolutStatements service, CancellationToken ct) =>
        {
            var file = (await service.Archive(id, ct)).File;
            return Results.File(file.Content, "application/octet-stream", file.Name);
        });
        statements.MapPost("/import", (RevolutStatementInput input, RevolutStatements service, HttpContext http, CancellationToken ct) =>
            service.Import(input, http.User.Identity!.Name!, ct));
        statements.MapGet("/{year:int}", (int year, RevolutStatements service, CancellationToken ct) => service.Year(year, ct));
        statements.MapGet("/{id:guid}/invoices", (Guid id, RevolutStatements service, CancellationToken ct) => service.Invoices(id, ct));
        statements.MapGet("/{id:guid}/allocations", (Guid id, RevolutStatements service, CancellationToken ct) =>
            service.AllocationOptions(id, ct));
        statements.MapPost("/{id:guid}/allocations", (Guid id, SplitCommand input, RevolutStatements service,
            HttpContext http, CancellationToken ct) => service.Allocate(id, input, http.User.Identity!.Name!, ct));
        statements.MapPost("/{id:guid}/match", (Guid id, RevolutMatchInput input, RevolutStatements service, HttpContext http, CancellationToken ct) =>
            service.Match(id, input, http.User.Identity!.Name!, ct));
    }
}
