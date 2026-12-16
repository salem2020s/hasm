using System.Globalization;

namespace Hasm.Infrastructure.PrintTemplates.Preview;

/// <summary>
/// B-3: SYNTHETIC sample data for the print preview. Every value is a constant of this file chosen from the NAME of the dictionary path (never read from a document, a database, a file or the clock), so the same dictionary and language
/// always give the same data. There is no real name, number or amount anywhere in it. Lists get a fixed small number of rows. Nothing here can reach real data: the class takes only a dictionary and a language flag.
/// </summary>
public static class PrintSampleData
{
    /// <summary>Rows generated for every list of the dictionary.</summary>
    public const int SampleRows = 3;

    private static readonly string[] AmountHints = ["total", "amount", "net", "tax", "gross", "debit", "credit", "price", "value", "balance", "cost"];

    private static bool Has(string name, string part) => name.Contains(part, StringComparison.Ordinal);

    /// <summary>The synthetic value of one path (the last segment decides the kind). <paramref name="row"/> is the 1-based row of a list field, 0 for a scalar.</summary>
    public static string Value(string path, bool arabic, int row = 0)
    {
        var name = path.Contains('.', StringComparison.Ordinal) ? path[(path.LastIndexOf('.') + 1)..] : path;
        if (path.StartsWith("barcode_ean13.", StringComparison.Ordinal)) return "5901234123457";
        if (path.StartsWith("barcode_code128.", StringComparison.Ordinal)) return "SAMPLE0001";
        if (name is "line_no" or "no" || (row > 0 && name.EndsWith("_no", StringComparison.Ordinal))) return (row == 0 ? 1 : row).ToString(CultureInfo.InvariantCulture);
        if (Has(name, "date")) return "2000-01-01";
        if (Has(name, "currency")) return "XXX";
        if (Has(name, "quantity") || name.EndsWith("_qty", StringComparison.Ordinal)) return row == 0 ? "10.00" : (10 * row).ToString("0.00", CultureInfo.InvariantCulture);
        if (AmountHints.Any(h => Has(name, h))) return row == 0 ? "1,234.50" : (100 * row).ToString("#,##0.00", CultureInfo.InvariantCulture);
        if (Has(name, "number") || Has(name, "reference")) return row == 0 ? "SAMPLE-0001" : $"SAMPLE-{row:0000}";
        if (Has(name, "status")) return arabic ? "عينة" : "Sample";
        return arabic ? (row == 0 ? "نص تجريبي" : $"نص تجريبي {row}") : (row == 0 ? "Sample text" : $"Sample text {row}");
    }

    /// <summary>Synthetic data for every scalar and every list field of <paramref name="dictionary"/>. A list is present with <see cref="SampleRows"/> rows so a template that iterates it always has data.</summary>
    public static PrintRenderData For(PrintDataDictionary dictionary, bool arabic)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        var scalars = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var path in dictionary.Scalars.Order(StringComparer.Ordinal)) scalars[path] = Value(path, arabic);
        var lists = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>(StringComparer.Ordinal);
        foreach (var (name, fields) in dictionary.Lists.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var rows = new List<IReadOnlyDictionary<string, string?>>(SampleRows);
            for (var r = 1; r <= SampleRows; r++)
            {
                var row = new Dictionary<string, string?>(StringComparer.Ordinal);
                foreach (var f in fields.Order(StringComparer.Ordinal)) row[f] = Value(f, arabic, r);
                rows.Add(row);
            }
            lists[name] = rows;
        }
        return new PrintRenderData(scalars, lists);
    }
}
