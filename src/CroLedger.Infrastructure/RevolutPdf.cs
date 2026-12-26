using System.Globalization;
using System.Text.RegularExpressions;
using CroLedger.Domain;
using UglyToad.PdfPig;

namespace CroLedger.Infrastructure;

public sealed record StatementLine(int Page, DateOnly Date, string Currency, string Type, string Description,
    decimal Net, decimal? Balance, string? BankId = null, decimal? Amount = null, decimal? Fee = null,
    string? Reference = null, DateTimeOffset? Completed = null, string? OriginalCurrency = null, decimal? Total = null);
public sealed record StatementBalance(string Currency, decimal? Opening, decimal In, decimal Out, decimal? Closing);
public sealed record ParsedStatement(List<StatementLine> Lines, List<StatementBalance> Balances, int Skipped, DateOnly? From = null, DateOnly? To = null);

public static partial class RevolutPdf
{
    private static readonly string[] Months = ["sij", "velj", "ožu", "tra", "svi", "lip", "srp", "kol", "ruj", "lis", "stu", "pro"];
    [GeneratedRegex(@"^(\d{1,2})\s*(\p{L}{3,4})\.?\s*(\d{4})$")]
    private static partial Regex Day();
    [GeneratedRegex(@"^(-?)([£€$])([0-9]+\.[0-9]{2})$")]
    private static partial Regex MoneyCell();
    private static RuleViolation Invalid() => new("statementPdf");
    private static RuleViolation BalanceError() => new("statementBalance");

    private static decimal Value(string text, string currency)
    {
        var m = MoneyCell().Match(string.Concat(text.Where(c => !char.IsWhiteSpace(c))).Replace('−', '-'));
        if (!m.Success || Code(m.Groups[2].Value) != currency ||
            !decimal.TryParse(m.Groups[1].Value + m.Groups[3].Value, CultureInfo.InvariantCulture, out var value) ||
            !DoubleEntry.IsMoney(value)) throw Invalid();
        return value;
    }

    private static string Code(string symbol) => symbol switch
    {
        "£" => "GBP", "€" => "EUR", "$" => "USD", _ => throw Invalid()
    };

    public static ParsedStatement Read(byte[] original, CancellationToken ct)
    {
        if (original.Length > 1_000_000 || !original.AsSpan().StartsWith("%PDF-"u8)) throw Invalid();
        try
        {
            using var pdf = PdfDocument.Open(original);
            if (pdf.NumberOfPages is < 1 or > 100 || pdf.IsEncrypted) throw Invalid();
            var lines = new List<StatementLine>();
            var balances = new List<StatementBalance>();
            var currency = "";
            decimal? opening = null, income = null, expenses = null, closing = null;
            bool table = false;
            var first = 0;
            void Finish()
            {
                if (currency == "") return;
                if (!table || opening == null || income == null || expenses == null || closing == null)
                    throw Invalid();
                var part = lines.Skip(first).ToList();
                var running = closing.Value;
                DateOnly? later = null;
                foreach (var row in part)
                {
                    if (row.Balance != running || row.Date > later) throw BalanceError();
                    later = row.Date;
                    running -= row.Net;
                }
                if (running != opening || part.Sum(r => Math.Max(r.Net, 0)) != income ||
                    part.Sum(r => Math.Max(-r.Net, 0)) != expenses) throw BalanceError();
                balances.Add(new(currency, opening, income.Value, expenses.Value, closing));
            }

            foreach (var page in pdf.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                if (page.Width is < 590 or > 600 || page.Letters.Count > 50000) throw Invalid();
                foreach (var group in page.Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).OrderByDescending(l => l.Key))
                {
                    var letters = group.OrderBy(l => l.StartBaseLine.X).ToArray();
                    string Cell(int from, int to) => string.Concat(letters.Where(l => l.StartBaseLine.X >= from &&
                        l.StartBaseLine.X < to).Select(l => l.Value)).Trim();
                    var label = Cell(0, 110);
                    var cell = Cell(135, 315);
                    if (label == "Početni saldo")
                    {
                        Finish();
                        first = lines.Count;
                        currency = Code(Regex.Match(cell, "[£€$]").Value);
                        if (balances.Any(b => b.Currency == currency)) throw Invalid();
                        opening = Value(cell, currency);
                        income = expenses = closing = null;
                        table = false;
                        continue;
                    }
                    if (currency == "") continue;
                    if (!table)
                    {
                        if (label == "Prihodi") income = Value(cell, currency);
                        if (label == "Izdatci") expenses = Math.Abs(Value(cell, currency));
                        if (label == "Završni saldo") closing = Value(cell, currency);
                        if (label == "Datum: (UTC)" && Cell(315, 408) == "Izdatci" && Cell(408, 487) == "Prihodi" &&
                            Cell(487, 600) == "Saldo") table = true;
                        continue;
                    }
                    var date = Day().Match(label);
                    if (!date.Success)
                    {
                        if (label == "" && lines.Count > first && group.Key > 90 &&
                            cell.Length > 0 && Cell(487, 600) == "" && lines[^1].Page == page.Number &&
                            Cell(110, 150) == "" && lines[^1].Description.Length < 500)
                            lines[^1] = lines[^1] with { Description = lines[^1].Description + " " + cell };
                        continue;
                    }
                    var on = new DateOnly(int.Parse(date.Groups[3].Value), Array.IndexOf(Months, date.Groups[2].Value) + 1,
                        int.Parse(date.Groups[1].Value));
                    var type = Cell(110, 155);
                    var debit = Cell(330, 408);
                    var credit = Cell(408, 487);
                    if (type is not ("MOA" or "MOR" or "MOS" or "EXI" or "EXO" or "CAR" or "FEE" or "ATM") ||
                        (debit == "") == (credit == "") || lines.Count >= 3000) throw Invalid();
                    var net = debit == "" ? Value(credit, currency) : -Value(debit, currency);
                    if (net == 0) throw Invalid();
                    lines.Add(new(page.Number, on, currency, type, Cell(155, 330), net, Value(Cell(487, 600), currency),
                        Fee: type == "FEE" ? Math.Abs(net) : null));
                }
            }
            Finish();
            if (balances.Count == 0) throw Invalid();
            return new(lines, balances, 0);
        }
        catch (Exception ex) when (ex is not (RuleViolation or OperationCanceledException or OutOfMemoryException))
        {
            throw Invalid();
        }
    }
}
