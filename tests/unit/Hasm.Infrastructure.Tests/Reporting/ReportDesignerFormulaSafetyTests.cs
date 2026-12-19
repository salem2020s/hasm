using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>N2-T4: the designer formula grammar is closed and bounded: no unbounded evaluation, no strings, no member access, no calls outside the listed functions, no file/network/reflection reachable from the Designer sources.</summary>
public class ReportDesignerFormulaSafetyTests
{
    private sealed class Ctx(Dictionary<string, decimal?>? values = null) : IFormulaContext
    {
        public int Reads;
        public decimal? Value(string name) { Reads++; return values is not null && values.TryGetValue(name, out var v) ? v : null; }
        public decimal? Aggregate(string function, string name) { Reads++; return 1m; }
    }

    private static string? Parse(string? text, out FormulaNode? node) { var ok = FormulaParser.TryParse(text, out node, out var e); return ok ? null : e!.Code; }

    [Theory]
    [InlineData(null, "formula_empty")] [InlineData("", "formula_empty")] [InlineData("   ", "formula_empty")]
    public void Empty_is_refused(string? text, string code) => Assert.Equal(code, Parse(text, out _));

    [Fact] public void Length_boundary_is_500()
    {
        var ok = "1" + new string(' ', 498) + "2"; Assert.Equal(500, ok.Length);
        Assert.Null(Parse("1" + new string(' ', 497) + "+2", out _));
        Assert.Equal("formula_too_long", Parse(new string(' ', 500) + "1", out _));
    }

    [Fact] public void Node_limit_is_120()
    {
        Assert.Null(Parse(string.Join('+', Enumerable.Repeat("1", 60)), out _));    // 60 numbers + 59 operators = 119 nodes
        Assert.Equal("formula_too_complex", Parse(string.Join('+', Enumerable.Repeat("1", 130)), out _));
    }

    [Fact] public void Depth_limit_is_16()
    {
        Assert.Null(Parse(new string('(', 10) + "1" + new string(')', 10), out _));
        Assert.Equal("formula_too_deep", Parse(new string('(', 40) + "1" + new string(')', 40), out _));
        Assert.Equal("formula_too_deep", Parse(string.Concat(Enumerable.Repeat("abs(", 40)) + "1" + new string(')', 40), out _));
        Assert.Equal("formula_too_deep", Parse(new string('-', 60) + "1", out _));
    }

    [Theory]
    [InlineData("'a'")] [InlineData("\"a\"")] [InlineData("a;b")] [InlineData("`a`")] [InlineData("a\nb")] [InlineData("a‮b")] [InlineData("٣+1")]   // Arabic-Indic digit three
    [InlineData("a.b")] [InlineData("a[0]")] [InlineData("a{1}")] [InlineData("a=>b")] [InlineData("a&&b")] [InlineData("a||b")] [InlineData("a?b:c")] [InlineData("$a")] [InlineData("@a")] [InlineData("#a")] [InlineData("a%2")] [InlineData("a^2")] [InlineData("a!b")] [InlineData("a\\b")]
    public void Characters_outside_the_grammar_are_refused(string text) => Assert.NotNull(Parse(text, out _));

    [Theory]
    [InlineData("1.")] [InlineData(".5")] [InlineData("1..2")] [InlineData("1.2.3")] [InlineData("12345678901234567890123456789")] [InlineData("1e5")]
    public void Malformed_or_oversized_numbers_are_refused(string text) => Assert.NotNull(Parse(text, out _));

    [Fact] public void Name_longer_than_64_is_refused() => Assert.Equal("formula_name_too_long", Parse(new string('a', 65), out _));

    [Theory]
    [InlineData("system(1)")] [InlineData("eval(1)")] [InlineData("File(1)")] [InlineData("open(a)")] [InlineData("sqrt(4)")] [InlineData("pow(2,3)")] [InlineData("abs(1,2)")] [InlineData("round(a)")] [InlineData("round(a,11)")] [InlineData("round(a,-1)")] [InlineData("round(a,b)")] [InlineData("min()")] [InlineData("sum(1)")] [InlineData("if(a,1,2)")]
    public void Unlisted_functions_and_bad_arguments_never_type_check(string text)
    {
        var parse = Parse(text, out var node);
        if (parse is not null) return;   // refused by the parser
        var symbols = new Dictionary<string, FormulaSymbol> { ["a"] = new(Hasm.Infrastructure.Reporting.ReportColumnType.Integer, null), ["b"] = new(Hasm.Infrastructure.Reporting.ReportColumnType.Integer, null) };
        Assert.False(FormulaTypeChecker.TryCheck(node!, symbols, out _, out var err) && err is null, text);
    }

    [Fact] public void Division_by_zero_and_overflow_are_named_refusals_never_exceptions()
    {
        Assert.Null(Parse("1/0", out var div)); Assert.False(FormulaEvaluator.TryEvaluate(div!, new Ctx(), out _, out var e1)); Assert.Equal("formula_division_by_zero", e1!.Code);
        Assert.Null(Parse("1/(2-2)", out var div2)); Assert.False(FormulaEvaluator.TryEvaluate(div2!, new Ctx(), out _, out var e2)); Assert.Equal("formula_division_by_zero", e2!.Code);
        Assert.Null(Parse("a/0", out var div3)); Assert.False(FormulaEvaluator.TryEvaluate(div3!, new Ctx(), out _, out var e3)); Assert.Equal("formula_division_by_zero", e3!.Code);   // an absent numerator is no excuse
        var big = "9999999999999999999999999999";
        Assert.Null(Parse($"{big}*{big}", out var mul)); Assert.False(FormulaEvaluator.TryEvaluate(mul!, new Ctx(), out _, out var e4)); Assert.Equal("formula_overflow", e4!.Code);
        Assert.Null(Parse($"{big}+{big}+{big}+{big}+{big}+{big}+{big}+{big}+{big}", out var add)); Assert.False(FormulaEvaluator.TryEvaluate(add!, new Ctx(), out _, out var e5)); Assert.Equal("formula_overflow", e5!.Code);
    }

    [Fact] public void Evaluation_cost_is_bounded_by_the_node_limit()
    {
        // the worst accepted formula reads at most MaxNodes values: a tree walk, no loops, no recursion beyond MaxDepth
        var text = string.Join('+', Enumerable.Repeat("a", 59));
        Assert.Null(Parse(text, out var node)); var ctx = new Ctx(new() { ["a"] = 1m });
        Assert.True(FormulaEvaluator.TryEvaluate(node!, ctx, out var v, out _)); Assert.Equal(59m, v); Assert.True(ctx.Reads <= FormulaLimits.MaxNodes);
        var deep = "abs(" + "abs(" + "abs(" + "a" + ")))";
        Assert.Null(Parse(deep, out var n2)); var c2 = new Ctx(new() { ["a"] = -3m }); Assert.True(FormulaEvaluator.TryEvaluate(n2!, c2, out var v2, out _)); Assert.Equal(3m, v2); Assert.Equal(1, c2.Reads);
    }

    [Fact] public void Random_hostile_inputs_never_throw_and_always_terminate_quickly()
    {
        var rng = new Random(20261215); const string alphabet = "0123456789.+-*/(),<>=! abcxyz_ifrounmaxsvg\t'\";\\{}[]%^&|?:$@#`٣‮";
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 3000; i++)
        {
            var text = new string(Enumerable.Range(0, rng.Next(0, 80)).Select(_ => alphabet[rng.Next(alphabet.Length)]).ToArray());
            if (FormulaParser.TryParse(text, out var node, out var err))
            {
                Assert.Null(err); var ctx = new Ctx(new() { ["a"] = 1m, ["b"] = 2m, ["x"] = 3m });
                FormulaEvaluator.TryEvaluate(node!, ctx, out _, out _);   // must not throw
                Assert.True(ctx.Reads <= FormulaLimits.MaxNodes);
            }
            else Assert.StartsWith("formula_", err!.Code);
        }
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"took {sw.Elapsed}");
    }

    [Fact] public void Grammar_has_no_string_or_member_node_types()
    {
        var nodes = typeof(FormulaNode).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(FormulaNode))).Select(t => t.Name).Order().ToArray();
        Assert.Equal(["FormulaBinary", "FormulaCall", "FormulaCompare", "FormulaIf", "FormulaNegate", "FormulaNumber", "FormulaReference"], nodes);
    }

    [Fact] public void Designer_sources_reach_no_file_network_process_or_reflection_api()
    {
        var dir = FindDesignerDirectory();
        var banned = new[] { "System.IO", "File.", "Directory.", "HttpClient", "System.Net", "Socket", "Process.", "ProcessStartInfo", "System.Reflection", "Assembly.", "Activator.", "Type.GetType", "Environment.", "DllImport", "Marshal.", "AppDomain", "Console." };
        foreach (var file in Directory.GetFiles(dir, "*.cs"))
        {
            var text = File.ReadAllText(file);
            foreach (var b in banned) Assert.False(text.Contains(b, StringComparison.Ordinal), $"{Path.GetFileName(file)} mentions {b}");
        }
    }

    private static string FindDesignerDirectory()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "src", "backend", "Hasm.Infrastructure", "Reporting", "Designer");
            if (Directory.Exists(p)) return p;
        }
        throw new DirectoryNotFoundException("Designer source directory not found from " + AppContext.BaseDirectory);
    }
}
