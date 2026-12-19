namespace CroLedger.Application;

// Six-digit rows from NN 151/2024, as amended by NN 119/2026.
// Resource columns are code, first supported year, last verified year.
public static class Kpd
{
    private static readonly Dictionary<string, (int Start, int End)> Codes = Load();

    public static bool Valid(string? code, int year) =>
        code is not null && Codes.TryGetValue(code, out var period) && year >= period.Start && year <= period.End;

    private static Dictionary<string, (int, int)> Load()
    {
        using var source = typeof(Kpd).Assembly.GetManifestResourceStream("CroLedger.Application.Kpd.txt")!;
        using var reader = new StreamReader(source);
        var codes = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split(' ');
            codes.Add(parts[0], (int.Parse(parts[1]), int.Parse(parts[2])));
        }
        return codes;
    }
}
