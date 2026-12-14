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
}
