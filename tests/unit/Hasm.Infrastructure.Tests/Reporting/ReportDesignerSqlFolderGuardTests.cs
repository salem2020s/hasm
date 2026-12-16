namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>
/// N-6 (owner-approved correction of the designer I/O scan): the SQL adapters of the designer live ONLY in Reporting/Designer/Sql/ (namespace unchanged). The original
/// non-recursive scan (ReportDesignerFormulaTests.No_floating_point_and_no_io_surface_in_the_designer_sources) keeps covering the folder itself unchanged; this recursive scan
/// asserts Npgsql occurs only under Designer/Sql/ and that the Sql/ files reach no file, network, process, reflection or floating-point API.
/// </summary>
public class ReportDesignerSqlFolderGuardTests
{
    internal static readonly string[] ForbiddenInSql = ["System.IO", "File.", "Directory.", "HttpClient", "System.Net", "System.Reflection", "Assembly.", "Activator.", "Process.Start", "System.Diagnostics.Process", "ProcessStartInfo"];

    private static string Designer()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent;
        return Path.Combine(d!.FullName, "src", "backend", "Hasm.Infrastructure", "Reporting", "Designer");
    }

    private static string StripComments(string text) => string.Join('\n', text.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    private static bool InSql(string rel) => rel.StartsWith("Sql/", StringComparison.Ordinal);

    internal static IReadOnlyList<string> Violations(IEnumerable<(string Rel, string Text)> files)
    {
        var bad = new List<string>();
        foreach (var (rel, text) in files)
        {
            if (!InSql(rel)) { if (text.Contains("Npgsql", StringComparison.Ordinal)) bad.Add($"{rel}: Npgsql outside Designer/Sql"); continue; }
            foreach (var t in ForbiddenInSql) if (text.Contains(t, StringComparison.Ordinal)) bad.Add($"{rel}: {t}");
            if (System.Text.RegularExpressions.Regex.IsMatch(StripComments(text), @"\b(double|float|Double|Single)\b")) bad.Add($"{rel}: floating point");
        }
        return bad;
    }

    private static IEnumerable<(string, string)> Files() =>
        Directory.EnumerateFiles(Designer(), "*.cs", SearchOption.AllDirectories).Select(p => (Path.GetRelativePath(Designer(), p).Replace('\\', '/'), File.ReadAllText(p)));

    [Fact]
    public void Npgsql_occurs_only_under_Designer_Sql_and_the_Sql_files_reach_no_io_process_reflection_or_float_api()
    {
        var files = Files().ToList();
        Assert.Contains(files, f => f.Item1 == "Sql/SqlReportDesignStore.cs");
        Assert.DoesNotContain(files, f => f.Item1 == "SqlReportDesignStore.cs");
        Assert.Empty(Violations(files));
    }

    [Fact]
    public void Mutation_proof_npgsql_in_a_non_sql_file_or_an_io_use_in_a_sql_file_fails_the_scan()
    {
        var formula = Files().First(f => f.Item1 == "Formula.cs");
        Assert.Equal([$"Formula.cs: Npgsql outside Designer/Sql"], Violations([(formula.Item1, "using Npgsql;\n" + formula.Item2)]));
        Assert.Single(Violations([("Sql/New.cs", "class A { void M() => System.IO.File.ReadAllText(\"x\"); }")]), v => v.EndsWith("System.IO"));
        Assert.Single(Violations([("Sql/New.cs", "class A { double d; }")]), v => v.EndsWith("floating point"));
        Assert.Empty(Violations([("Sql/New.cs", "using Npgsql; class A { }")]));
    }
}
