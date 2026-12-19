using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>
/// N-6 (owner-approved correction of the designer I/O scan; review M-3): the SQL adapters of the designer live ONLY in Reporting/Designer/Sql/ (namespace unchanged). The original non-recursive scan
/// (ReportDesignerFormulaTests.No_floating_point_and_no_io_surface_in_the_designer_sources) stays unchanged. This recursive scan applies the ORIGINAL full forbidden list (without Npgsql) to the Sql/ files and the
/// original list INCLUDING Npgsql to every file outside Sql/ at any depth (names compared with whitespace around dots removed), plus the stricter I/O, process and reflection names, Math.Pow and the floating-point forms listed in FloatForm (type names, f/d suffixes, exponents, unsuffixed real literals, ToDouble/ToSingle, Math.Sqrt and kin, Half, MathF); a text scan cannot see a double produced through another API.
/// </summary>
public class ReportDesignerSqlFolderGuardTests
{
    /// <summary>Verbatim from ReportDesignerFormulaTests (minus Npgsql, which is the one thing Sql/ is for).</summary>
    internal static readonly string[] Original = ["System.IO", "System.Reflection", "HttpClient", "Process.Start", "System.Diagnostics.Process", "System.Net", "Assembly.", "Activator.", "Type.GetType", "System.Linq.Expressions", "Microsoft.CodeAnalysis", "ILGenerator", "DynamicInvoke", "Math.Pow"];
    internal static readonly string[] Stricter = ["File.", "Directory.", "Socket", "ProcessStartInfo", "DllImport", "Marshal.", "AppDomain", "Environment."];

    private static string Designer()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent;
        return Path.Combine(d!.FullName, "src", "backend", "Hasm.Infrastructure", "Reporting", "Designer");
    }

    private static string StripComments(string text) => string.Join('\n', text.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    private static bool InSql(string rel) => rel.StartsWith("Sql/", StringComparison.Ordinal);
    /// <summary>Floating point: type keywords and names, the f/d suffixes, exponent forms, UNSUFFIXED real literals (0.1 is a double; decimals need m), and the conversion/maths names that return double, single or half.</summary>
    private static readonly Regex FloatForm = new(@"\b(double|float|Double|Single|Half|MathF)\b|(?<![\w.])\d+(\.\d+)?([eE][+-]?\d+)?[fFdD]\b|(?<![\w.])\d+(\.\d+)?[eE][+-]?\d+\b|(?<![\w.])\d*\.\d+(?![\w.])|(?<![\w.])\d[\d_]*\.[\d_]+(?![\w.])|\b(BitConverter\.Int64BitsToDouble|NextDouble|TotalSeconds|TotalMilliseconds|TotalMinutes|TotalHours|TotalDays|Math\.PI|Math\.E)\b|\b(Convert|decimal|Decimal)\.To(Double|Single)\b|\.To(Double|Single)\(|\bMath\.(Sqrt|Sin|Cos|Tan|Atan\w*|Asin|Acos|Log\w*|Exp|Cbrt|Pow)\b", RegexOptions.Compiled);
    /// <summary>Names are compared with whitespace around dots removed (System . IO).</summary>
    private static string Squash(string t) => Regex.Replace(t, @"\s*\.\s*", ".");

    internal static IReadOnlyList<string> Violations(IEnumerable<(string Rel, string Text)> files)
    {
        var bad = new List<string>();
        foreach (var (rel, text) in files)
        {
            if (!InSql(rel) && (text.Contains("Npgsql", StringComparison.Ordinal) || Squash(GuardScan.CodeOnly(text)).Contains("Npgsql", StringComparison.Ordinal))) bad.Add($"{rel}: Npgsql outside Designer/Sql");
            var squashed = Squash(text); var decoded = Squash(GuardScan.CodeOnly(text));   // identifier escapes decoded by the lexer (review M-15)
            if (GuardScan.Lex(text) is var lxd && (lxd.IdentifierEscapes > 0 || lxd.FormatChars > 0)) bad.Add($"{rel}: identifier escape or invisible format character");
            if (GuardScan.Lex(text).Directives.Count > 0) bad.Add($"{rel}: preprocessor directive");
            foreach (var t in Original.Concat(Stricter)) if (text.Contains(t, StringComparison.Ordinal) || squashed.Contains(t, StringComparison.Ordinal) || decoded.Contains(t, StringComparison.Ordinal)) bad.Add($"{rel}: {t}");
            if (!InSql(rel) && squashed.Contains("Npgsql", StringComparison.Ordinal) && !bad.Contains($"{rel}: Npgsql outside Designer/Sql")) bad.Add($"{rel}: Npgsql outside Designer/Sql");
            if (FloatForm.IsMatch(GuardScan.CodeNoStrings(text))) bad.Add($"{rel}: floating point");
        }
        return bad;
    }

    private static IEnumerable<(string, string)> Files() =>
        Directory.EnumerateFiles(Designer(), "*.cs", SearchOption.AllDirectories).Select(p => (Path.GetRelativePath(Designer(), p).Replace('\\', '/'), File.ReadAllText(p)));

    [Fact]
    public void Npgsql_occurs_only_under_Designer_Sql_and_every_designer_file_at_any_depth_reaches_no_io_process_reflection_or_float_api()
    {
        var files = Files().ToList();
        Assert.Contains(files, f => f.Item1 == "Sql/SqlReportDesignStore.cs");
        Assert.DoesNotContain(files, f => f.Item1 == "SqlReportDesignStore.cs");
        Assert.Empty(Violations(files));
    }

    [Fact]
    public void Mutation_proof_each_evasion_form_fails_the_scan()
    {
        var formula = Files().First(f => f.Item1 == "Formula.cs");
        Assert.Equal(["Formula.cs: Npgsql outside Designer/Sql"], Violations([(formula.Item1, "using Npgsql;\n" + formula.Item2)]));
        Assert.Empty(Violations([("Sql/New.cs", "using Npgsql; class A { }")]));
        foreach (var form in new[] { "System.IO.File.ReadAllText(\"x\")", "new System.Net.Http.HttpClient()", "typeof(A).Assembly.GetTypes()", "System.Reflection.Assembly.Load(\"x\")", "Type.GetType(\"x\")", "d.DynamicInvoke()", "Math.Pow(2, 3)", "using System.Linq.Expressions;", "using Microsoft.CodeAnalysis;", "var g = ILGenerator", "Activator.CreateInstance(t)", "System.Diagnostics.Process.Start(\"x\")", "Process.Start(\"x\")" })
        {
            Assert.NotEmpty(Violations([("Sql/New.cs", "class A { void M() { var x = " + form + "; } }")]));
            Assert.NotEmpty(Violations([("Sub/Deep/New.cs", "class A { void M() { var x = " + form + "; } }")]));
        }
        Assert.NotEmpty(Violations([("Sub/New.cs", "class A { void M() => "+"\\u0053ystem.IO.File.Delete(\"x\"); }")]));
        foreach (var f in new[] { "dou\u00ADble d = 1;", "dou\u200Dble d = 1;", "fl\u2060oat d = 1;", "dou\\u00ADble d = 1;" })
            Assert.NotEmpty(Violations([("Sql/New.cs", "class A { " + f + " }")]));
        foreach (var f in new[] { "using Npg\u00ADsql;", "using Npg\u200Dsql;", "var x = System.I\u00ADO.File.ReadAllText(\"x\");" })
            Assert.NotEmpty(Violations([("Sub/New.cs", f)]));
        Assert.NotEmpty(Violations([("Sub/New.cs", "using Npg"+"\\u0073ql;")]));
        Assert.NotEmpty(Violations([("Sub/New.cs", "class A { void M() => System . IO . File . Delete(\"x\"); }")]));
        // review M-9: holes are code, char literals and nested/raw strings must not blank the code after them
        foreach (var f in new[] { "var s = $\"{(double)x}\";", "var s = $\"\"\"{(float)x}\"\"\";", "char q = '\"'; double d = 1; string s = \"x\";", "var s = $\"{x * 0.1}\";", "var s = $\"{\"a\" + (double)x}\";", "var s = $@\"{(Half)x}\";", "var d = decimal.ToDouble(m);", "var x = 1_000.5;", "var x = 1.0_1;", "var x = BitConverter.Int64BitsToDouble(1L);", "var x = new Random().NextDouble();", "var x = t.TotalSeconds;", "var x = Math.PI;", "\\u0044ouble d = 1;", "var x = (\\u0066loat)y;" })
            Assert.Contains(Violations([("Sql/New.cs", "class A { " + f + " }")]), v => v.EndsWith("floating point"));
        Assert.NotEmpty(Violations([("Sql/New.cs", "\n#region \"\nclass A { }\n#endregion \"")]));
        Assert.NotEmpty(Violations([("Sql/New.cs", "var a = @\"\"\"\"; double d = 1; var b = \"x\";")]));
        Assert.Empty(Violations([("Sql/New.cs", "class A { string s = $\"{x:0.00} 1.5 {y}\"; char c = '\"'; string t = \"0.1\"; }")]));
        foreach (var f in new[] { "double d;", "float f;", "var x = 1.5f;", "var x = 2d;", "var x = 1e3;", "var x = 3.0D;", "Single s;", "var x = 0.1;", "var x = .5;", "var x = Convert.ToDouble(d);", "var x = Math.Sqrt(2m);", "Half h;", "var x = MathF.PI;" })
            Assert.Contains(Violations([("Sql/New.cs", "class A { " + f + " }")]), v => v.EndsWith("floating point"));
        Assert.Empty(Violations([("Sql/New.cs", "class A { int x = 15; string s = \"1.5 // 0.1\"; decimal m = 1.5m; /* 0.1 */ var v = x.ToString(); }")]));
    }
}
