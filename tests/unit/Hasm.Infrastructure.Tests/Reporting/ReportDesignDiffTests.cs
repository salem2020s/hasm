using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

public class ReportDesignDiffTests
{
    private static ReportDesignBody B(IReadOnlyList<DesignColumn>? cols = null, IReadOnlyDictionary<string, string>? filters = null, IReadOnlyList<DesignFormula>? formulas = null, IReadOnlyList<string>? group = null, IReadOnlyList<DesignSort>? sort = null, DesignChart? chart = null, string nameEn = "N") =>
        new(1, "trial_balance", "ن", nameEn, filters, cols ?? [new("a"), new("b"), new("c")], formulas, group, sort, chart);
    private static ReportDesignDiffResult D(ReportDesignBody a, ReportDesignBody b) => ReportDesignDiff.Diff(a, b);

    [Fact] public void Identical_bodies_empty() { Assert.True(D(B(), B()).IsEmpty); }
    [Fact] public void Hash_equal_filters_in_other_order_is_empty() { var x = B(filters: new Dictionary<string, string> { ["x"] = "1", ["y"] = "2" }); var y = B(filters: new Dictionary<string, string> { ["y"] = "2", ["x"] = "1" }); Assert.Equal(ReportDesignCodec.Canonical(x), ReportDesignCodec.Canonical(y)); Assert.True(D(x, y).IsEmpty); }
    [Fact] public void Column_added_and_removed() { var d = D(B(), B([new("a"), new("b"), new("d")])); Assert.Equal(["d"], d.Of(DesignChangeKind.ColumnAdded).Select(c => c.Subject)); Assert.Equal(["c"], d.Of(DesignChangeKind.ColumnRemoved).Select(c => c.Subject)); }
    [Fact] public void Column_moved() { var d = D(B(), B([new("b"), new("a"), new("c")])); Assert.Contains(d.Changes, c => c.Kind == DesignChangeKind.ColumnMoved && c.Subject == "a"); }
    [Fact] public void Removing_a_column_does_not_mark_the_rest_as_moved() { Assert.Empty(D(B(), B([new("b"), new("c")])).Of(DesignChangeKind.ColumnMoved)); }
    [Fact] public void Column_retitled() { var d = D(B(), B([new("a", TitleEn: "A!"), new("b"), new("c")])); Assert.Equal(["a"], d.Of(DesignChangeKind.ColumnRetitled).Select(c => c.Subject)); }
    [Fact] public void Subtotal_flag_changed() { var d = D(B(), B([new("a"), new("b", Subtotal: true), new("c")])); Assert.Equal(["b"], d.Of(DesignChangeKind.ColumnSubtotalChanged).Select(c => c.Subject)); }
    [Fact] public void Filters_added_removed_changed() { var d = D(B(filters: new Dictionary<string, string> { ["a"] = "1", ["b"] = "1" }), B(filters: new Dictionary<string, string> { ["b"] = "2", ["c"] = "1" })); Assert.Single(d.Of(DesignChangeKind.FilterAdded)); Assert.Single(d.Of(DesignChangeKind.FilterRemoved)); Assert.Single(d.Of(DesignChangeKind.FilterChanged)); }
    [Fact] public void Formulas_added_removed_changed() { var f1 = new DesignFormula("x", "س", "X", "a+1"); var d = D(B(formulas: [f1, new("y", "ص", "Y", "b")]), B(formulas: [f1 with { Expression = "a+2" }, new("z", "ع", "Z", "c")])); Assert.Single(d.Of(DesignChangeKind.FormulaAdded)); Assert.Single(d.Of(DesignChangeKind.FormulaRemoved)); Assert.Single(d.Of(DesignChangeKind.FormulaChanged)); }
    [Fact] public void Group_sort_chart_changes() { var d = D(B(), B(group: ["a"], sort: [new("a", true)], chart: new("bar", "a", ["b"]))); Assert.Single(d.Of(DesignChangeKind.GroupByChanged)); Assert.Single(d.Of(DesignChangeKind.SortChanged)); Assert.Single(d.Of(DesignChangeKind.ChartChanged)); }
    [Fact] public void Name_change_reported() { Assert.Single(D(B(), B(nameEn: "M")).Of(DesignChangeKind.NameChanged)); }
    [Fact]
    public void Added_and_removed_are_inverse()
    {
        var a = B(); var b = B([new("a"), new("d")], new Dictionary<string, string> { ["f"] = "1" }, [new("x", "س", "X", "a")]);
        var ab = D(a, b); var ba = D(b, a);
        foreach (var (add, rem) in new[] { (DesignChangeKind.ColumnAdded, DesignChangeKind.ColumnRemoved), (DesignChangeKind.FilterAdded, DesignChangeKind.FilterRemoved), (DesignChangeKind.FormulaAdded, DesignChangeKind.FormulaRemoved) })
        {
            Assert.Equal(ab.Of(add).Select(c => c.Subject), ba.Of(rem).Select(c => c.Subject)); Assert.Equal(ab.Of(rem).Select(c => c.Subject), ba.Of(add).Select(c => c.Subject));
        }
    }
    [Fact] public void Deterministic_and_does_not_mutate_inputs() { var a = B(); var b = B([new("z"), new("a")]); var ha = ReportDesignCodec.Canonical(a); var hb = ReportDesignCodec.Canonical(b); Assert.Equal(D(a, b).Changes, D(a, b).Changes); Assert.Equal(ha, ReportDesignCodec.Canonical(a)); Assert.Equal(hb, ReportDesignCodec.Canonical(b)); }
    [Fact] public void Charts_differing_only_across_the_old_join_separator_are_still_a_change() { var d = D(B(chart: new("bar", "a", ["b"], "x|y", "z")), B(chart: new("bar", "a", ["b"], "x", "y|z"))); Assert.Single(d.Of(DesignChangeKind.ChartChanged)); }
    [Fact] public void Formulas_differing_only_across_the_old_join_separator_are_still_a_change() { var d = D(B(formulas: [new("f", "c", "e", "a|b")]), B(formulas: [new("f", "b|c", "e", "a")])); Assert.Single(d.Of(DesignChangeKind.FormulaChanged)); }
    [Fact] public void Group_by_keys_containing_a_comma_are_compared_element_wise() { var d = D(B(group: ["a,b"]), B(group: ["a", "b"])); Assert.Single(d.Of(DesignChangeKind.GroupByChanged)); }
}
