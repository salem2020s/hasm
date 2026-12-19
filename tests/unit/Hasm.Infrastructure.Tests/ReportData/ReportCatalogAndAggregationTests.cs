using System.Text;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

/// <summary>DATA-01..04: the cross-family report definition catalogue (ids, permissions, structure) and the aggregation export document.</summary>
public sealed class ReportCatalogAndAggregationTests
{
    [Fact]
    public void No_report_definition_id_collides_across_families_and_every_definition_is_structurally_valid()
    {
        Assert.Empty(ReportDefinitionCatalog.Problems());
        Assert.Equal(ReportDefinitionCatalog.Combined.Count, ReportDefinitionCatalog.Combined.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Report_definition_ids_are_a_pinned_contract()
    {
        var ids = ReportDefinitionCatalog.Families.ToDictionary(f => f.Name, f => f.Definitions.Select(d => d.Id).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(["balance-sheet", "cash-movement", "general-ledger", "profit-and-loss", "trading-account", "trial-balance"], ids["ledger"]);
        Assert.Equal(["branch-summary", "cost-center-summary", "tax-report"], ids["operational"]);
        Assert.Equal(["document-movement"], ids["document-movement"]);
        Assert.Equal(["daily-transactions"], ids["daily-transactions"]);
        Assert.Equal(["bank-reconciliation"], ids["bank-reconciliation"]);
        Assert.Equal(["numbering-continuity", "numbering-register"], ids["numbering"]);
        Assert.Equal(["tracking-balances", "tracking-expiry-register", "tracking-trace"], ids["tracking"]);
        Assert.Equal(["stock-valuation"], ids["stock"]);
        Assert.Equal(8, ids.Count);   // receivables, cheque and aggregation stay unregistered (permission decision)
    }

    [Fact]
    public void The_problem_detector_finds_a_collision_and_an_unknown_permission()
    {
        // mutation guard of the detector itself: the catalogue must report what it is built to report
        var def = ReportDefinitions.All[0];
        var broken = def with { ViewPermission = "company.nothing.view", Formats = ["csv", "docx"], Columns = [] };
        var fam = new ReportDefinitionFamily("x", [def, broken]);
        var probe = ProblemsOf([fam]);
        Assert.Contains(probe, p => p.StartsWith("id_collision:", StringComparison.Ordinal));
        Assert.Contains(probe, p => p.StartsWith("view_permission_unknown:", StringComparison.Ordinal));
        Assert.Contains(probe, p => p.StartsWith("columns_empty:", StringComparison.Ordinal));
        Assert.Contains(probe, p => p.StartsWith("format_invalid:", StringComparison.Ordinal));
    }

    private static IReadOnlyList<string> ProblemsOf(IReadOnlyList<ReportDefinitionFamily> families) => ReportDefinitionCatalog.ProblemsOf(families);

    // ---- aggregation export ----
    private static AggregationView View(bool partial = false) =>
        new("SAR", new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31),
        [new AggregationCompanyRow(Guid.Parse("00000000-0000-0000-0000-000000000002"), "SAR", 10m, 100m, 40m, 70m, false), new AggregationCompanyRow(Guid.Parse("00000000-0000-0000-0000-000000000001"), "SAR", -5m, 20m, 50m, -35m, partial)],
        5m, 120m, 90m, 35m, partial);

    private static async Task<List<ReportRow>> Collect(ReportDocument d) { var l = new List<ReportRow>(); await foreach (var r in d.Rows(CancellationToken.None)) l.Add(r); return l; }

    [Fact]
    public async Task Aggregation_document_has_one_row_per_company_and_a_total_equal_to_the_sum_never_mixing_currencies()
    {
        var doc = AggregationReportDocuments.Document(View());
        var rows = await Collect(doc);
        Assert.Equal((3L, 3), (doc.RowCount, rows.Count));
        Assert.All(rows, r => Assert.Equal(doc.Columns.Count, r.Cells.Count));
        Assert.Equal([ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Total], rows.Select(r => r.Kind));
        Assert.Equal(["00000000-0000-0000-0000-000000000001", "00000000-0000-0000-0000-000000000002"], rows.Take(2).Select(r => (string)r.Cells[0]!));   // deterministic order
        int Col(string k) => doc.Columns.ToList().FindIndex(c => c.Key == k);
        foreach (var k in new[] { "opening", "debit", "credit", "closing" })
            Assert.Equal(rows.Take(2).Sum(r => (decimal)r.Cells[Col(k)]!), (decimal)rows[2].Cells[Col(k)]!);
        Assert.Equal("SAR", doc.BaseCurrency);
        Assert.Empty(doc.Notices);
        Assert.Equal("aggregation-trial-balance", doc.ReportId);
    }

    [Fact]
    public async Task A_partial_scope_company_adds_the_notice_and_flags_the_total_and_csv_keeps_exact_decimals()
    {
        var doc = AggregationReportDocuments.Document(View(partial: true));
        Assert.Equal("partial_scope", Assert.Single(doc.Notices).Code);
        var rows = await Collect(doc);
        Assert.True((bool)rows[2].Cells[^1]!);
        using var ms = new MemoryStream();
        await new CsvReportRenderer().RenderAsync(doc, doc.Columns.Select((_, i) => i).ToList(), ms, default, "en");
        var csv = Encoding.UTF8.GetString(ms.ToArray());
        Assert.Contains("120", csv);
        Assert.Contains("00000000-0000-0000-0000-000000000001", csv);
    }

    [Fact]
    public async Task An_empty_view_still_yields_the_total_row_and_a_null_view_is_refused()
    {
        var empty = new AggregationView("SAR", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), [], 0m, 0m, 0m, 0m, false);
        var rows = await Collect(AggregationReportDocuments.Document(empty));
        Assert.Single(rows);
        Assert.Equal(ReportRowKind.Total, rows[0].Kind);
        Assert.Throws<ArgumentNullException>(() => AggregationReportDocuments.Document(null!));
    }
}
