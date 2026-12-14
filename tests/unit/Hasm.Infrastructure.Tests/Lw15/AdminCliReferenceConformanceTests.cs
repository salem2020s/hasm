using System.Text.RegularExpressions;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// LW-M15 M-I: docs/admin-guide/cli-reference.md must list exactly the commands that the strict usage switch of Hasm.Admin accepts. Both sides are read as text; nothing is executed.
/// </summary>
public sealed class AdminCliReferenceConformanceTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    /// <summary>The command names of the arms of <c>var validUsage = command switch { ... _ =&gt; false }</c>: hyphenated lower-case string literals.</summary>
    internal static IReadOnlySet<string> CommandsOfUsageSwitch(string programSource)
    {
        var start = programSource.IndexOf("var validUsage = command switch", StringComparison.Ordinal);
        Assert.True(start >= 0, "the usage switch was not found in Hasm.Admin/Program.cs");
        var end = programSource.IndexOf("_ => false,", start, StringComparison.Ordinal);
        Assert.True(end > start, "the end of the usage switch was not found");
        var region = programSource[start..end];
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(region, "\"([a-z]+(?:-[a-z]+)+)\""))
        {
            // an arm is `"name" =>` or `"name" or "other"`: a literal that is only an argument value (such as "--lang") never matches because it starts with a hyphen
            set.Add(m.Groups[1].Value);
        }
        return set;
    }

    /// <summary>The first-cell commands of the tables of the reference: a row whose first cell is a single code span.</summary>
    internal static IReadOnlySet<string> CommandsOfReference(string markdown)
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var line in markdown.Split('\n'))
        {
            var m = Regex.Match(line.TrimEnd('\r'), "^\\| `([a-z]+(?:-[a-z]+)+)` \\|");
            if (m.Success) set.Add(m.Groups[1].Value);
        }
        return set;
    }

    [Fact]
    public void Every_accepted_command_has_a_row_and_every_row_is_an_accepted_command()
    {
        var root = RepoRoot();
        var code = CommandsOfUsageSwitch(File.ReadAllText(Path.Combine(root, "src", "backend", "Hasm.Admin", "Program.cs")));
        var doc = CommandsOfReference(File.ReadAllText(Path.Combine(root, "docs", "admin-guide", "cli-reference.md")));
        Assert.NotEmpty(code);
        var undocumented = code.Except(doc).ToList();
        var unknown = doc.Except(code).ToList();
        Assert.True(undocumented.Count == 0, "commands without a row: " + string.Join(", ", undocumented));
        Assert.True(unknown.Count == 0, "rows for commands the usage switch does not accept: " + string.Join(", ", unknown));
    }

    [Fact]
    public void Reference_contains_no_secret_looking_material()
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "admin-guide", "cli-reference.md"));
        Assert.DoesNotContain("BEGIN PRIVATE KEY", text, StringComparison.Ordinal);
        Assert.DoesNotContain("password=", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Host=", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Switch_parser_finds_arms_and_ignores_values()
    {
        const string source = "var validUsage = command switch\n{\n \"a-b\" or \"c-d\" => x,\n \"e-f\" => args[2] == \"--lang\" && args[2] is \"en\" or \"ar\",\n _ => false,\n};";
        Assert.Equal(new[] { "a-b", "c-d", "e-f" }, CommandsOfUsageSwitch(source).ToArray());
    }

    [Fact]
    public void Reference_parser_reads_only_command_rows()
    {
        const string md = "| Command | Synopsis |\n|---|---|\n| `x-y` | `x-y a` |\n| text | `not-a-row` |\n";
        Assert.Equal(new[] { "x-y" }, CommandsOfReference(md).ToArray());
    }
}
