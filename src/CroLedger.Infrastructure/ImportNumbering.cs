using CroLedger.Application;
using CroLedger.Domain;
using Microsoft.EntityFrameworkCore;

namespace CroLedger.Infrastructure;

public sealed record SeriesPreview(int Year, string Series, int Previous, string? Mapped, bool CreatedSequence, SeriesChoice[] Choices);

public sealed partial class CroLedgerDb
{
    internal IQueryable<InvoiceSeriesMapping> ActiveMappings =>
        ImportSeries.Where(m => AppliedImports.Any(a => a.Id == m.ApplicationId));

    internal async Task<bool> Taken(int year, string number, CancellationToken ct) =>
        await ActiveAdjustments.AnyAsync(a => a.Kind == "credit" && a.Document == number.ToUpper(), ct) ||
        await ActiveHistory.AnyAsync(h => h.Issued.Year == year && h.Number == number, ct) ||
        await Invoices.AnyAsync(h => h.Number == number, ct) ||
        await TradeSales.AnyAsync(h => h.Year == year && h.Number == number, ct) ||
        await ElectronicInvoices.AnyAsync(h => h.Direction == OpenItemKind.Receivable &&
            h.IssueYear == year && h.Number == number, ct);
}

public sealed partial class ImportTransfer
{
    private async Task<SeriesPreview> Numbering(TaxpayerDetails owner, List<ClifRow> rows, CancellationToken ct)
    {
        var year = clock.Today.Year;
        var series = owner.Series;
        var current = await db.InvoiceSequences.Where(s => s.Year == year && s.Series == series)
            .Select(s => (int?)s.LastNumber).SingleOrDefaultAsync(ct);
        var previous = current ?? owner.FirstNumber - 1;
        var mapped = await db.ActiveMappings.Where(m => m.Year == year && m.Series == series)
            .Select(m => m.Suffix).FirstOrDefaultAsync(ct);
        mapped ??= await db.InvoiceSequences.Where(s => s.Year == year && s.Series == series)
            .Select(s => s.ManualSuffix).SingleOrDefaultAsync(ct);
        var numbers = rows.Where(r => r.Section == "invoices" && On(r, "issueDate").Year == year)
            .Select(r => r.Text("number")).ToList();
        numbers.AddRange(await db.ActiveHistory.Where(h => h.Issued.Year == year).Select(h => h.Number).ToListAsync(ct));
        var choices = HistoricalNumbering.Choices(year, series, previous, numbers, mapped ?? (current == null ? null : ""));
        return new(year, series, previous, mapped, current == null, choices.Where(c => current == null || c.Last > previous).ToArray());
    }

    private async Task MapSeries(Guid id, SeriesPreview state, string suffix, CancellationToken ct)
    {
        var choice = state.Choices.SingleOrDefault(c => c.Suffix == suffix) ?? throw Invalid();
        await db.RequireOpenYear(state.Year, ct);
        if (await db.Taken(state.Year, choice.Next, ct) ||
            await db.InvoiceSequences.AnyAsync(s => s.Year == state.Year && s.Series != state.Series &&
                s.ManualSuffix == suffix, ct) ||
            await db.ActiveMappings.AnyAsync(m => m.Year == state.Year && m.Series != state.Series &&
                m.Suffix == suffix && suffix != "", ct)) throw Conflict();
        var sequence = await db.InvoiceSequences.FindAsync([state.Year, state.Series], ct);
        if (sequence == null)
        {
            sequence = new() { Year = state.Year, Series = state.Series };
            db.InvoiceSequences.Add(sequence);
        }
        sequence.LastNumber = choice.Last;
        db.ImportSeries.Add(new() { ApplicationId = id, Year = state.Year, Series = state.Series, Suffix = suffix,
            Previous = state.Previous, Last = choice.Last });
    }
}
