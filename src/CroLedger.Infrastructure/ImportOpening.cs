using System.Globalization;
using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record ImportAdjustment(string Identity, string MissingReason, HistoricalSettlement[] Settlements);

public sealed partial class ImportTransfer
{
    private static DateOnly On(ClifRow row, string field) =>
        DateOnly.ParseExact(row.Text(field), "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task StageOpenings(Guid application, DateOnly cutover, List<ClifRow> rows, List<EvidenceLink> links,
        ImportAdjustment[] adjustments, CancellationToken ct)
    {
        if (cutover.Year < 2000 || cutover > clock.Today || adjustments == null || adjustments.Length != rows.Count ||
            adjustments.Any(x => x == null || string.IsNullOrEmpty(x.Identity)) ||
            adjustments.DistinctBy(x => x.Identity).Count() != adjustments.Length) throw Invalid();
        await db.RequireOpenYear(cutover.Year, ct);
        var byId = adjustments.ToDictionary(a => a.Identity);
        var attached = links.Select(l => l.Identity).ToHashSet();
        foreach (var row in rows)
        {
            if (!byId.TryGetValue(row.Identity, out var item) || item.MissingReason is not { Length: <= 500 } ||
                (!attached.Contains(row.Identity) && string.IsNullOrWhiteSpace(item.MissingReason))) throw Invalid();
            if (row.Section == "openingBalances")
            {
                if (On(row, "date") != cutover || item.Settlements is not { Length: 0 }) throw Invalid();
                db.OpeningBalances.Add(new() { ApplicationId = application, Identity = row.Identity, Account = row.Text("account"),
                    Currency = row.Text("currency"), Amount = row.Amount("amount"), On = cutover });
                continue;
            }

            var issued = On(row, "issueDate");
            var paid = HistoricalSettlement.Paid(issued, cutover, row.Amount("total"), item.Settlements);
            if (row.Text("currency") is not ("EUR" or "GBP" or "USD")) throw Invalid();
            db.HistoricalInvoices.Add(new() { Id = Guid.CreateVersion7(), ApplicationId = application,
                Identity = row.Identity, Number = row.Text("number"), Issued = issued, Paid = paid,
                Customer = row.Text("customer"), Data = row.Data.GetRawText() });
        }
    }
}
