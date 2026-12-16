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

    // R4 (review follow-up): the pin is stricter than "some redactor call is on the line": an exception detail (Message, ToString(), InnerException, StackTrace) on a stderr line must sit INSIDE a RedactText( call
    // that precedes it, so `LogRedactor.Redacted + ex.Message` or a second raw detail after a redacted one is flagged.
    [Fact]
    public void Every_exception_detail_on_an_admin_standard_error_line_follows_a_RedactText_call()
    {
        var detail = new Regex(@"\b(?:ex|e|exception|\w+Ex|\w+Exception)\.(?:Message|ToString\(\)|InnerException|StackTrace)\b");
        var offenders = new List<int>();
        var lines = AdminProgram().Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var l = lines[i];
            if (!l.Contains("Console.Error.Write") && !l.Contains("Console.Error.Write", StringComparison.Ordinal)) continue;
            foreach (Match m in detail.Matches(l))
            {
                var before = l[..m.Index];
                var open = before.LastIndexOf("RedactText(", StringComparison.Ordinal);
                if (open < 0 || before[open..].Count(c => c == '(') <= before[open..].Count(c => c == ')')) offenders.Add(i + 1);      // not inside an open RedactText( call
            }
        }
        Assert.True(offenders.Count == 0, "exception detail outside RedactText( on stderr at lines " + string.Join(",", offenders.Distinct()));
        // a multi-line stderr call is not hidden: no Console.Error.Write line may end in an open argument list
        var multi = lines.Select((l, i) => (l, n: i + 1)).Where(x => x.l.Contains("Console.Error.Write") && x.l.Count(c => c == '(') > x.l.Count(c => c == ')')).Select(x => x.n).ToList();
        Assert.True(multi.Count == 0, "multi-line stderr call at lines " + string.Join(",", multi));
    }

    [Theory]
    [InlineData("failed: Host=db.internal;Password=hunter2secret;Database=x")]
    [InlineData("bad config password=hunter2secret")]
    public void The_redactor_used_at_those_sites_removes_a_planted_credential(string message)
    {
        Assert.DoesNotContain("hunter2secret", LogRedactor.RedactText(message));
    }
}
