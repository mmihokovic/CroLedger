using CroLedger.Application;
using CroLedger.Infrastructure;

namespace CroLedger.Api;

internal static class ImportEndpoints
{
    public static void MapImports(this WebApplication app)
    {
        var route = app.MapGroup("/api/imports").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        route.MapPost("/customers/preview", (CustomerImportInput input, ImportReview service, HttpContext http, CancellationToken ct) =>
            service.ReviewCustomers(input, http.User.Identity!.Name!, ct));
        route.MapPost("/customers/confirm", (CustomerImportInput input, ImportReview service, HttpContext http, CancellationToken ct) =>
            service.ImportCustomers(input, http.User.Identity!.Name!, ct));
        route.MapGet("/invoices", (string? search, int page, ImportTransfer service, CancellationToken ct) =>
            service.Invoices(search, page, ct));
        route.MapPost("/{id:guid}/documents", (Guid id, LinkEvidence input, ImportTransfer service, HttpContext http, CancellationToken ct) =>
            service.Attach(id, input, http.User.Identity!.Name!, ct));
        route.MapGet("/documents/{id:guid}", async (Guid id, Guid batch, ImportTransfer service, CancellationToken ct) =>
        {
            var file = await service.Download(id, batch, ct);
            return Results.File(file.Content, "application/octet-stream", file.Name);
        });
        route.MapGet("/{id:guid}/transfer", (Guid id, ImportTransfer service, CancellationToken ct) => service.Preview(id, ct));
        route.MapGet("/{id:guid}/result", (Guid id, ImportTransfer service, CancellationToken ct) => service.Results(id, ct));
        route.MapPost("/{id:guid}/apply", (Guid id, ApplyImport input, ImportTransfer service, HttpContext http, CancellationToken ct) =>
            service.Apply(id, input, http.User.Identity!.Name!, ct));
        route.MapPost("/{id:guid}/reverse", (Guid id, ReverseImport input, ImportTransfer service, HttpContext http, CancellationToken ct) =>
            service.Reverse(id, input, http.User.Identity!.Name!, ct));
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
