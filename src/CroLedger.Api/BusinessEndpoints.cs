using System.Globalization;
using System.Text;
using CroLedger.Application;
using CroLedger.Domain;
using CroLedger.Infrastructure;

namespace CroLedger.Api;

internal static class BusinessEndpoints
{
    public static void MapBusiness(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();
        api.MapPost("/registry/owner/search", async (TradeSearchRequest input, TradeRegister registry,
            BusinessDirectory directory, CancellationToken ct) =>
        {
            if (await directory.GetTaxpayer(ct) is not null) return Results.Conflict();
            return Results.Ok(await registry.Search(input, ct));
        }).RequireAuthorization(SessionEndpoints.AdministratorPolicy).RequireRateLimiting("registry");
        api.MapPost("/registry/owner/select", async (TradeSelection input, TradeRegister registry,
            BusinessDirectory directory, CancellationToken ct) =>
        {
            if (await directory.GetTaxpayer(ct) is not null) return Results.Conflict();
            return Results.Ok(await registry.Select(input, ct));
        }).RequireAuthorization(SessionEndpoints.AdministratorPolicy).RequireRateLimiting("registry");
        api.MapPost("/registry/owner", async (OwnerRequest input, RegistryLookup registry,
            BusinessDirectory directory, CancellationToken ct) =>
        {
            if (await directory.GetTaxpayer(ct) is not null) return Results.Conflict();
            return Results.Ok(new { entries = await registry.Owner(input, ct) });
        }).RequireAuthorization(SessionEndpoints.AdministratorPolicy).RequireRateLimiting("registry");
        api.MapPost("/registry/preview", async (RegistryRequest input, RegistryLookup registry,
            BusinessDirectory directory, CancellationToken ct) =>
        {
            var entries = await registry.Find(input, ct);
            return new RegistryPreview(entries, await directory.KnownPartner(input.Oib, input.Excluding, ct));
        }).RequireRateLimiting("registry");
        api.MapGet("/payment-accounts", async (BusinessDirectory directory, CancellationToken ct) =>
        {
            var profile = await directory.GetTaxpayer(ct);
            if (profile?.Form != TaxpayerForm.Obrt) return Array.Empty<BankChoice>();
            return await directory.Choices(profile,ct);
        });
        api.MapGet("/taxpayer", async (BusinessDirectory directory, CancellationToken ct) =>
        {
            var profile = await directory.GetTaxpayer(ct);
            return profile is null ? Results.Text("null", "application/json") : Results.Json(profile);
        });
        api.MapPut("/taxpayer", (TaxpayerDetails input, BusinessDirectory directory, CancellationToken ct) =>
            directory.UpdateTaxpayer(input, ct)).RequireAuthorization(SessionEndpoints.AdministratorPolicy);

        api.MapPost("/taxpayer/continue-series", (InvoicingService.Continuation input, InvoicingService invoices, CancellationToken ct) =>
            invoices.ContinueSeries(input, ct)).RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        api.MapGet("/taxpayer/number-preview", (string series, int firstNumber, InvoicingService invoices, CancellationToken ct) =>
            invoices.PreviewNumber(series, firstNumber, ct)).RequireAuthorization(SessionEndpoints.AdministratorPolicy);

        api.MapGet("/customers", (string? search, int? page, BusinessDirectory directory, CancellationToken ct) =>
            directory.FindCustomers(search, page, ct));
        api.MapGet("/customers/{id:guid}", (Guid id, BusinessDirectory directory, CancellationToken ct) =>
            directory.GetCustomer(id, ct));
        api.MapPost("/customers", (CustomerDetails input, BusinessDirectory directory, CancellationToken ct) =>
            directory.SaveCustomer(null, input, ct));
        api.MapPut("/customers/{id:guid}", (Guid id, CustomerDetails input, BusinessDirectory directory, CancellationToken ct) =>
            directory.SaveCustomer(id, input, ct));

        api.MapGet("/invoices", (string? search, InvoiceStatus? status, int? page, InvoicingService invoices, CancellationToken ct) =>
            invoices.Find(search, status, page, ct));
        api.MapGet("/invoices/export", async (string? search, InvoiceStatus? status, InvoicingService invoices,
            InstallationMode mode, CancellationToken ct) =>
        {
            var rows = await invoices.Export(search, status, ct);
            var csv = new Csv("mode,invoice_id,number,customer,status,issue_date,due_date,currency,total,paid,adjusted,open");
            foreach (var row in rows)
                csv.Add(Mode(mode), row.Id, row.Number, row.CustomerName, row.Status, row.IssueDate, row.DueDate,
                    row.Currency, row.Total, row.Paid, row.Adjusted, row.Open);
            return csv.File("invoices", mode);
        });
        api.MapPost("/invoices", (DraftInput draft, InvoicingService invoices, CancellationToken ct) => invoices.Create(draft, ct));
        api.MapPost("/invoices/demo", (bool? eu, InvoicingService invoices, CancellationToken ct) =>
            invoices.CreateDemo(eu == true, ct));
        api.MapGet("/invoices/{id:guid}", (Guid id, InvoicingService invoices, CancellationToken ct) => invoices.Get(id, ct));
        api.MapPut("/invoices/{id:guid}", (Guid id, UpdateDraft input, InvoicingService invoices, CancellationToken ct) =>
            invoices.Update(id, input, ct));
        api.MapPost("/invoices/{id:guid}/issue", (Guid id, IssueInvoice input, InvoicingService invoices, HttpContext http, CancellationToken ct) =>
            invoices.Issue(id, input, http.User.Identity!.Name!, ct));
        api.MapGet("/invoices/{id:guid}/adjustments", (Guid id, InvoicingService invoices, CancellationToken ct) =>
            invoices.Links(id, ct));
        api.MapPost("/invoices/{id:guid}/adjustments", (Guid id, InvoiceLinkInput input, InvoicingService invoices, HttpContext http, CancellationToken ct) =>
            invoices.Link(id, input, http.User.Identity!.Name!, ct));
        api.MapPost("/invoices/{id:guid}/adjustments/{link:guid}/correct", (Guid id, Guid link, AdjustmentCorrection input, InvoicingService invoices, HttpContext http, CancellationToken ct) =>
            invoices.Unlink(id, link, input.Reason, http.User.Identity!.Name!, ct));
        api.MapPost("/invoices/{id:guid}/credit", (Guid id, CreditInvoice input, InvoicingService invoices, HttpContext http, CancellationToken ct) =>
            invoices.Credit(id, input, http.User.Identity!.Name!, ct));
        api.MapPost("/invoices/{id:guid}/duplicate", (Guid id, bool? nextMonth, InvoicingService invoices, CancellationToken ct) =>
            invoices.Duplicate(id, nextMonth == true, ct));
        api.MapGet("/invoices/{id:guid}/pdf", async (Guid id, InvoicingService invoices, CancellationToken ct) =>
        {
            var document = await invoices.GetPdf(id, ct);
            return Results.File(document.Content, "application/pdf", document.Name);
        });
        api.MapPost("/invoices/{id:guid}/payments", (Guid id, PaymentInput input, ReceiptService receipts, CancellationToken ct) =>
            receipts.Record(id, input, ct));

        api.MapGet("/dashboard", (ReceiptService receipts, CancellationToken ct) => receipts.Dashboard(ct));
        api.MapGet("/receipts/{year:int}", (int year, ReceiptService receipts, CancellationToken ct) => receipts.Annual(year, ct));
        api.MapPut("/receipts/{year:int}/threshold", async (int year, ThresholdInput input, ReceiptService receipts, CancellationToken ct) =>
        {
            await receipts.SetThreshold(year, input, ct);
            return Results.NoContent();
        });
        api.MapGet("/receipts/{year:int}/export", async (int year, ReceiptService receipts, InstallationMode mode, CancellationToken ct) =>
        {
            var rows = await receipts.Annual(year, ct);
            var csv = new Csv("mode,receipt_id,invoice_id,invoice_number,customer,received_on,recorded_utc,currency,amount,eur_per_unit,eur_amount,rate_date,rate_evidence,turnover_treatment,exclusion_reason,bank_reference");
            foreach (var row in rows.Payments.Where(row => row.Reversal is null))
            {
                csv.Add(Mode(mode), row.Id, row.InvoiceId, row.InvoiceNumber, row.CustomerName, row.ReceivedOn, row.RecordedAt,
                    row.Currency, row.Amount, row.EuroPerUnit, row.EuroAmount, row.RateDate, row.RateEvidence,
                    row.Treatment, row.ExclusionReason, row.BankReference);
            }
            return csv.File(FormattableString.Invariant($"receipts-{year}"), mode);
        });
        api.MapKpr();
        api.MapRevolut();
    }

    private static string Mode(InstallationMode mode) => mode.IsDemo ? "DEMO" : "LOCAL";

    internal sealed class Csv(string header)
    {
        private readonly StringBuilder _output = new StringBuilder(header).Append("\r\n");

        public void Add(params object?[] fields)
        {
            _output.AppendJoin(',', fields.Select(Field)).Append("\r\n");
        }

        public IResult File(string name, InstallationMode mode)
        {
            var prefix = mode.IsDemo ? "croledger-demo-" : "croledger-";
            return Results.File(Encoding.UTF8.GetBytes(_output.ToString()), "text/csv; charset=utf-8", prefix + name + ".csv");
        }

        private static string Field(object? value)
        {
            var text = value switch
            {
                null => "",
                DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                DateTimeOffset timestamp => timestamp.ToString("O", CultureInfo.InvariantCulture),
                IFormattable formatted => formatted.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString()!
            };
            if (value is string && text.TrimStart() is [var first, ..] && "=+-@".Contains(first))
                text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }
    }
}
