using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class ReportDesignerFormulaTests
{
    private sealed class Ctx(Dictionary<string, decimal?> values) : IFormulaContext
    {
        public decimal? Value(string name) => values[name];
        public decimal? Aggregate(string function, string name) => function == "sum" ? values[name] * 2 : values[name];
    }

    private static readonly Dictionary<string, FormulaSymbol> Symbols = new()
    {
        ["a"] = new(ReportColumnType.Money, "base"), ["b"] = new(ReportColumnType.Money, "base"), ["n"] = new(ReportColumnType.Integer, null),
        ["x"] = new(ReportColumnType.Money, "row:currency"), ["y"] = new(ReportColumnType.Money, "base"), ["r"] = new(ReportColumnType.Rate, null), ["label"] = new(ReportColumnType.Text, null),
    };

    private static (decimal? Value, string? Error) Run(string text, Dictionary<string, decimal?>? values = null)
    {
        if (!FormulaParser.TryParse(text, out var ast, out var perr)) return (null, perr!.Code);
        if (!FormulaTypeChecker.TryCheck(ast!, Symbols, out _, out var terr)) return (null, terr!.Code);
        var ctx = new Ctx(values ?? new() { ["a"] = 10m, ["b"] = 4m, ["n"] = 3m, ["x"] = 1m, ["y"] = 2m, ["r"] = 1.5m });
        return FormulaEvaluator.TryEvaluate(ast!, ctx, out var v, out var eerr) ? (v, null) : (null, eerr!.Code);
    }

    [Fact]
    public void If_with_a_missing_operand_in_the_condition_is_null_never_the_else_branch()
    {
        var v = new Dictionary<string, decimal?> { ["a"] = null, ["b"] = 4m, ["n"] = 3m, ["x"] = 1m, ["y"] = 2m, ["r"] = 1.5m };
        Assert.Null(Run("if(a > 0, a, 0)", v).Value);
        Assert.Null(Run("if(b > a, 1, 2)", v).Value);
        Assert.Null(Run("if(a > 0, a, 0)", v).Error);
        Assert.Equal(1m, Run("if(b > 0, 1, 2)", v).Value);
    }

    [Theory]
    [InlineData("a + b", "14")]
    [InlineData("a - b * 2", "2")]
    [InlineData("(a - b) * 2", "12")]
    [InlineData("a / b", "2.5")]
    [InlineData("-a + 1", "-9")]
    [InlineData("round(a / 3, 2)", "3.33")]
    [InlineData("round(2.5, 0) + 0 * a", "3")]
    [InlineData("round(-2.5, 0) + 0 * a", "-3")]
    [InlineData("abs(b - a)", "6")]
    [InlineData("min(a, b)", "4")]
    [InlineData("max(a, b, 11)", "11")]
    [InlineData("if(a > b, a, b)", "10")]
    [InlineData("if(a = b, 1, 2) * a", "20")]
    [InlineData("0.1 * 3 + a * 0", "0.3")]
    public void Evaluates_exactly_in_decimal(string text, string expected) => Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), Run(text).Value);

    [Fact]
    public void Random_corpus_matches_an_independent_decimal_reference()
    {
        var rnd = new Random(20261213);
        string[] names = ["a", "b", "y"];
        var vals = new Dictionary<string, decimal?> { ["a"] = 12.3456m, ["b"] = -7.25m, ["y"] = 0.0001m, ["n"] = 3m, ["x"] = 1m, ["r"] = 1m };
        (string Text, decimal Value) Gen(int depth)
        {
            if (depth == 0 || rnd.Next(4) == 0)
            {
                if (rnd.Next(2) == 0) { var n = names[rnd.Next(names.Length)]; return (n, vals[n]!.Value); }
                var lit = Math.Round((decimal)rnd.Next(-5000, 5000) / 100m, 2);
                return (lit < 0 ? $"({lit.ToString(System.Globalization.CultureInfo.InvariantCulture)})".Replace("(-", "(0-") : lit.ToString(System.Globalization.CultureInfo.InvariantCulture), lit);
            }
            var (lt, lv) = Gen(depth - 1); var (rt, rv) = Gen(depth - 1);
            return rnd.Next(3) switch { 0 => ($"({lt} + {rt})", lv + rv), 1 => ($"({lt} - {rt})", lv - rv), _ => ($"({lt} * 1 + {rt} * 0)", lv) };
        }
        for (var i = 0; i < 300; i++)
        {
            var (text, expected) = Gen(4);
            if (text.Length > 400) continue;
            var (v, err) = Run(text, vals);
            // money * money is refused by design; a pure literal tree has no type, so only compare trees the checker accepts
            if (err is not null) { Assert.NotEqual("formula_syntax", err); continue; }
            Assert.Equal(expected, v);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_is_refused(string text) => Assert.Equal("formula_empty", Run(text).Error);

    [Fact]
    public void Hostile_inputs_are_refused_with_named_codes()
    {
        Assert.Equal("formula_too_long", Run(new string('1', 100_000)).Error);
        Assert.Equal("formula_too_long", Run("1+" + new string('1', 600)).Error);
        Assert.Equal("formula_too_deep", Run(new string('(', 200) + "1" + new string(')', 200)).Error);
        Assert.Equal("formula_too_deep", Run(string.Concat(Enumerable.Repeat("-", 100)) + "1").Error);
        Assert.Equal("formula_invalid_character", Run("٣ + 1").Error);          // Arabic-Indic digit
        Assert.Equal("formula_invalid_character", Run("1 ‮+ 2").Error);         // bidi override
        Assert.Equal("formula_invalid_character", Run("a; DROP TABLE x").Error);
        Assert.Equal("formula_invalid_character", Run("'x'").Error);
        Assert.Equal("formula_number_invalid", Run("a.b").Error);
        Assert.Equal("formula_number_invalid", Run("1" + new string('0', 30)).Error);
        Assert.Equal("formula_number_invalid", Run("1..2").Error);
        Assert.Equal("formula_unknown_function", Run("exec(1)").Error);
        Assert.Equal("formula_unknown_reference", Run("zzz + 1").Error);
        Assert.Equal("formula_type", Run("label + 1").Error);
        Assert.Equal("formula_syntax", Run("1 +").Error);
        Assert.Equal("formula_syntax", Run("a b").Error);
        Assert.Equal("formula_round_digits", Run("round(a, 11)").Error);
        Assert.Equal("formula_round_digits", Run("round(a, 1.5)").Error);
        Assert.Equal("formula_round_digits", Run("round(a, b)").Error);
        Assert.Equal("formula_too_complex", Run(string.Join("+", Enumerable.Repeat("1", 200))).Error);
    }

    [Fact]
    public void Division_by_zero_and_overflow_are_defined_refusals_not_exceptions()
    {
        Assert.Equal("formula_division_by_zero", Run("a / 0").Error);
        Assert.Equal("formula_division_by_zero", Run("a / (b - 4)").Error);
        Assert.Equal("formula_overflow", Run("7922816251426433759354395033 * 100 + a * 0").Error);
        Assert.Equal("formula_overflow", Run("a * 7922816251426433759354395033 * 7922816251426433759354395033").Error);
    }

    [Fact]
    public void A_missing_value_makes_the_result_absent_never_zero()
    {
        var v = new Dictionary<string, decimal?> { ["a"] = null, ["b"] = 4m, ["n"] = 1m, ["x"] = 1m, ["y"] = 1m, ["r"] = 1m };
        Assert.Null(Run("a + b", v).Value);
        Assert.Null(Run("a * 0", v).Value);
        Assert.Null(Run("if(a > 1, 1, 2)", v).Value);       // integration review L-3: a missing operand in the condition is null, not the else branch
    }

    [Fact]
    public void Currencies_are_never_mixed_and_money_is_not_multiplied()
    {
        Assert.Equal("formula_mixed_currency", Run("x + y").Error);          // row currency vs base
        Assert.Equal("formula_mixed_currency", Run("if(x > y, 1, 2)").Error);
        Assert.Equal("formula_mixed_currency", Run("x / y").Error);
        Assert.Equal("formula_type", Run("a * b").Error);
        Assert.Equal("formula_type", Run("a + n").Error);                    // money + integer
        Assert.Equal("formula_type", Run("n / a").Error);
        Assert.Null(Run("a / b").Error);                                      // ratio of one domain is a plain number
        Assert.Null(Run("a * r").Error);
        Assert.Null(Run("sum(a) / a").Error);
        Assert.Equal("formula_arity", Run("sum(sum(a))").Error);
    }

    [Fact]
    public void Result_types_follow_the_rules()
    {
        FormulaType T(string text) { Assert.True(FormulaParser.TryParse(text, out var ast, out _)); Assert.True(FormulaTypeChecker.TryCheck(ast!, Symbols, out var t, out var e), e?.Code); return t!; }
        Assert.Equal(ReportColumnType.Money, T("a + b").Type);
        Assert.Equal(ReportColumnType.Exact, T("a / b").Type);
        Assert.Equal(ReportColumnType.Integer, T("n * 2").Type);
        Assert.Equal(ReportColumnType.Exact, T("n / 2").Type);
        Assert.Equal(ReportColumnType.Integer, T("count(a)").Type);
        Assert.Equal(ReportColumnType.Money, T("sum(a)").Type);
        Assert.Equal(ReportColumnType.Exact, T("avg(n)").Type);
        Assert.Equal(ReportColumnType.Money, T("max(a)").Type);
        Assert.Equal(ReportColumnType.Money, T("max(a, b)").Type);
    }

    [Fact]
    public void The_same_text_always_gives_the_same_result()
    {
        var first = Run("round(a / 7, 6) * 3 + b").Value;
        for (var i = 0; i < 50; i++) Assert.Equal(first, Run("round(a / 7, 6) * 3 + b").Value);
    }

    [Fact]
    public void No_floating_point_and_no_io_surface_in_the_designer_sources()
    {
        var dir = Path.Combine(SrcRoot(), "Hasm.Infrastructure", "Reporting", "Designer");
        var files = Directory.GetFiles(dir, "*.cs");
        Assert.NotEmpty(files);
        string[] forbidden = ["Npgsql", "System.IO", "System.Reflection", "HttpClient", "Process.Start", "System.Diagnostics.Process", "System.Net", "Assembly.", "Activator.", "Type.GetType", "System.Linq.Expressions", "Microsoft.CodeAnalysis", "ILGenerator", "DynamicInvoke"];
        foreach (var f in files)
        {
            var text = File.ReadAllText(f);
            foreach (var bad in forbidden) Assert.False(text.Contains(bad, StringComparison.Ordinal), $"{Path.GetFileName(f)} contains {bad}");
            Assert.DoesNotMatch(@"\b(double|float|Double|Single)\b", StripComments(text));
            Assert.DoesNotContain("Math.Pow", text);
        }
    }

    private static string StripComments(string text) => string.Join('\n', text.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal) && !l.TrimStart().StartsWith("///", StringComparison.Ordinal)));

    internal static string SrcRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "src", "backend");
            if (Directory.Exists(candidate)) return candidate;
        }
        throw new DirectoryNotFoundException("src/backend not found");
    }
}
