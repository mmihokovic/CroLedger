using CroLedger.Application;
using CroLedger.Infrastructure;
using CroLedger.Domain;

namespace CroLedger.Api;

internal static class PayrollEndpoints
{
    public static void MapPayroll(this RouteGroupBuilder company)
    {
        var route = company.MapGroup("/payroll").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        route.MapGet("/people", (CompanyLedger books, CancellationToken ct) => books.People(ct));
        route.MapPut("/people", (PayrollPersonInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.SavePerson(input, Actor(http), ct));
        route.MapPost("/preview", (PayrollRunInput input, CompanyLedger books, CancellationToken ct) => books.PreviewPayroll(input, ct));
        route.MapGet("/runs", (CompanyLedger books, CancellationToken ct) => books.PayrollRuns(ct));
        route.MapGet("/runs/{id:guid}", (Guid id, CompanyLedger books, CancellationToken ct) => books.PayrollRun(id, ct));
        route.MapPost("/runs", (PayrollRunInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.PostPayroll(input, Actor(http), ct));
        route.MapPost("/runs/{id:guid}/reverse", (Guid id, ReverseAdjustmentInput input, CompanyLedger books, HttpContext http, CancellationToken ct) =>
            books.ReversePayroll(id, input, Actor(http), ct));
        route.MapPost("/runs/{id:guid}/filing", (Guid id, PayrollFilingInput input, CompanyLedger books, CancellationToken ct) =>
            books.RecordPayrollFiling(id, input, ct));
        route.MapGet("/runs/{id:guid}/payslips/{personId:guid}", async (Guid id, Guid personId, CompanyLedger books,
            InstallationMode mode, CancellationToken ct) =>
        {
            var run = await books.PayrollRun(id, ct);
            var slip = run.Document.Payslips.SingleOrDefault(row => row.Person.Id == personId)
                ?? throw new RuleViolation("payrollMissing", 404);
            var filename = $"{(mode.IsDemo ? "demo-" : "")}obracun-{run.Document.Year:D4}-{run.Document.Month:D2}-{personId:N}.pdf";
            return Results.File(InvoicePdf.RenderPayslip(run.Document, slip, mode.IsDemo), "application/pdf", filename);
        });
        route.MapGet("/runs/{id:guid}/joppd-workpaper", async (Guid id, CompanyLedger books, InstallationMode mode, CancellationToken ct) =>
        {
            var run = await books.PayrollRun(id, ct);
            var details = run.Document;
            var csv = new BusinessEndpoints.Csv("employer_oib,year,month,employee_oib,employee,municipality,recipient_code,income_code,hours,gross_eur,contribution_base_eur,pension_reduction_eur,pension_one_eur,pension_two_eur,health_eur,allowance_eur,taxable_eur,income_tax_eur,net_eur");
            foreach (var slip in details.Payslips)
            {
                var (person, input, amounts) = slip;
                csv.Add(details.EmployerOib, details.Year, details.Month, person.Oib, person.Name, person.MunicipalityCode,
                    input.RecipientCode, input.IncomeCode, input.Hours, amounts.Gross, amounts.ContributionBase,
                    amounts.PensionReduction, amounts.PensionOne, amounts.PensionTwo, amounts.Health, input.Allowance,
                    amounts.TaxableIncome, amounts.IncomeTax, amounts.Net);
            }
            return csv.File($"joppd-workpaper-{details.Year:D4}-{details.Month:D2}", mode);
        });
    }

    private static string Actor(HttpContext http) => http.User.Identity!.Name!;
}
