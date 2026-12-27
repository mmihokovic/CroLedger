using CroLedger.Application;
using CroLedger.Infrastructure;

namespace CroLedger.Api;

internal static class TaxEndpoints
{
    internal static void MapTax(this WebApplication app)
    {
        var setup = app.MapGroup("/api/setup-import").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        setup.MapGet("/current-banks", (BusinessDirectory directory, CancellationToken ct) => directory.BankDraft(ct));
        setup.MapGet("/schema", () => Results.File(SetupImport.Schema, "application/schema+json", "setup-1.0.schema.json"));
        setup.MapGet("/example", () => Results.File(SetupImport.Example, "application/json", "setup-1.0.example.json"));
        setup.MapGet("/banks", () => Results.File(SetupImport.BankExample, "application/json", "setup-1.0.banks.json"));
        setup.MapPost("/preview", (SetupRequest input, BusinessDirectory directory, BusinessClock clock, HttpContext http, CancellationToken ct) =>
            directory.Setup(input, false, http.User.Identity!.Name!, clock, ct));
        setup.MapPost("/apply", (SetupRequest input, BusinessDirectory directory, BusinessClock clock, HttpContext http, CancellationToken ct) =>
            directory.Setup(input, true, http.User.Identity!.Name!, clock, ct));

        var monitor = app.MapGroup("/api/tax/limits/{year:int}").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        monitor.MapGet("", (int year, TurnoverMonitor service, CancellationToken ct) => service.Read(year, ct));
        monitor.MapGet("/conversion", (int year, TradeConversions service, CancellationToken ct) => service.Preview(year, ct));
        monitor.MapPost("/conversion", (int year, ApplyConversion input, TradeConversions service, HttpContext http, CancellationToken ct) =>
            service.Apply(year, input, http.User.Identity!.Name!, ct));
        monitor.MapPost("/conversion/movements", (int year, RecordMovement input, TradeConversions service, HttpContext http, CancellationToken ct) =>
            service.Record(year, input, http.User.Identity!.Name!, ct));
        monitor.MapGet("/handover", (int year, TradeHandovers service, CancellationToken ct) => service.Preview(year, ct));
        monitor.MapPost("/handover", (int year, SaveHandover input, TradeHandovers service, HttpContext http, CancellationToken ct) =>
            service.Save(year, input, http.User.Identity!.Name!, ct));
        monitor.MapGet("/handover/{version:int}", async (int year, int version, TradeHandovers service, CancellationToken ct) =>
            Results.File(await service.Download(year, version, ct), "application/zip", $"CroLedger-prijelaz-{year}-v{version}.zip"));
        monitor.MapPost("/transition", (int year, TransitionCommand input, TurnoverMonitor service, HttpContext http, CancellationToken ct) =>
            service.RecordTransition(year, input, http.User.Identity!.Name!, ct));
        monitor.MapPost("/supplies", (int year, SupplyConfirmation input, TurnoverMonitor service, HttpContext http, CancellationToken ct) =>
            service.Save(year, input, http.User.Identity!.Name!, ct));

        var close = app.MapGroup("/api/tax/close/{year:int}").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        close.MapGet("", (int year, TradeClosing service, CancellationToken ct) => service.Read(year, ct));
        close.MapPost("", (int year, YearCommand input, TradeClosing service, HttpContext http, CancellationToken ct) =>
            service.Change(year, input, http.User.Identity!.Name!, ct));
        close.MapGet("/kpr/{unit:int}", async (int year, int unit, TradeClosing service, CancellationToken ct) =>
            Results.File(await service.Print(year, unit, ct), "application/pdf", $"KPR-{year}-{unit}.pdf"));
        close.MapGet("/joint", async (int year, TradeClosing service, CancellationToken ct) =>
            Results.File(await service.JointXml(year, ct), "application/xml", $"PO-SD-Z-{year}.xml"));
        close.MapGet("/archive/{version:int}", async (int year, int version, TradeClosing service, CancellationToken ct) =>
            Results.File(await service.Download(year, version, ct), "application/zip", $"CroLedger-{year}-v{version}.zip"));

        var profile = app.MapGroup("/api/tax/profile").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        profile.MapGet("", (BusinessDirectory directory, CancellationToken ct) => directory.History(ct));
        profile.MapPost("", (SaveTradeProfile input, BusinessDirectory directory, HttpContext http, BusinessClock clock,
            CancellationToken ct) => directory.SaveTrade(input, http.User.Identity!.Name!, clock, ct));

        var calendar = app.MapGroup("/api/tax/calendar/{year:int}").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        calendar.MapGet("", (int year, FlatRateTaxCalendar service, CancellationToken ct) => service.GetYear(year, ct));
        calendar.MapPost("/posd-deadline", (int year, ConfirmPosdDeadline input, FlatRateTaxCalendar service, HttpContext http,
            CancellationToken ct) => service.ConfirmDeadline(year, input, http.User.Identity!.Name!, ct));

        var contributions = app.MapGroup("/api/tax/contributions/{year:int}").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        contributions.MapGet("", (int year, FlatRateContributions service, CancellationToken ct) => service.GetYear(year, ct));
        contributions.MapPost("/preview", (int year, ContributionCalculation input, FlatRateContributions service, CancellationToken ct) =>
            service.Preview(year, input, ct));
        contributions.MapPost("/periods", (int year, SaveContributionPeriod input, FlatRateContributions service, HttpContext http,
            CancellationToken ct) => service.Save(year, input, http.User.Identity!.Name!, ct));

        var tax = app.MapGroup("/api/tax/flat-rate/{year:int}").RequireAuthorization(SessionEndpoints.AdministratorPolicy);
        var advances = tax.MapGroup("/advances");
        advances.MapGet("", (int year, FlatRateAdvances service, CancellationToken ct) => service.GetYear(year, ct));
        advances.MapPost("/{quarter:int}/assessment", (int year, int quarter, AdvanceAssessmentInput input, FlatRateAdvances service,
            HttpContext http, CancellationToken ct) => service.RecordAssessment(year, quarter, input, http.User.Identity!.Name!, ct));
        advances.MapPost("/{quarter:int}/payments", (int year, int quarter, FlatRateTaxPaymentInput input, FlatRateAdvances service,
            HttpContext http, CancellationToken ct) => service.RecordPayment(year, quarter, input, http.User.Identity!.Name!, ct));
        advances.MapPost("/{quarter:int}/payments/{id:guid}/correct", (int year, int quarter, Guid id, FlatRateTaxPaymentCorrectionInput input,
            FlatRateAdvances service, HttpContext http, CancellationToken ct) =>
                service.CorrectPayment(year, quarter, id, input, http.User.Identity!.Name!, ct));

        var settlement = tax.MapGroup("/settlement");
        settlement.MapGet("", (int year, FlatRateTaxPayments service, CancellationToken ct) => service.GetAnnual(year, ct));
        settlement.MapPost("/filing-review", (int year, ConfirmPosdFilingReview input, FlatRateTaxPayments service,
            HttpContext http, CancellationToken ct) => service.ConfirmFilingReview(year, input, http.User.Identity!.Name!, ct));
        settlement.MapPost("/{reportId:guid}/payments", (int year, Guid reportId, FlatRateTaxPaymentInput input,
            FlatRateTaxPayments service, HttpContext http, CancellationToken ct) =>
                service.RecordAnnual(year, reportId, input, http.User.Identity!.Name!, ct));
        settlement.MapPost("/{reportId:guid}/payments/{id:guid}/correct", (int year, Guid reportId, Guid id,
            FlatRateTaxPaymentCorrectionInput input, FlatRateTaxPayments service, HttpContext http, CancellationToken ct) =>
                service.CorrectAnnual(year, reportId, id, input, http.User.Identity!.Name!, ct));
        settlement.MapPost("/{reportId:guid}/credit", (int year, Guid reportId, ConfirmPosdCredit input,
            FlatRateTaxPayments service, HttpContext http, CancellationToken ct) =>
                service.ConfirmCredit(year, reportId, input, http.User.Identity!.Name!, ct));
        settlement.MapPost("/{reportId:guid}/credit/movements", (int year, Guid reportId, PosdCreditMovementInput input,
            FlatRateTaxPayments service, HttpContext http, CancellationToken ct) =>
                service.RecordCreditMovement(year, reportId, input, http.User.Identity!.Name!, ct));
        settlement.MapPost("/{reportId:guid}/credit/movements/{id:guid}/correct", (int year, Guid reportId, Guid id,
            FlatRateTaxPaymentCorrectionInput input, FlatRateTaxPayments service, HttpContext http, CancellationToken ct) =>
                service.CorrectCreditMovement(year, reportId, id, input, http.User.Identity!.Name!, ct));

        tax.MapGet("", (int year, FlatRateTaxReports reports, CancellationToken ct) => reports.GetYear(year, ct));
        tax.MapPost("/preview", (int year, FlatRateTaxFacts input, FlatRateTaxReports reports, CancellationToken ct) =>
            reports.Preview(year, input, ct));
        tax.MapPost("/reports", (int year, SavePosd input, FlatRateTaxReports reports, HttpContext http, CancellationToken ct) =>
            reports.Save(year, input, http.User.Identity!.Name!, ct));
        tax.MapGet("/reports/{id:guid}/trace", (int year, Guid id, FlatRateTaxReports reports, CancellationToken ct) =>
            reports.Trace(year, id, ct));
        tax.MapGet("/reports/{id:guid}/xml", async (int year, Guid id, FlatRateTaxReports reports, CancellationToken ct) =>
        {
            var file = await reports.Download(year, id, acknowledgement: false, ct);
            return Results.File(file.Content, "application/xml", file.Name);
        });
        tax.MapPost("/reports/{id:guid}/filing", (int year, Guid id, PosdFilingInput input, FlatRateTaxReports reports,
            HttpContext http, CancellationToken ct) => reports.RecordFiling(year, id, input, http.User.Identity!.Name!, ct));
        tax.MapGet("/reports/{id:guid}/filing", async (int year, Guid id, FlatRateTaxReports reports, CancellationToken ct) =>
        {
            var file = await reports.Download(year, id, acknowledgement: true, ct);
            return Results.File(file.Content, "application/octet-stream", file.Name);
        });
    }
}
