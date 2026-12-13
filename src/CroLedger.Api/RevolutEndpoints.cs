using CroLedger.Application;
using CroLedger.Infrastructure;

namespace CroLedger.Api;

internal static class RevolutEndpoints
{
    internal static void MapRevolut(this RouteGroupBuilder api)
    {
        var statements = api.MapGroup("/receipts/revolut").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        statements.MapPost("/import", (RevolutStatementInput input, RevolutStatements service, HttpContext http, CancellationToken ct) =>
            service.Import(input, http.User.Identity!.Name!, ct));
        statements.MapGet("/{year:int}", (int year, RevolutStatements service, CancellationToken ct) => service.Year(year, ct));
        statements.MapGet("/{id:guid}/invoices", (Guid id, RevolutStatements service, CancellationToken ct) => service.Invoices(id, ct));
        statements.MapPost("/{id:guid}/match", (Guid id, RevolutMatchInput input, RevolutStatements service, CancellationToken ct) =>
            service.Match(id, input, ct));
    }
}
