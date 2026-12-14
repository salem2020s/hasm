using System.Globalization;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Reporting.Designer;

public sealed record DesignChartSeriesData(string Key, string TitleAr, string TitleEn, IReadOnlyList<decimal?> Values);
public sealed record DesignChartData(string Type, string? TitleAr, string? TitleEn, string CategoryKey, IReadOnlyList<string> Categories, IReadOnlyList<DesignChartSeriesData> Series);

/// <summary>The outcome of a design run: output columns and rows in the neutral report shape, the optional chart series, and how many base rows were read.</summary>
public sealed record DesignResult(IReadOnlyList<ReportColumn> Columns, IReadOnlyList<ReportRow> Rows, DesignChartData? Chart, long SourceRows);

/// <summary>
/// The in-memory post-processing of a base report's rows: select columns, group, sort, compute formulas, subtotals and chart series. It never touches the database or any resource: its only input is the already-authorized
/// <see cref="ReportDocument"/> the base producer returned for the running user. Only <c>Detail</c> rows of the base report are used (the base report's own totals are not carried; the designer computes its own).
/// Refusals are named codes (<c>report_too_large</c>, <c>design_stale_definition</c>, <c>design_mixed_currency</c>, <c>formula_division_by_zero</c>, <c>formula_overflow</c>, <c>chart_*</c>), never partial output.
/// </summary>
public static class ReportDesignEngine
{
    public const int DefaultMaxRows = 50_000;
    public const int MaxChartPoints = 500;
    private static readonly LocalizedText TotalLabel = new("الإجمالي", "Total");

    private sealed class W(object?[] cells, int index) { public object?[] Cells = cells; public int Index = index; public Dictionary<string, decimal?> F = new(StringComparer.Ordinal); }
    private sealed class Group { public List<W> Rows = []; public Dictionary<(string, string), decimal?> Cache = new(); }
    private sealed class Refusal(string code) : Exception(code) { public string Code { get; } = code; }

    private static ConfigResult<DesignResult> Conflict(string code) => ConfigResult<DesignResult>.Fail(ConfigStatus.Conflict, code);

    public static async Task<ConfigResult<DesignResult>> RunAsync(ValidatedDesign d, ReportDocument doc, int maxRows, CancellationToken ct = default)
    {
        var def = d.Definition;
        var docIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < doc.Columns.Count; i++) docIndex[doc.Columns[i].Key] = i;
        var baseTypes = def.Columns.ToDictionary(c => c.Key, c => c.Type, StringComparer.Ordinal);

        // every base column the design touches must exist in the produced document with the type the definition promises, otherwise the design is stale (fail closed, nothing partial)
        var needed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in d.Columns.Where(c => !c.IsFormula)) needed.Add(c.Key);
        foreach (var g in d.GroupBy) needed.Add(g);
        foreach (var s in d.Sort) if (baseTypes.ContainsKey(s.Key)) needed.Add(s.Key);
        foreach (var f in d.Formulas) foreach (var r in FormulaParser.References(f.Ast)) if (baseTypes.ContainsKey(r)) needed.Add(r);
        foreach (var k in needed.ToList()) if (baseTypes.TryGetValue(k, out var t) && t == ReportColumnType.Money && DesignMoneyDomains.CurrencyColumn(DesignMoneyDomains.For(def.Id, k)) is { } cc) needed.Add(cc);
        foreach (var k in needed)
            if (!docIndex.TryGetValue(k, out var ix) || !baseTypes.TryGetValue(k, out var bt) || doc.Columns[ix].Type != bt) return Conflict("design_stale_definition");

        if (doc.RowCount > maxRows) return Conflict("report_too_large");
        var rows = new List<W>();
        await foreach (var r in doc.Rows(ct).WithCancellation(ct))
        {
            if (r.Kind != ReportRowKind.Detail) continue;
            if (rows.Count >= maxRows) return Conflict("report_too_large");
            if (r.Cells.Count != doc.Columns.Count) return Conflict("design_stale_definition");
            rows.Add(new W([.. r.Cells], rows.Count));
        }

        try { return ConfigResult<DesignResult>.Ok(Process(d, doc, docIndex, baseTypes, rows)); }
        catch (Refusal e) { return Conflict(e.Code); }
        catch (FormulaException e) { return Conflict(e.Error.Code); }
        catch (OverflowException) { return Conflict("formula_overflow"); }
    }

    // ------------------------------------------------------------------------------------------------------------- values

    private static decimal? Num(object? v) => v switch
    {
        null => null,
        decimal x => x,
        int x => x,
        long x => x,
        short x => x,
        _ => throw new Refusal("design_stale_definition"),
    };

    private static int Compare(object? a, object? b)
    {
        if (a is null || b is null) return a is null ? (b is null ? 0 : 1) : -1;   // nulls last
        return (a, b) switch
        {
            (string x, string y) => string.CompareOrdinal(x, y),
            (DateOnly x, DateOnly y) => x.CompareTo(y),
            (bool x, bool y) => x.CompareTo(y),
            (LocalizedText x, LocalizedText y) => string.CompareOrdinal(x.En, y.En),
            _ => Num(a) is { } p && Num(b) is { } q ? p.CompareTo(q) : string.CompareOrdinal(Text(a), Text(b)),
        };
    }

    private static string Text(object? v) => v switch
    {
        null => "",
        string s => s,
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        LocalizedText t => t.En,
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };

    private static bool SameKey(W a, W b, IReadOnlyList<int> keyIdx, int levels)
    {
        for (var i = 0; i < levels; i++) if (Compare(a.Cells[keyIdx[i]], b.Cells[keyIdx[i]]) != 0) return false;
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------- processing

    private sealed class Ctx(Func<string, decimal?> value, Group group, Func<Group, string, string, decimal?> aggregate) : IFormulaContext
    {
        public decimal? Value(string name) => value(name);
        public decimal? Aggregate(string function, string name) => aggregate(group, function, name);
    }

    private static DesignResult Process(ValidatedDesign d, ReportDocument doc, Dictionary<string, int> docIndex, Dictionary<string, ReportColumnType> baseTypes, List<W> rows)
    {
        var def = d.Definition;
        var keyIdx = d.GroupBy.Select(k => docIndex[k]).ToList();
        var levels = keyIdx.Count;

        // 1. deterministic base order: group keys, then the base report's own order (stable)
        var ordered = rows.OrderBy(r => r, Comparer<W>.Create((a, b) =>
        {
            foreach (var ix in keyIdx) { var c = Compare(a.Cells[ix], b.Cells[ix]); if (c != 0) return c; }
            return a.Index.CompareTo(b.Index);
        })).ToList();

        // 2. innermost groups (the whole result when not grouped)
        var groups = new List<Group>();
        foreach (var r in ordered)
        {
            if (groups.Count == 0 || levels > 0 && !SameKey(groups[^1].Rows[0], r, keyIdx, levels)) groups.Add(new Group());
            groups[^1].Rows.Add(r);
        }
        var groupOf = new Dictionary<W, Group>();
        foreach (var g in groups) foreach (var r in g.Rows) groupOf[r] = g;

        // 3. formulas in order, each for all rows (so a later formula may aggregate an earlier one)
        var formulaDomains = d.Formulas.ToDictionary(f => f.Name, f => f.Domain, StringComparer.Ordinal);
        decimal? Cell(W r, string name) => formulaDomains.ContainsKey(name) ? r.F[name] : Num(r.Cells[docIndex[name]]);
        string? DomainOf(string name) => formulaDomains.TryGetValue(name, out var fd) ? fd : baseTypes.TryGetValue(name, out var bt) && bt == ReportColumnType.Money ? DesignMoneyDomains.For(def.Id, name) : null;
        decimal? Aggregate(Group g, string fn, string name)
        {
            if (g.Cache.TryGetValue((fn, name), out var hit)) return hit;
            var values = new List<decimal>();
            foreach (var r in g.Rows) if (Cell(r, name) is { } v) values.Add(v);
            if (DomainOf(name) is { } dom && DesignMoneyDomains.CurrencyColumn(dom) is { } ccol) EnsureOneCurrency(g.Rows.Where(r => Cell(r, name) is not null), docIndex[ccol]);
            decimal? result = fn switch
            {
                "count" => values.Count,
                "sum" => Sum(values),
                "avg" => values.Count == 0 ? null : Sum(values) / values.Count,
                "min" => values.Count == 0 ? null : values.Min(),
                _ => values.Count == 0 ? null : values.Max(),
            };
            g.Cache[(fn, name)] = result;
            return result;
        }
        foreach (var f in d.Formulas)
            foreach (var r in rows)
            {
                var ctx = new Ctx(n => Cell(r, n), groupOf[r], Aggregate);
                if (!FormulaEvaluator.TryEvaluate(f.Ast, ctx, out var v, out var err)) throw new Refusal(err!.Code);
                r.F[f.Name] = v;
            }

        // 4. design sort inside each innermost group (ungrouped: the whole result); base order breaks ties
        if (d.Sort.Count > 0)
            foreach (var g in groups)
                g.Rows = [.. g.Rows.OrderBy(r => r, Comparer<W>.Create((a, b) =>
                {
                    foreach (var s in d.Sort)
                    {
                        var c = formulaDomains.ContainsKey(s.Key) ? Compare(a.F[s.Key], b.F[s.Key]) : Compare(a.Cells[docIndex[s.Key]], b.Cells[docIndex[s.Key]]);
                        if (c != 0) return s.Descending ? -c : c;
                    }
                    return a.Index.CompareTo(b.Index);
                }))];

        // 5. output rows with subtotals and a grand total
        var columns = d.Columns.Select(c => new ReportColumn(c.Key, c.TitleAr, c.TitleEn, c.Type, c.Width, true)).ToList();
        object? OutCell(W r, DesignOutputColumn c) => c.IsFormula ? ToTyped(r.F[c.Key], c.Type) : r.Cells[docIndex[c.Key]];
        var subtotalCols = d.Columns.Select((c, i) => (c, i)).Where(x => x.c.Subtotal).ToList();
        var output = new List<ReportRow>();
        var level1 = new List<(string Category, object?[] Cells)>();

        object?[] SubtotalCells(List<W> set, int level, bool grand)
        {
            var cells = new object?[d.Columns.Count];
            for (var i = 0; i < d.Columns.Count; i++)
            {
                var c = d.Columns[i];
                if (!grand && level > 0 && !c.IsFormula && string.Equals(c.Key, d.GroupBy[level - 1], StringComparison.Ordinal)) { cells[i] = OutCell(set[0], c); continue; }
                if (!c.Subtotal) continue;
                var vals = set.Select(r => Num(OutCell(r, c))).Where(v => v.HasValue).Select(v => v!.Value).ToList();
                if (c.Domain is { } dom && DesignMoneyDomains.CurrencyColumn(dom) is { } ccol)
                {
                    var rowsWithValue = set.Where(r => Num(OutCell(r, c)) is not null).ToList();
                    if (!OneCurrency(rowsWithValue, docIndex[ccol])) { if (grand) continue; throw new Refusal("design_mixed_currency"); }
                }
                cells[i] = ToTyped(Sum(vals), c.Type);
            }
            var labelAt = d.Columns.Select((c, i) => (c, i)).FirstOrDefault(x => cells[x.i] is null && (x.c.Type is ReportColumnType.Text or ReportColumnType.Code) && !x.c.IsFormula);
            if (labelAt.c is not null) cells[labelAt.i] = TotalLabel;
            return cells;
        }

        if (levels == 0)
        {
            foreach (var r in groups.SelectMany(g => g.Rows)) output.Add(new ReportRow(ReportRowKind.Detail, 0, [.. d.Columns.Select(c => OutCell(r, c))]));
            if (subtotalCols.Count > 0 && rows.Count > 0) output.Add(new ReportRow(ReportRowKind.Total, 0, SubtotalCells(groups.SelectMany(g => g.Rows).ToList(), 0, true)));
        }
        else
        {
            // walk the detail rows in group order; after the last row of a level-L group emit its subtotal (deepest level first)
            var flatRows = groups.SelectMany(g => g.Rows).ToList();
            var start = new int[levels];
            for (var i = 0; i < flatRows.Count; i++)
            {
                output.Add(new ReportRow(ReportRowKind.Detail, 0, [.. d.Columns.Select(c => OutCell(flatRows[i], c))]));
                var last = i == flatRows.Count - 1;
                for (var lv = levels; lv >= 1; lv--)
                {
                    if (!(last || !SameKey(flatRows[i], flatRows[i + 1], keyIdx, lv))) continue;
                    var set = flatRows.GetRange(start[lv - 1], i - start[lv - 1] + 1);
                    if (subtotalCols.Count > 0)
                    {
                        var cells = SubtotalCells(set, lv, false);
                        output.Add(new ReportRow(ReportRowKind.Subtotal, lv, cells));
                        if (lv == 1) level1.Add((Text(set[0].Cells[keyIdx[0]]), cells));
                    }
                    else if (lv == 1) level1.Add((Text(set[0].Cells[keyIdx[0]]), []));
                    for (var l2 = lv; l2 <= levels; l2++) start[l2 - 1] = i + 1;
                }
            }
            if (subtotalCols.Count > 0 && flatRows.Count > 0) output.Add(new ReportRow(ReportRowKind.Total, 0, SubtotalCells(flatRows, 0, true)));
        }

        // an ungrouped chart plots detail rows: a money series in the rows' own currency must be of ONE currency
        if (d.Body.Chart is { } chart && levels == 0)
            foreach (var s in chart.Series)
            {
                var col = d.Columns.First(c => c.Key == s);
                if (col.Domain is { } dom && DesignMoneyDomains.CurrencyColumn(dom) is { } ccol && !OneCurrency(ordered.Where(r => Num(OutCell(r, col)) is not null), docIndex[ccol])) throw new Refusal("design_mixed_currency");
            }
        return new DesignResult(columns, output, BuildChart(d, columns, output, level1), rows.Count);
    }

    private static decimal Sum(List<decimal> values)
    {
        decimal s = 0m;
        foreach (var v in values) s = checked(s + v);
        return s;
    }

    private static bool OneCurrency(IEnumerable<W> rows, int currencyIndex)
    {
        string? first = null; var seen = false;
        foreach (var r in rows)
        {
            var c = r.Cells[currencyIndex] as string;
            if (!seen) { first = c; seen = true; } else if (!string.Equals(first, c, StringComparison.Ordinal)) return false;
        }
        return true;
    }

    private static void EnsureOneCurrency(IEnumerable<W> rows, int currencyIndex)
    {
        if (!OneCurrency(rows, currencyIndex)) throw new FormulaException("formula_mixed_currency");
    }

    private static object? ToTyped(decimal? v, ReportColumnType type)
    {
        if (v is null) return null;
        if (type != ReportColumnType.Integer) return v.Value;
        if (v.Value != decimal.Truncate(v.Value)) return v.Value;
        return (long)v.Value;
    }

    // ------------------------------------------------------------------------------------------------------------- chart

    private static DesignChartData? BuildChart(ValidatedDesign d, List<ReportColumn> columns, List<ReportRow> output, List<(string Category, object?[] Cells)> level1)
    {
        if (d.Body.Chart is not { } ch) return null;
        var colIndex = columns.Select((c, i) => (c.Key, i)).ToDictionary(x => x.Key, x => x.i, StringComparer.Ordinal);
        var cats = new List<string>();
        var series = ch.Series.Select(s => (Key: s, Values: new List<decimal?>())).ToList();
        if (d.GroupBy.Count > 0)
        {
            foreach (var (category, cells) in level1)
            {
                cats.Add(category);
                foreach (var s in series) s.Values.Add(cells.Length == 0 ? null : Num(cells[colIndex[s.Key]]));
            }
        }
        else
        {
            var detail = output.Where(r => r.Kind == ReportRowKind.Detail).ToList();
            foreach (var r in detail)
            {
                cats.Add(Text(r.Cells[colIndex[ch.Category]]));
                foreach (var s in series) s.Values.Add(Num(r.Cells[colIndex[s.Key]]));
            }
        }
        if (cats.Count > MaxChartPoints) throw new Refusal("chart_too_many_points");
        if (ch.Type == "pie" && series[0].Values.Any(v => v < 0)) throw new Refusal("chart_negative_value");
        return new DesignChartData(ch.Type, ch.TitleAr, ch.TitleEn, ch.Category, cats,
            [.. series.Select(s => { var c = d.Columns.First(x => x.Key == s.Key); return new DesignChartSeriesData(s.Key, c.TitleAr, c.TitleEn, s.Values); })]);
    }
}
