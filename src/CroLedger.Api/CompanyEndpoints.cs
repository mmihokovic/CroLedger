using System.Text;
using CroLedger.Application;
using CroLedger.Infrastructure;

namespace CroLedger.Api;

internal static class CompanyEndpoints
{
    public static void MapCompany(this WebApplication app)
    {
        var api = app.MapGroup("/api/company").RequireAuthorization();
        api.MapCompanyUsers();
        api.MapFiscalisation();
        api.MapPayroll();
        api.MapAnnualAccounts();
        api.MapGet("/books", (CompanyLedger books, CancellationToken ct) => books.Overview(ct));
        api.MapPut("/accounts", (AccountInput input, CompanyLedger books, CancellationToken ct) => books.SaveAccount(input, ct));
        api.MapPost("/opening", (OpenBooksInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.Open(input, Actor(http), ct));
        api.MapGet("/items", (bool? includeSettled, CompanyLedger books, CancellationToken ct) => books.Items(includeSettled == true, ct));
        api.MapPost("/items", (CompanyInvoiceInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.RecordInvoice(input, Actor(http), ct));
        api.MapGet("/items/{id:guid}/document", async (Guid id, CompanyLedger books, CancellationToken ct) =>
        {
            var document = await books.Document(id, ct);
            return Results.File(document.Content, "application/octet-stream", document.Name);
        });
        api.MapGet("/bank/statements", (CompanyLedger books, CancellationToken ct) => books.Statements(ct));
        api.MapGet("/bank/statements/{id:guid}", (Guid id, CompanyLedger books, CancellationToken ct) => books.Statement(id, ct));
        api.MapGet("/bank/statements/{id:guid}/csv", async (Guid id, CompanyLedger books, CancellationToken ct) =>
            Results.File(Encoding.UTF8.GetBytes(await books.StatementCsv(id, ct)), "text/csv; charset=utf-8", "bank-statement.csv"));
        api.MapPost("/bank/statements", (StatementInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.ImportStatement(input, Actor(http), ct));
        api.MapPost("/bank/lines/{id:guid}/match", (Guid id, BankMatchInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.Match(id, input, Actor(http), ct));
        api.MapGet("/journal", (string? account, int? page, CompanyLedger books, CancellationToken ct) => books.Entries(account, page, ct));
        api.MapGet("/journal/{id:guid}", (Guid id, CompanyLedger books, CancellationToken ct) => books.Entry(id, ct));
        api.MapPost("/journal", (AdjustmentInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.Adjust(input, Actor(http), ct));
        api.MapPost("/journal/{id:guid}/reverse", (Guid id, ReverseAdjustmentInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.Reverse(id, input, Actor(http), ct));
        api.MapGet("/trial-balance", (DateOnly from, DateOnly to, CompanyLedger books, CancellationToken ct) => books.Balance(from, to, ct));
        api.MapGet("/trial-balance/csv", async (DateOnly from, DateOnly to, CompanyLedger books, InstallationMode mode, CancellationToken ct) =>
        {
            var balance = await books.Balance(from, to, ct);
            var csv = new BusinessEndpoints.Csv("from,to,account,name,opening_debit,opening_credit,debit,credit,closing_debit,closing_credit");
            foreach (var row in balance.Lines.Append(balance.Totals))
                csv.Add(from, to, row.Account, row.Name, row.OpeningDebit, row.OpeningCredit, row.Debit, row.Credit,
                    row.ClosingDebit, row.ClosingCredit);
            return csv.File("trial-balance", mode);
        });
    }

    private static string Actor(HttpContext http) => http.User.Identity!.Name!;
}
