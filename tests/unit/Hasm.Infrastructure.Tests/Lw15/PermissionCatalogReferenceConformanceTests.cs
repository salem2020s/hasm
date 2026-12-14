using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>LW-M15 M-J: docs/api-reference/permissions.md must list every resource of <see cref="PermissionCatalog.Default"/> with its scope and its actions, and nothing else.</summary>
public sealed class PermissionCatalogReferenceConformanceTests
{
    private sealed record Row(string Resource, string Scope, string[] Actions);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    private static List<Row> ParseRows(string markdown)
    {
        var rows = new List<Row>();
        foreach (var raw in markdown.Split('\n'))
        {
            var m = Regex.Match(raw.TrimEnd('\r'), "^\\| `([a-z][a-z0-9.]*)` \\| ([a-z]+)(?: \\+cc)? \\| ([a-z, ]+) \\|");
            if (!m.Success) continue;
            rows.Add(new Row(m.Groups[1].Value, m.Groups[2].Value, [.. m.Groups[3].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)]));
        }
        return rows;
    }

    [Fact]
    public void Reference_matches_the_catalog_resource_for_resource()
    {
        var rows = ParseRows(File.ReadAllText(Path.Combine(RepoRoot(), "docs", "api-reference", "permissions.md")));
        Assert.NotEmpty(rows);
        var duplicates = rows.GroupBy(r => r.Resource).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.True(duplicates.Count == 0, "duplicate rows: " + string.Join(", ", duplicates));

        var catalog = PermissionCatalog.Default.Resources.ToDictionary(r => r.Key, StringComparer.Ordinal);
        var missing = catalog.Keys.Except(rows.Select(r => r.Resource)).Order(StringComparer.Ordinal).ToList();
        var unknown = rows.Select(r => r.Resource).Except(catalog.Keys).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "resources without a row: " + string.Join(", ", missing));
        Assert.True(unknown.Count == 0, "rows for resources not in the catalog: " + string.Join(", ", unknown));

        var wrong = new List<string>();
        foreach (var row in rows)
        {
            var res = catalog[row.Resource];
            var scope = res.Scope.ToString().ToLowerInvariant();
            var actions = res.Actions.Select(a => a.ToString().ToLowerInvariant()).Order(StringComparer.Ordinal).ToArray();
            if (row.Scope != scope) wrong.Add($"{row.Resource}: scope {row.Scope} != {scope}");
            if (!row.Actions.SequenceEqual(actions)) wrong.Add($"{row.Resource}: actions [{string.Join(",", row.Actions)}] != [{string.Join(",", actions)}]");
        }
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    [Fact]
    public void Cost_centre_marker_matches_the_catalog()
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "api-reference", "permissions.md"));
        foreach (var res in PermissionCatalog.Default.Resources)
        {
            var line = text.Split('\n').FirstOrDefault(l => l.StartsWith($"| `{res.Key}` |", StringComparison.Ordinal));
            Assert.NotNull(line);
            Assert.Equal(res.AcceptsCostCenter, line!.Contains(" +cc |", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Row_parser_reads_scope_marker_and_actions()
    {
        var rows = ParseRows("| `a.b` | branch +cc | view, create | note |\n| `c` | company | post | x |\n| text | y |\n");
        Assert.Equal(2, rows.Count);
        Assert.Equal("branch", rows[0].Scope);
        Assert.Equal(new[] { "create", "view" }, rows[0].Actions);
    }
}
