using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>
/// N-6 (owner-approved correction of the designer I/O scan; review M-3): the SQL adapters of the designer live ONLY in Reporting/Designer/Sql/ (namespace unchanged). The original non-recursive scan
/// (ReportDesignerFormulaTests.No_floating_point_and_no_io_surface_in_the_designer_sources) stays unchanged. This recursive scan applies the ORIGINAL full forbidden list (without Npgsql) to the Sql/ files and the
/// original list INCLUDING Npgsql to every file outside Sql/ at any depth, plus the stricter I/O, process and reflection names, Math.Pow and floating point in every form (double, float, Double, Single, 1.5f, 2d, 1e3).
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
    private static readonly Regex FloatForm = new(@"\b(double|float|Double|Single)\b|(?<![\w.])\d+(\.\d+)?([eE][+-]?\d+)?[fFdD]\b|(?<![\w.])\d+(\.\d+)?[eE][+-]?\d+\b", RegexOptions.Compiled);

    internal static IReadOnlyList<string> Violations(IEnumerable<(string Rel, string Text)> files)
    {
        var bad = new List<string>();
        foreach (var (rel, text) in files)
        {
            if (!InSql(rel) && text.Contains("Npgsql", StringComparison.Ordinal)) bad.Add($"{rel}: Npgsql outside Designer/Sql");
            foreach (var t in Original.Concat(Stricter)) if (text.Contains(t, StringComparison.Ordinal)) bad.Add($"{rel}: {t}");
            if (FloatForm.IsMatch(StripComments(text))) bad.Add($"{rel}: floating point");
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
        foreach (var f in new[] { "double d;", "float f;", "var x = 1.5f;", "var x = 2d;", "var x = 1e3;", "var x = 3.0D;", "Single s;" })
            Assert.Contains(Violations([("Sql/New.cs", "class A { " + f + " }")]), v => v.EndsWith("floating point"));
        Assert.Empty(Violations([("Sql/New.cs", "class A { int x = 15; string s = \"1.5\"; decimal m = 1.5m; }")]));
    }
}
