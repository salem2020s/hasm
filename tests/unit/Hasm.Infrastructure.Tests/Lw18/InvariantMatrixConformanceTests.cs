using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// LW-M18 M-B (T-QA-003): every evidence citation <c>DB|UT|API/File.cs::Method</c> in the invariants matrix must name an existing test file that contains that method name.
/// This pins the matrix to the source; it does not run the cited tests.
/// </summary>
public sealed class InvariantMatrixConformanceTests(ITestOutputHelper output)
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    private static readonly Dictionary<string, string> Prefixes = new()
    {
        ["DB"] = "tests/integration/Hasm.Database.IntegrationTests",
        ["UT"] = "tests/unit/Hasm.Infrastructure.Tests",
        ["API"] = "tests/integration/Hasm.Api.Tests",
    };

    [Fact]
    public void Every_cited_test_method_exists_in_its_file()
    {
        var root = RepoRoot();
        var doc = File.ReadAllText(Path.Combine(root, "docs", "evidence", "lw-batch1", "lw-m18", "T-QA-003-INVARIANTS-MATRIX.md"));
        var matches = Regex.Matches(doc, "`(DB|UT|API)/([A-Za-z0-9_]+\\.cs)::([A-Za-z0-9_]+)`");
        Assert.True(matches.Count >= 40, "expected at least 40 citations, found " + matches.Count);
        var missing = new List<string>();
        foreach (Match m in matches)
        {
            var path = Path.Combine(root, Prefixes[m.Groups[1].Value], m.Groups[2].Value);
            if (!File.Exists(path)) { missing.Add("file: " + m.Value); continue; }
            if (!Regex.IsMatch(File.ReadAllText(path), "\\b" + Regex.Escape(m.Groups[3].Value) + "\\b")) missing.Add("method: " + m.Value);
        }
        output.WriteLine("citations: " + matches.Count);
        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public void The_matrix_has_one_row_per_invariant_and_per_scenario()
    {
        var root = RepoRoot();
        var doc = File.ReadAllText(Path.Combine(root, "docs", "evidence", "lw-batch1", "lw-m18", "T-QA-003-INVARIANTS-MATRIX.md"));
        for (var i = 1; i <= 8; i++) Assert.Contains("| 19." + i + " |", doc);
        for (var i = 1; i <= 10; i++) Assert.Contains("| 21." + i + " ", doc);
    }
}
