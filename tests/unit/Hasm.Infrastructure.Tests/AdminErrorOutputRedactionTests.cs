using System.Text.RegularExpressions;
using Hasm.Infrastructure.Diagnostics;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C15: every Hasm.Admin line that writes an exception message to standard error passes it through the S1 redactor (a configuration or database exception can carry a connection string).</summary>
public sealed class AdminErrorOutputRedactionTests
{
    private static string AdminProgram()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        return File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Admin", "Program.cs"));
    }

    [Fact]
    public void No_admin_standard_error_line_prints_a_raw_exception_message()
    {
        var offenders = AdminProgram().Split('\n').Select((l, i) => (l, n: i + 1))
            .Where(x => x.l.Contains("Console.Error.Write") && Regex.IsMatch(x.l, @"\b\w+\.Message\b") && !x.l.Contains("RedactText(") && !x.l.Contains("LogRedactor."))
            .Select(x => x.n).ToList();
        Assert.True(offenders.Count == 0, "raw exception message on stderr at lines " + string.Join(",", offenders));
    }

    [Theory]
    [InlineData("failed: Host=db.internal;Password=hunter2secret;Database=x")]
    [InlineData("bad config password=hunter2secret")]
    public void The_redactor_used_at_those_sites_removes_a_planted_credential(string message)
    {
        Assert.DoesNotContain("hunter2secret", LogRedactor.RedactText(message));
    }
}
