using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// LW-M15 M-J P2: every code in docs/api-reference/error-codes.md must appear as a string literal in src/backend/Hasm.Api or src/backend/Hasm.Infrastructure (document to code).
/// The reverse direction is REPORT-ONLY: the number of endpoint codes (the literal patterns <c>Error(NNN, "code")</c> and <c>error = "code"</c>) found in source and absent from the document is written to the test output
/// and is never a failure (see docs/evidence/lw-batch1/lw-m15/COVERAGE.md).
/// </summary>
public sealed class ErrorCodesReferenceConformanceTests(ITestOutputHelper output)
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    internal static List<string> CodesOfDocument(string markdown)
    {
        var codes = new List<string>();
        foreach (var raw in markdown.Split('\n'))
        {
            var m = Regex.Match(raw.TrimEnd('\r'), "^\\| `([a-z][a-z0-9_]*)` \\|");
            if (m.Success) codes.Add(m.Groups[1].Value);
        }
        return codes;
    }

    private static IEnumerable<string> SourceFiles(string root)
    {
        foreach (var sub in new[] { "Hasm.Api", "Hasm.Infrastructure" })
        {
            var dir = Path.Combine(root, "src", "backend", sub);
            foreach (var f in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(dir, f);
                if (rel.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) || rel.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
                yield return f;
            }
        }
    }

    [Fact]
    public void Every_documented_code_is_a_string_literal_in_the_source()
    {
        var root = RepoRoot();
        var doc = CodesOfDocument(File.ReadAllText(Path.Combine(root, "docs", "api-reference", "error-codes.md")));
        Assert.NotEmpty(doc);
        Assert.True(doc.Count == doc.Distinct(StringComparer.Ordinal).Count(), "duplicate rows in error-codes.md");
        var source = string.Join('\n', SourceFiles(root).Select(File.ReadAllText));
        var absent = doc.Where(c => !source.Contains("\"" + c + "\"", StringComparison.Ordinal)).ToList();
        Assert.True(absent.Count == 0, "documented codes that are no string literal in src/backend (stale row; regenerate docs/api-reference/error-codes.md with docs/evidence/lw-batch1/lw-m15/tools/gen-error-codes.js): " + string.Join(", ", absent));
    }

    [Fact]
    public void Coverage_of_endpoint_codes_is_reported_not_enforced()
    {
        var root = RepoRoot();
        var doc = CodesOfDocument(File.ReadAllText(Path.Combine(root, "docs", "api-reference", "error-codes.md"))).ToHashSet(StringComparer.Ordinal);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var f in SourceFiles(root).Where(p => p.Contains(Path.Combine("src", "backend", "Hasm.Api") + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(f);
            foreach (Match m in Regex.Matches(text, "\\bError\\(\\d{3}, \"([a-z0-9_]+)\"\\)")) found.Add(m.Groups[1].Value);
            foreach (Match m in Regex.Matches(text, "error = \"([a-z0-9_]+)\"")) found.Add(m.Groups[1].Value);
        }
        var missing = found.Where(c => !doc.Contains(c)).ToList();
        output.WriteLine($"COVERAGE error-codes: endpoint codes in source={found.Count}, documented={found.Count - missing.Count}, absent from the document={missing.Count}");
        foreach (var c in missing) output.WriteLine("  absent: " + c);
        Assert.True(found.Count > 0);
    }

    [Fact]
    public void Document_parser_reads_only_code_rows()
    {
        var codes = CodesOfDocument("| Code | S |\n|---|---|\n| `a_b` | 400 |\n| text | x |\n| `C` | y |\n");
        Assert.Equal(new[] { "a_b" }, codes.ToArray());
    }
}
