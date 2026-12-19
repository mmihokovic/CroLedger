using CroLedger.Application;
using CroLedger.Infrastructure;

namespace CroLedger.Api;

internal static class ImportEndpoints
{
    public static void MapImports(this WebApplication app)
    {
        var route = app.MapGroup("/api/imports").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        route.MapGet("/invoices", (string? search, int page, ImportTransfer service, CancellationToken ct) =>
            service.Invoices(search, page, ct));
        route.MapGet("/schema", () => Results.File(ClifSchema.Schema, "application/schema+json", "clif-1.0.schema.json"));
        route.MapGet("/example", () => Results.File(ClifSchema.Example, "application/json", "croledger-example.json"));
        route.MapPost("/preview", (AttachmentInput file, ImportReview service, CancellationToken ct) => service.Preview(file, ct));
        route.MapPost("/confirm", (ImportConfirmation input, ImportReview service, HttpContext http, CancellationToken ct) =>
            service.Confirm(input, http.User.Identity!.Name!, ct));
        route.MapGet("/history", (int? page, ImportReview service, CancellationToken ct) => service.History(page ?? 1, ct));
        route.MapGet("/{id:guid}/original", async (Guid id, ImportReview service, CancellationToken ct) =>
            Results.File(await service.Original(id, ct), "application/json", $"croledger-import-{id:N}.json"));
    }
}
