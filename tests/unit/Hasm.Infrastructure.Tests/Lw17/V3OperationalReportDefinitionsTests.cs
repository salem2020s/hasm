using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Reporting;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw17;

/// <summary>
/// LW-V3 T-RPT-002: definition coverage of the operational reports (branch summary, cost-centre summary, tax report). The definitions are discovery metadata the Report Designer relies on, so each must be internally consistent
/// and its permissions must be REAL catalog codes (a typo would silently hide or over-expose a report). No new report, no tax inference, no registration change.
/// </summary>
public sealed class V3OperationalReportDefinitionsTests
{
    private static readonly HashSet<string> CatalogCodes = PermissionCatalog.Default.All.Select(x => x.Code).ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void The_three_operational_reports_have_unique_ids_that_do_not_collide_with_the_fixed_reports()
    {
        Assert.Equal(["branch-summary", "cost-center-summary", "tax-report"], OperationalReportDefinitions.All.Select(d => d.Id).ToArray());
        Assert.Equal(OperationalReportDefinitions.Combined.Count, OperationalReportDefinitions.Combined.Select(d => d.Id.ToLowerInvariant()).Distinct().Count());
        Assert.Equal(ReportDefinitions.All.Count + OperationalReportDefinitions.All.Count, OperationalReportDefinitions.Combined.Count);
        // the existing discovery list is untouched (appending would change an existing contract)
        Assert.DoesNotContain(ReportDefinitions.All, d => OperationalReportDefinitions.All.Any(o => o.Id == d.Id));
    }

    [Fact]
    public void Every_view_and_export_permission_is_a_real_catalog_code()
    {
        foreach (var d in OperationalReportDefinitions.All)
        {
            Assert.Contains(d.ViewPermission, CatalogCodes);
            Assert.Contains(d.ExportPermission, CatalogCodes);
        }
    }

    [Fact]
    public void The_ledger_based_reports_have_a_separate_export_permission_and_the_tax_report_has_none_by_contract()
    {
        foreach (var id in new[] { "branch-summary", "cost-center-summary" })
        {
            var d = OperationalReportDefinitions.Find(id)!;
            Assert.NotEqual(d.ViewPermission, d.ExportPermission);
        }
        var tax = OperationalReportDefinitions.Find("tax-report")!;
        Assert.Equal("company.tax.view", tax.ViewPermission);
        Assert.Equal(tax.ViewPermission, tax.ExportPermission);   // contract: no separate tax export code exists; the shared export gate still applies
    }

    [Fact]
    public void Every_report_requires_a_date_range_names_unique_parameters_and_has_bilingual_titles()
    {
        foreach (var d in OperationalReportDefinitions.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(d.TitleAr));
            Assert.False(string.IsNullOrWhiteSpace(d.TitleEn));
            Assert.Equal(d.Parameters.Count, d.Parameters.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count());
            Assert.True(d.Parameters.Single(p => p.Name == "from").Required);
            Assert.True(d.Parameters.Single(p => p.Name == "to").Required);
            Assert.All(d.Parameters.Where(p => p.Name is not ("from" or "to")), p => Assert.False(p.Required));   // scope filters are optional narrowing, never required
            Assert.All(d.Parameters, p => { Assert.False(string.IsNullOrWhiteSpace(p.TitleAr)); Assert.False(string.IsNullOrWhiteSpace(p.TitleEn)); });
        }
    }

    [Fact]
    public void Columns_are_unique_bilingual_and_formats_are_the_three_supported_ones_without_comparison_or_grouping()
    {
        foreach (var d in OperationalReportDefinitions.All)
        {
            Assert.NotEmpty(d.Columns);
            Assert.Equal(d.Columns.Count, d.Columns.Select(c => c.Key).Distinct(StringComparer.Ordinal).Count());
            Assert.All(d.Columns, c => { Assert.False(string.IsNullOrWhiteSpace(c.TitleAr)); Assert.False(string.IsNullOrWhiteSpace(c.TitleEn)); });
            Assert.Equal(["csv", "xlsx", "pdf"], d.Formats.ToArray());
            Assert.False(d.SupportsComparison);
            Assert.False(d.SupportsGrouping);
        }
    }

    [Fact]
    public void The_scope_parameters_match_what_each_engine_can_filter_by()
    {
        string[] Names(string id) => [.. OperationalReportDefinitions.Find(id)!.Parameters.Select(p => p.Name)];
        Assert.Equal(["from", "to", "branchId", "excludeClosing"], Names("branch-summary"));
        Assert.Equal(["from", "to", "branchId", "costCenterId", "excludeClosing"], Names("cost-center-summary"));
        Assert.Equal(["from", "to", "branchId", "docType"], Names("tax-report"));   // the tax report never offers closing-entry exclusion (no inferred tax)
    }

    [Fact]
    public void Find_is_case_insensitive_and_unknown_or_blank_ids_find_nothing()
    {
        Assert.Same(OperationalReportDefinitions.Find("tax-report"), OperationalReportDefinitions.Find("TAX-REPORT"));
        Assert.Null(OperationalReportDefinitions.Find("nope"));
        Assert.Null(OperationalReportDefinitions.Find(""));
        Assert.Null(OperationalReportDefinitions.Find(null));
        Assert.NotNull(OperationalReportDefinitions.Find(ReportDefinitions.All[0].Id));   // the combined registry also finds the fixed reports
    }
}
