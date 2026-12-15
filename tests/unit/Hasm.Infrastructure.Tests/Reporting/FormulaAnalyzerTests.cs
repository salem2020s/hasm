using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

public class FormulaAnalyzerTests
{
    private static FormulaAnalysis A(params (string N, string E)[] f) => FormulaAnalyzer.AnalyzeText(f);

    [Fact] public void Referenced_names_and_external_names() { var r = A(("x", "a + b"), ("y", "x * c")); Assert.True(r.Ok); Assert.Equal(["a", "b"], r.References["x"]); Assert.Equal(["a", "b", "c"], r.ExternalNames); }
    [Fact] public void Dependency_order_topological() { Assert.Equal(["x", "y", "z"], A(("z", "y+1"), ("y", "x+1"), ("x", "a")).EvaluationOrder); }
    [Fact] public void Self_reference_refused() { var r = A(("x", "x + 1")); Assert.Equal("formula_cycle", r.Code); Assert.Equal("x", r.Subject); }
    [Fact] public void Two_step_cycle_refused() { var r = A(("a1", "b1+1"), ("b1", "a1+1")); Assert.Equal("formula_cycle", r.Code); Assert.Equal("a1", r.Subject); }
    [Fact] public void Downstream_of_cycle_is_not_blamed() { var r = A(("down", "p+1"), ("p", "q+1"), ("q", "p+1")); Assert.Equal("formula_cycle", r.Code); Assert.Equal("p", r.Subject); }
    [Fact]
    public void Order_and_refusal_stable_under_permutation()
    {
        (string, string)[] ok = [("f1", "a"), ("f2", "f1+1"), ("f3", "f1+f2"), ("f4", "b"), ("f5", "f4*f3")];
        var baseOrder = A(ok).EvaluationOrder;
        var rnd = new Random(7);
        for (var i = 0; i < 25; i++) { var p = ok.OrderBy(_ => rnd.Next()).ToArray(); Assert.Equal(baseOrder, A(p).EvaluationOrder); }
        (string, string)[] bad = [("c1", "c2+1"), ("c2", "c3+1"), ("c3", "c1+1"), ("z", "a")];
        var baseBad = A(bad);
        for (var i = 0; i < 25; i++) { var p = bad.OrderBy(_ => rnd.Next()).ToArray(); var r = A(p); Assert.Equal(baseBad.Code, r.Code); Assert.Equal(baseBad.Subject, r.Subject); }
    }
    [Fact] public void Independent_formulas_sorted_by_name() { Assert.Equal(["a1", "b1", "c1"], A(("c1", "x"), ("a1", "y"), ("b1", "z")).EvaluationOrder); }
    [Fact] public void Duplicate_name_refused() { Assert.Equal("formula_duplicate_name", A(("x", "a"), ("x", "b")).Code); }
    [Fact] public void Parse_refusal_returns_parser_code() { var r = A(("x", "a +")); Assert.False(r.Ok); Assert.Equal("formula_syntax", r.Code); Assert.Equal("x", r.Subject); }

    private static FormulaNode Chain(int nodes) { FormulaNode n = new FormulaNumber(1m); for (var i = 1; i < nodes; i++) n = new FormulaNegate(n); return n; }
    [Fact] public void Node_budget_boundary() { Assert.Equal(FormulaLimits.MaxNodes, FormulaAnalyzer.NodeCount(Wide(FormulaLimits.MaxNodes))); Assert.True(FormulaAnalyzer.Analyze([new("x", Wide(FormulaLimits.MaxNodes))]).Ok); Assert.Equal("formula_too_complex", FormulaAnalyzer.Analyze([new("x", Wide(FormulaLimits.MaxNodes + 1))]).Code); }
    // a flat sum of n numbers has 2n-1 nodes; build exactly the requested count (odd count) by padding with a negate
    private static FormulaNode Wide(int nodes) => new FormulaCall("min", [.. Enumerable.Repeat<FormulaNode>(new FormulaNumber(1m), nodes - 1)]);
    [Fact] public void Depth_budget_boundary() { Assert.Equal(FormulaLimits.MaxDepth, FormulaAnalyzer.Depth(Chain(FormulaLimits.MaxDepth))); Assert.True(FormulaAnalyzer.Analyze([new("x", Chain(FormulaLimits.MaxDepth))]).Ok); Assert.Equal("formula_too_deep", FormulaAnalyzer.Analyze([new("x", Chain(FormulaLimits.MaxDepth + 1))]).Code); }
    [Fact] public void Budget_refusal_independent_of_declaration_order() { var bad1 = new FormulaDeclaration("b", Chain(FormulaLimits.MaxDepth + 1)); var bad2 = new FormulaDeclaration("a", Wide(FormulaLimits.MaxNodes + 1)); var x = FormulaAnalyzer.Analyze([bad1, bad2]); var y = FormulaAnalyzer.Analyze([bad2, bad1]); Assert.Equal((x.Code, x.Subject), (y.Code, y.Subject)); Assert.Equal("a", x.Subject); Assert.Equal("formula_too_complex", x.Code); }
    [Fact] public void Analyzer_uses_no_io_types()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent;
        var text = File.ReadAllText(Path.Combine(d!.FullName, "src/backend/Hasm.Infrastructure/Reporting/Designer/FormulaAnalyzer.cs"));
        foreach (var t in new[] { "System.IO", "File.", "HttpClient", "System.Net", "Socket", "Npgsql", "Process", "Task." }) Assert.DoesNotContain(t, text);
    }
}
