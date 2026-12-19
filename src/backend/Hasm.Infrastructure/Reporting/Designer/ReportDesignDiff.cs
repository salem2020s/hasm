using System.Globalization;

namespace Hasm.Infrastructure.Reporting.Designer;

public enum DesignChangeKind
{
    SchemaVersionChanged = 1, BaseDefinitionChanged, NameChanged,
    ColumnAdded, ColumnRemoved, ColumnMoved, ColumnRetitled, ColumnSubtotalChanged,
    FilterAdded, FilterRemoved, FilterChanged, FormulaAdded, FormulaRemoved, FormulaChanged,
    GroupByChanged, SortChanged, ChartChanged,
}

/// <summary>One structural change. <see cref="Subject"/> is the column key, filter name or formula name (empty for whole-body items). Before/After are neutral strings (null = absent).</summary>
public sealed record DesignChange(DesignChangeKind Kind, string Subject, string? Before, string? After);

public sealed record ReportDesignDiffResult(IReadOnlyList<DesignChange> Changes)
{
    public bool IsEmpty => Changes.Count == 0;
    public IReadOnlyList<DesignChange> Of(DesignChangeKind k) => Changes.Where(c => c.Kind == k).ToList();
}

/// <summary>B2-RPT-1 (ROADMAP 3.25 versions): pure read-only structural diff of two design bodies in a deterministic order (kind, then subject ordinal). Inputs are never mutated. Hash-equal bodies give an empty diff.</summary>
public static class ReportDesignDiff
{
    public static ReportDesignDiffResult Diff(ReportDesignBody a, ReportDesignBody b)
    {
        ArgumentNullException.ThrowIfNull(a); ArgumentNullException.ThrowIfNull(b);
        if (ReportDesignCodec.Sha256(ReportDesignCodec.Canonical(a)) == ReportDesignCodec.Sha256(ReportDesignCodec.Canonical(b))) return new([]);
        var c = new List<DesignChange>();
        if (a.SchemaVersion != b.SchemaVersion) c.Add(new(DesignChangeKind.SchemaVersionChanged, "", a.SchemaVersion.ToString(CultureInfo.InvariantCulture), b.SchemaVersion.ToString(CultureInfo.InvariantCulture)));
        if (!string.Equals(a.BaseDefinitionId, b.BaseDefinitionId, StringComparison.Ordinal)) c.Add(new(DesignChangeKind.BaseDefinitionChanged, "", a.BaseDefinitionId, b.BaseDefinitionId));
        if (a.NameAr != b.NameAr) c.Add(new(DesignChangeKind.NameChanged, "ar", a.NameAr, b.NameAr));
        if (a.NameEn != b.NameEn) c.Add(new(DesignChangeKind.NameChanged, "en", a.NameEn, b.NameEn));
        Columns(a, b, c); Filters(a, b, c); Formulas(a, b, c);
        var ga = string.Join(",", a.GroupBy ?? []); var gb = string.Join(",", b.GroupBy ?? []);
        if (!(a.GroupBy ?? []).SequenceEqual(b.GroupBy ?? [], StringComparer.Ordinal)) c.Add(new(DesignChangeKind.GroupByChanged, "", ga, gb));
        var sa = string.Join(",", (a.Sort ?? []).Select(s => s.Key + (s.Descending ? ":desc" : ":asc"))); var sb = string.Join(",", (b.Sort ?? []).Select(s => s.Key + (s.Descending ? ":desc" : ":asc")));
        if (!(a.Sort ?? []).Select(x => (x.Key, x.Descending)).SequenceEqual((b.Sort ?? []).Select(x => (x.Key, x.Descending)))) c.Add(new(DesignChangeKind.SortChanged, "", sa, sb));
        var ca = Chart(a.Chart); var cb = Chart(b.Chart);
        if (!ChartEqual(a.Chart, b.Chart)) c.Add(new(DesignChangeKind.ChartChanged, "", ca, cb));
        return new(c.OrderBy(x => x.Kind).ThenBy(x => x.Subject, StringComparer.Ordinal).ThenBy(x => x.Before, StringComparer.Ordinal).ToList());
    }

    /// <summary>Element-wise comparison: display strings are joined for output only, never compared (a title containing the separator cannot hide a change).</summary>
    private static bool ChartEqual(DesignChart? x, DesignChart? y) =>
        x is null || y is null ? x is null && y is null
        : x.Type == y.Type && x.Category == y.Category && x.Series.SequenceEqual(y.Series) && x.TitleAr == y.TitleAr && x.TitleEn == y.TitleEn;

    private static string? Chart(DesignChart? ch) => ch is null ? null : string.Join("|", ch.Type, ch.Category, string.Join(",", ch.Series), ch.TitleAr, ch.TitleEn);

    private static void Columns(ReportDesignBody a, ReportDesignBody b, List<DesignChange> c)
    {
        var ak = a.Columns.Select(x => x.Key).ToList(); var bk = b.Columns.Select(x => x.Key).ToList();
        foreach (var k in bk.Except(ak, StringComparer.Ordinal)) c.Add(new(DesignChangeKind.ColumnAdded, k, null, k));
        foreach (var k in ak.Except(bk, StringComparer.Ordinal)) c.Add(new(DesignChangeKind.ColumnRemoved, k, k, null));
        var commonA = ak.Where(k => bk.Contains(k, StringComparer.Ordinal)).ToList(); var commonB = bk.Where(k => ak.Contains(k, StringComparer.Ordinal)).ToList();
        foreach (var k in commonA)
        {
            var ia = commonA.IndexOf(k); var ib = commonB.IndexOf(k);
            if (ia != ib) c.Add(new(DesignChangeKind.ColumnMoved, k, ia.ToString(CultureInfo.InvariantCulture), ib.ToString(CultureInfo.InvariantCulture)));
            var ca = a.Columns.First(x => x.Key == k); var cb = b.Columns.First(x => x.Key == k);
            if (ca.TitleAr != cb.TitleAr || ca.TitleEn != cb.TitleEn) c.Add(new(DesignChangeKind.ColumnRetitled, k, $"{ca.TitleAr}|{ca.TitleEn}", $"{cb.TitleAr}|{cb.TitleEn}"));
            if (ca.Subtotal != cb.Subtotal) c.Add(new(DesignChangeKind.ColumnSubtotalChanged, k, ca.Subtotal.ToString(), cb.Subtotal.ToString()));
        }
    }

    private static void Filters(ReportDesignBody a, ReportDesignBody b, List<DesignChange> c)
    {
        var fa = a.Filters ?? new Dictionary<string, string>(); var fb = b.Filters ?? new Dictionary<string, string>();
        foreach (var (k, v) in fb) { if (!fa.TryGetValue(k, out var o)) c.Add(new(DesignChangeKind.FilterAdded, k, null, v)); else if (o != v) c.Add(new(DesignChangeKind.FilterChanged, k, o, v)); }
        foreach (var (k, v) in fa) if (!fb.ContainsKey(k)) c.Add(new(DesignChangeKind.FilterRemoved, k, v, null));
    }

    private static void Formulas(ReportDesignBody a, ReportDesignBody b, List<DesignChange> c)
    {
        var fa = (a.Formulas ?? []).ToDictionary(f => f.Name, StringComparer.Ordinal); var fb = (b.Formulas ?? []).ToDictionary(f => f.Name, StringComparer.Ordinal);
        string D(DesignFormula f) => $"{f.Expression}|{f.TitleAr}|{f.TitleEn}";
        foreach (var (k, v) in fb) { if (!fa.TryGetValue(k, out var o)) c.Add(new(DesignChangeKind.FormulaAdded, k, null, D(v))); else if (!(o.Expression == v.Expression && o.TitleAr == v.TitleAr && o.TitleEn == v.TitleEn)) c.Add(new(DesignChangeKind.FormulaChanged, k, D(o), D(v))); }
        foreach (var (k, v) in fa) if (!fb.ContainsKey(k)) c.Add(new(DesignChangeKind.FormulaRemoved, k, D(v), null));
    }
}
