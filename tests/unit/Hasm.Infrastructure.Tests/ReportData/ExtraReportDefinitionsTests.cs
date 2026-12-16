using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Reports;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

/// <summary>B-1: metadata of the receivables, stock, cheque and aggregation reports. The existing catalogue and its tests are untouched; the lint is used here only as a read-only detector over the new lists.</summary>
public sealed class ExtraReportDefinitionsTests
{
    private static IReadOnlyList<ExtraReportEntry> Everything =>
        [.. ReceivablesReportDefinitions.All, .. StockReportDefinitions.All, .. ChequeAndAggregationReportDefinitions.All];

    private static IReadOnlyList<string> Lint(params ExtraReportEntry[] entries) =>
        ReportDefinitionCatalog.ProblemsOf([new ReportDefinitionFamily("probe", [.. entries.Select(e => e.Definition)])]);

    [Fact]
    public void Ids_are_pinned_unique_and_do_not_collide_with_the_existing_catalogue()
    {
        Assert.Equal(["receivables-ageing", "payables-ageing", "receivables-statement", "payables-statement", "receivables-open-items", "payables-open-items", "stock-valuation", "cheque-register", "aggregation-trial-balance"],
            Everything.Select(e => e.Definition.Id));
        Assert.Equal(Everything.Count, Everything.Select(e => e.Definition.Id).Distinct(StringComparer.Ordinal).Count());
        // the stock family is registered in the catalogue itself; every other B-1 id must not collide with any other family
        var others = ReportDefinitionCatalog.Families.Where(f => f.Name != StockReportDefinitions.Family).SelectMany(f => f.Definitions).Select(d => d.Id);
        Assert.Empty(Everything.Select(e => e.Definition.Id).Intersect(others, StringComparer.OrdinalIgnoreCase));
        Assert.Equal(["stock-valuation"], Everything.Select(e => e.Definition.Id).Intersect(ReportDefinitionCatalog.Combined.Select(d => d.Id), StringComparer.OrdinalIgnoreCase).ToArray());
    }

    [Fact]
    public void Columns_are_the_real_document_columns_with_unique_keys()
    {
        Assert.Same(StockValuationDocumentColumns, StockReportDefinitions.Find("stock-valuation")!.Definition.Columns);
        Assert.Same(ChequeReportDocuments.Columns, ChequeAndAggregationReportDefinitions.Find("cheque-register")!.Definition.Columns);
        Assert.Same(AggregationReportDocuments.Columns, ChequeAndAggregationReportDefinitions.Find("aggregation-trial-balance")!.Definition.Columns);
        Assert.Same(OpenItemsReportDocuments.Columns, ReceivablesReportDefinitions.Find("payables-open-items")!.Definition.Columns);
        Assert.Same(ReceivablesReportDocuments.StatementColumns, ReceivablesReportDefinitions.Find("receivables-statement")!.Definition.Columns);
        Assert.Equal(ReceivablesReportDocuments.AgeingColumns(AgeingBuckets.Default.UpperBoundsDays).Select(c => c.Key), ReceivablesReportDefinitions.Find("receivables-ageing")!.Definition.Columns.Select(c => c.Key));
        foreach (var e in Everything) Assert.Equal(e.Definition.Columns.Count, e.Definition.Columns.Select(c => c.Key).Distinct(StringComparer.Ordinal).Count());
    }

    private static IReadOnlyList<ReportColumn> StockValuationDocumentColumns => Hasm.Infrastructure.Inventory.StockValuationDocument.Columns;

    [Fact]
    public void Permissions_are_the_real_route_codes_and_none_is_borrowed()
    {
        var perms = PermissionCatalog.Default;
        foreach (var id in new[] { "receivables-ageing", "payables-ageing", "receivables-statement", "payables-statement", "receivables-open-items", "payables-open-items" })
            Assert.Equal(PermissionCatalog.Codes.ReceivablesView, ReceivablesReportDefinitions.Find(id)!.Definition.ViewPermission);
        var stock = StockReportDefinitions.Find("stock-valuation")!.Definition;
        Assert.Equal((PermissionCatalog.Codes.StockBalanceView, PermissionCatalog.Codes.StockBalanceExport), (stock.ViewPermission, stock.ExportPermission));
        Assert.Equal(PermissionCatalog.Codes.ChequesView, ChequeAndAggregationReportDefinitions.Find("cheque-register")!.Definition.ViewPermission);
        // every non-empty code is a registered one
        foreach (var d in Everything.Select(e => e.Definition))
        {
            if (d.ViewPermission.Length > 0) Assert.True(perms.TryGet(d.ViewPermission, out _), d.Id);
            if (d.ExportPermission.Length > 0) Assert.True(perms.TryGet(d.ExportPermission, out _), d.Id);
        }
        // no ledger code anywhere
        Assert.DoesNotContain(Everything, e => e.Definition.ViewPermission.StartsWith("company.ledgerreports", StringComparison.Ordinal) || e.Definition.ExportPermission.StartsWith("company.ledgerreports", StringComparison.Ordinal));
    }

    [Fact]
    public void Export_availability_is_explicit_and_view_only_families_have_no_export_code()
    {
        Assert.True(StockReportDefinitions.Find("stock-valuation")!.ExportAdvertisable);
        foreach (var id in new[] { "receivables-ageing", "payables-ageing" }) { var e = ReceivablesReportDefinitions.Find(id)!; Assert.True(e.Listable); Assert.False(e.ExportPermissionRegistered); Assert.False(e.ExportAdvertisable); }
        var cheque = ChequeAndAggregationReportDefinitions.Find("cheque-register")!;
        Assert.True(cheque.Listable); Assert.False(cheque.ExportAdvertisable); Assert.Equal("", cheque.Definition.ExportPermission);
        var agg = ChequeAndAggregationReportDefinitions.Find("aggregation-trial-balance")!;
        Assert.False(agg.ViewAuthorityVerified); Assert.False(agg.Listable); Assert.False(agg.ExportAdvertisable);
        Assert.Equal(ReportUnavailableReason.ViewAuthorityUnverified, agg.Unavailable);
        Assert.Equal(ReportUnavailableReason.SourceNotRegistered, ReceivablesReportDefinitions.Find("payables-statement")!.Unavailable);
        Assert.Equal(ReportUnavailableReason.NoRoute, ReceivablesReportDefinitions.Find("receivables-open-items")!.Unavailable);
        foreach (var e in Everything.Where(e => e.Unavailable != ReportUnavailableReason.None)) { Assert.False(e.Listable); Assert.False(e.ExportAdvertisable); }
    }

    [Fact]
    public void The_lint_honestly_flags_the_intentionally_unwired_view_only_entries_and_passes_the_stock_one()
    {
        Assert.Empty(Lint(StockReportDefinitions.All[0]));
        Assert.Contains(Lint(ChequeAndAggregationReportDefinitions.Find("cheque-register")!), p => p.StartsWith("export_permission_unknown:", StringComparison.Ordinal));
        Assert.Contains(Lint(ReceivablesReportDefinitions.Find("receivables-ageing")!), p => p.StartsWith("export_permission_unknown:", StringComparison.Ordinal));
        var agg = Lint(ChequeAndAggregationReportDefinitions.Find("aggregation-trial-balance")!);
        Assert.Contains(agg, p => p.StartsWith("view_permission_unknown:", StringComparison.Ordinal));
        Assert.Contains(agg, p => p.StartsWith("export_permission_unknown:", StringComparison.Ordinal));
        // but never a structural problem
        Assert.DoesNotContain(Lint(Everything.ToArray()), p => p.StartsWith("columns_empty", StringComparison.Ordinal) || p.StartsWith("parameters_empty", StringComparison.Ordinal)
            || p.StartsWith("column_duplicate", StringComparison.Ordinal) || p.StartsWith("parameter_duplicate", StringComparison.Ordinal) || p.StartsWith("id_collision", StringComparison.Ordinal));
        Assert.DoesNotContain(Lint(Everything.Where(e => e.Listable).ToArray()), p => !p.StartsWith("export_permission_unknown:", StringComparison.Ordinal));
    }

    [Fact]
    public void Parameters_are_unique_and_the_required_ones_match_the_routes()
    {
        foreach (var e in Everything) Assert.Equal(e.Definition.Parameters.Count, e.Definition.Parameters.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(["partyId", "currency", "from", "to"], ReceivablesReportDefinitions.Find("receivables-statement")!.Definition.Parameters.Where(p => p.Required).Select(p => p.Name));
        Assert.Empty(ReceivablesReportDefinitions.Find("receivables-ageing")!.Definition.Parameters.Where(p => p.Required));
        Assert.Equal(["from", "to"], ChequeAndAggregationReportDefinitions.Find("aggregation-trial-balance")!.Definition.Parameters.Select(p => p.Name));
    }

    // ---- detector branches (the catalogue is read-only here; mutated copies of a valid definition) ----
    private static IReadOnlyList<string> Probe(Func<ReportDefinition, ReportDefinition> mutate)
    {
        var good = StockReportDefinitions.All[0].Definition;
        return ReportDefinitionCatalog.ProblemsOf([new ReportDefinitionFamily("probe", [mutate(good)])]);
    }

    [Fact]
    public void Detector_branches_fire_for_mutated_definitions()
    {
        Assert.Empty(Probe(d => d));
        Assert.Contains(Probe(d => d with { Parameters = [] }), p => p.StartsWith("parameters_empty:", StringComparison.Ordinal));
        Assert.Contains(Probe(d => d with { Parameters = [d.Parameters[0], d.Parameters[0]] }), p => p.StartsWith("parameter_duplicate:", StringComparison.Ordinal));
        Assert.Contains(Probe(d => d with { Columns = [d.Columns[0], d.Columns[0]] }), p => p.StartsWith("column_duplicate:", StringComparison.Ordinal));
        Assert.Contains(Probe(d => d with { AlsoRequiresView = "company.cheques.view|company.nothing.view" }), p => p.StartsWith("second_permission_unknown:", StringComparison.Ordinal));
        Assert.Contains(Probe(d => d with { AlsoRequiresView = "" }), p => p.StartsWith("second_permission_empty:", StringComparison.Ordinal));
        Assert.Contains(Probe(d => d with { AlsoRequiresView = " | " }), p => p.StartsWith("second_permission_empty:", StringComparison.Ordinal));
        Assert.Contains(Probe(d => d with { ExportPermission = "company.nothing.export" }), p => p.StartsWith("export_permission_unknown:", StringComparison.Ordinal));
        Assert.Contains(Probe(d => d with { ExportPermission = "" }), p => p.StartsWith("export_permission_unknown:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_second_permission_alternative_is_denied_when_empty_and_allowed_when_any_one_is_held()
    {
        var d = StockReportDefinitions.All[0].Definition;
        Assert.False(await (d with { AlsoRequiresView = "" }).AlsoAllowedAsync(_ => Task.FromResult(true)));
        Assert.True(await (d with { AlsoRequiresView = "a|b" }).AlsoAllowedAsync(c => Task.FromResult(c == "b")));
        Assert.False(await (d with { AlsoRequiresView = "a|b" }).AlsoAllowedAsync(_ => Task.FromResult(false)));
    }

    // ---- open items builder: scoped assertions only (the old export tests are not in this base) ----
    private static OpenItem Item(string num, decimal amount, decimal allocated, string cur = "SAR", DateOnly? due = null) =>
        new(Guid.NewGuid(), "invoice", num, Guid.Parse("00000000-0000-0000-0000-0000000000aa"), Guid.NewGuid(), cur, new DateOnly(2026, 1, 1), due, amount, allocated);

    [Fact]
    public async Task Open_items_builder_prints_the_given_date_but_applies_no_filter_and_matches_its_columns()
    {
        var today = new DateOnly(2026, 12, 16);
        var items = new[] { Item("A", 100.125m, 0m), Item("B", 50m, 50m), Item("C", 10m, 0m, "USD") };
        var doc = OpenItemsReportDocuments.Build(ReceivablesReadService.Receivable, today, items, partyId: Guid.NewGuid(), branchId: Guid.NewGuid());
        var rows = new List<ReportRow>();
        await foreach (var r in doc.Rows(CancellationToken.None)) rows.Add(r);
        Assert.Equal("receivables-open-items", doc.ReportId);
        Assert.Equal("2026-12-16", doc.Header.Single().Value);
        // the party and branch passed are only printed in the summary; the fully-allocated item is the only one dropped, the other party/branch items remain
        Assert.Equal(2, rows.Count(r => r.Kind == ReportRowKind.Detail));
        Assert.Equal(2, rows.Count(r => r.Kind == ReportRowKind.Total));
        Assert.All(rows, r => Assert.Equal(doc.Columns.Count, r.Cells.Count));
        Assert.Equal(100.125m, rows.First(r => r.Kind == ReportRowKind.Total).Cells[8]);
    }

    [Fact]
    public void Open_items_builder_fails_closed_on_a_broken_item_and_an_unknown_kind()
    {
        var today = new DateOnly(2026, 12, 16);
        Assert.Equal(OpenItemRules.AllocationExceedsAmount, Assert.Throws<InvalidOperationException>(() => OpenItemsReportDocuments.Build(ReceivablesReadService.Payable, today, [Item("A", 10m, 20m)])).Message);
        Assert.Throws<ArgumentException>(() => OpenItemsReportDocuments.Build("other", today, []));
        Assert.Equal("payables-open-items", OpenItemsReportDocuments.Build(ReceivablesReadService.Payable, today, []).ReportId);
    }
}
