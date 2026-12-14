using System.Text.RegularExpressions;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Source-level pins of the report designer endpoint wiring (LW-M6 integration, review M-1, L-2, L-10). The endpoint assembly cannot be referenced from this project, so the route file is read as text;
/// the HTTP behaviour itself needs a registered store and is covered with the store slice. A pin fails if the guard is removed.
/// </summary>
public sealed class ReportDesignerEndpointWiringScanTests
{
    private static string ApiFile(string name)
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "src", "backend", "Hasm.Api", "Company", name))) d = d.Parent;
        Assert.NotNull(d);
        return File.ReadAllText(Path.Combine(d!.FullName, "src", "backend", "Hasm.Api", "Company", name));
    }

    private static string Handler(string text, string name)
    {
        var start = text.IndexOf($"IResult> {name}(", StringComparison.Ordinal);
        Assert.True(start >= 0, name);
        var next = text.IndexOf("\n    private static", start + 10, StringComparison.Ordinal);
        return text[start..(next < 0 ? text.Length : next)];
    }

    [Fact]
    public void Run_passes_the_export_gate_and_is_audited_before_any_data_is_returned()
    {
        var run = Handler(ApiFile("ReportDesignerEndpoints.cs"), "Run");
        var gate = run.IndexOf("ExportGate>().TryEnter(", StringComparison.Ordinal);
        var run0 = run.IndexOf("svc.RunAsync(", StringComparison.Ordinal);
        var audit = run.IndexOf("AuditInlineDeliveryAsync(", StringComparison.Ordinal);
        var json = run.IndexOf("Results.Json(", StringComparison.Ordinal);
        Assert.True(gate >= 0 && run0 > gate, "admission control precedes the run");
        Assert.True(audit > run0 && json > audit, "the audit record is written before the response body is built");
        Assert.Contains("export_rate_limited", run);
        Assert.Contains("export_busy", run);
    }

    [Fact]
    public void Every_designer_read_route_refuses_unknown_query_parameters()
    {
        var text = ApiFile("ReportDesignerEndpoints.cs");
        foreach (var h in new[] { "Definitions", "List", "Get", "Run" })
            Assert.Matches(new Regex(@"Query\.(Count > 0|Keys\.Any)"), Handler(text, h));
    }

    [Fact]
    public void Cheque_report_state_names_cover_every_state_and_never_fall_back()
    {
        var text = ApiFile("ChequeReportEndpoints.cs");
        var line = text.Split('\n').Single(l => l.Contains("private static string StateName"));
        foreach (var s in Enum.GetNames<Hasm.Infrastructure.Ledger.ChequeState>()) Assert.Contains($"ChequeState.{s} =>", line);
        Assert.DoesNotContain("_ => \"endorsed\"", line);
        Assert.Contains("throw new InvalidOperationException", line);
    }

    [Fact]
    public void Every_designer_handler_authorizes_through_Authorize_before_anything_else_and_Get_parses_its_version_after_it()
    {
        var text = ApiFile("ReportDesignerEndpoints.cs");
        var handlers = new[] { "Definitions", "List", "Get", "Save", "NewVersion", "Share", "Disable", "Run", "Export" };
        // every static handler method of the file that takes an HttpContext and is mapped must be one of the nine and call Gate( or Authorize( FIRST
        foreach (var h in handlers)
        {
            var body = Handler(text, h);
            var gate = body.IndexOf("Gate(http", StringComparison.Ordinal);
            var auth = body.IndexOf("Authorize(http", StringComparison.Ordinal);
            var first = new[] { gate, auth }.Where(i => i >= 0).DefaultIfEmpty(-1).Min();
            Assert.True(first >= 0, $"{h} must authorize through Gate or Authorize");
            foreach (var later in new[] { "Query", "ReadBody(", "Enabled(", "format", "ResolveActor" }.Where(w => !(h is "Export" && w == "format")))
            {
                var at = body.IndexOf(later, StringComparison.Ordinal);
                // a use inside the Gate lambda is after the Gate( call, and the signature mention is before the first use of the gate: compare positions after the opening of the call
                Assert.True(at < 0 || at > first, $"{h}: '{later}' appears before the authorization");
            }
        }
        // the route table maps exactly these nine handlers
        Assert.Equal(9, Regex.Matches(text, @"g\.Map(Get|Post)\(").Count);
        // L-12: no bound query value of a non-string type in a handler signature (the framework would answer 400 before the permission)
        Assert.DoesNotMatch(new Regex(@"Task<IResult> \w+\([^)]*\b(int|int\?|bool|bool\?|DateOnly\??|Guid\?) \w+,"), text);
        Assert.Matches(new Regex(@"Query\[""version""\]"), Handler(text, "Get"));
    }
}
