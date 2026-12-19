using System.Text.RegularExpressions;
using Hasm.Infrastructure.Diagnostics;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C15: every Hasm.Admin line that writes an exception message to standard error passes it through the S1 redactor (a configuration or database exception can carry a connection string).</summary>
public sealed class AdminErrorOutputRedactionTests
{
    private static IEnumerable<(string File, string[] Lines)> AdminSources()
    {
        var r = AppContext.BaseDirectory; while (r is not null && !Directory.Exists(Path.Combine(r, "src", "backend"))) r = Path.GetDirectoryName(r);
        Assert.NotNull(r);
        var sep = Path.DirectorySeparatorChar;
        foreach (var f in Directory.EnumerateFiles(Path.Combine(r!, "src", "backend", "Hasm.Admin"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")).Order(StringComparer.Ordinal))
            yield return (Path.GetFileName(f), File.ReadAllText(f).Split('\n'));
    }

    // Static, line-based pin (HONEST LIMITS): it cannot prove data flow. It detects, per file and line, (1) an exception detail (any `x.Message`, `.InnerException`, `.StackTrace`, `ex.ToString()`) on a line that writes to standard error
    // outside an open RedactText( call; (2) an exception variable interpolated or concatenated into a stderr line (`{ex}`, `+ ex`); (3) a detail ASSIGNED to a local on a line outside RedactText( whose local name is later written to stderr in the same file;
    // (4) a stderr write whose argument list is split over lines (refused: write it on one line); (5) a stderr TextWriter alias (`= Console.Error`, `Console.SetError`), which would hide the writes from this scan. What it does NOT detect: a detail
    // passed through a helper method, a log call, or an exception that escapes to the runtime. The durable fix is one central stderr writer that always redacts (follow-up).
    [Fact]
    public void Every_admin_standard_error_write_redacts_exception_details_or_is_refused_by_the_pin()
    {
        var detail = new Regex(@"\b\w+\.(?:Message|InnerException|StackTrace)\b|\b(?:ex|e|err|error|exception|\w+Ex|\w+Exception)\.ToString\(\)");
        var bare = new Regex(@"\{\s*(?:ex|e|err|exception|\w+Ex|\w+Exception)\s*\}|\+\s*(?:ex|e|err|exception|\w+Ex|\w+Exception)\b(?!\.)|\b(?:ex|e|err|exception|\w+Ex|\w+Exception)\s*\+");
        var assign = new Regex(@"\b(?:var|string)\s+(\w+)\s*=\s*[^;]*\b\w+\.(?:Message|InnerException|StackTrace)\b");
        var offenders = new List<string>();
        foreach (var (file, lines) in AdminSources())
        {
            var locals = new HashSet<string>();
            for (var i = 0; i < lines.Length; i++)
            {
                var l = lines[i];
                if (assign.Match(l) is { Success: true } am && !InsideRedact(l, l.IndexOf(am.Value, StringComparison.Ordinal) + am.Value.Length - 1)) locals.Add(am.Groups[1].Value);
                if (l.Contains("= Console.Error", StringComparison.Ordinal) || l.Contains("Console.SetError", StringComparison.Ordinal)) offenders.Add($"{file}:{i + 1} stderr alias");
                if (!l.Contains("Console.Error.Write", StringComparison.Ordinal)) continue;
                if (l.Count(c => c == '(') > l.Count(c => c == ')')) offenders.Add($"{file}:{i + 1} multi-line stderr call");
                foreach (Match m in detail.Matches(l)) if (!InsideRedact(l, m.Index)) offenders.Add($"{file}:{i + 1} raw detail");
                foreach (Match m in bare.Matches(l)) if (!InsideRedact(l, m.Index)) offenders.Add($"{file}:{i + 1} exception in text");
                foreach (var local in locals) if (Regex.IsMatch(l, @"\b" + Regex.Escape(local) + @"\b") && !InsideRedact(l, l.IndexOf(local, StringComparison.Ordinal))) offenders.Add($"{file}:{i + 1} unredacted local {local}");
            }
        }
        Assert.True(offenders.Count == 0, "unredacted exception output: " + string.Join("; ", offenders.Distinct()));
    }

    private static bool InsideRedact(string line, int index)
    {
        var before = line[..Math.Max(0, Math.Min(index, line.Length))];
        var open = before.LastIndexOf("RedactText(", StringComparison.Ordinal);
        return open >= 0 && before[open..].Count(c => c == '(') > before[open..].Count(c => c == ')');
    }

    [Theory]
    [InlineData("Console.Error.WriteLine(ex.Message);", true)]
    [InlineData("Console.Error.WriteLine($\"x {ex}\");", true)]
    [InlineData("Console.Error.WriteLine(\"x\" + ex);", true)]
    [InlineData("var m = ex.Message; Console.Error.WriteLine(m);", true)]
    [InlineData("Console.Error.WriteLine(LogRedactor.RedactText(ex.Message));", false)]
    [InlineData("var m = LogRedactor.RedactText(ex.Message); Console.Error.WriteLine(m);", false)]
    public void The_pin_logic_flags_the_probe_forms_it_claims_to_detect(string line, bool flagged)
    {
        var detail = new Regex(@"\b\w+\.(?:Message|InnerException|StackTrace)\b");
        var bare = new Regex(@"\{\s*ex\s*\}|\+\s*ex\b(?!\.)");
        var assign = new Regex(@"\b(?:var|string)\s+(\w+)\s*=\s*[^;]*\b\w+\.(?:Message)\b");
        var hit = detail.Matches(line).Any(m => !InsideRedact(line, m.Index)) || bare.Matches(line).Any(m => !InsideRedact(line, m.Index))
            || (assign.Match(line) is { Success: true } am && !InsideRedact(line, line.IndexOf(am.Value, StringComparison.Ordinal) + am.Value.Length - 1));
        Assert.Equal(flagged, hit);
    }

    [Theory]
    [InlineData("failed: Host=db.internal;Password=hunter2secret;Database=x")]
    [InlineData("bad config password=hunter2secret")]
    public void The_redactor_used_at_those_sites_removes_a_planted_credential(string message)
    {
        Assert.DoesNotContain("hunter2secret", LogRedactor.RedactText(message));
    }
}
