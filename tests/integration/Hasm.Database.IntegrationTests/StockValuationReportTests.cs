using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Database.IntegrationTests;

/// <summary>LW-M1/P1 (Phase 3.8E): the stock valuation export against real PostgreSQL, no migration. WRITTEN by Local, NOT RUN (Cloud registers and runs it).</summary>
public class StockValuationReportTests : StockExportTestBase
{
    private static StockBalanceFilter F(string? asOf = null, Guid? wh = null) => new(null, null, wh, null, asOf is null ? null : DateOnly.Parse(asOf), false, [], 0, 50);

    private StockValuationReportService Service => new(Rbac, Docs, Balances);

    private async Task Seed()
    {
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10))), Amounts(100m)));
        Ok(await Post(await Approved(Receipt(W2, "2026-03-10", L(Fifo, Pcs, 4))), Amounts(40m)));
    }

    private static async Task<List<ReportRow>> Rows(ReportDocument d)
    {
        var rows = new List<ReportRow>();
        await foreach (var r in d.Rows(CancellationToken.None)) rows.Add(r);
        return rows;
    }

    [PostgresFact]
    public async Task Export_needs_view_and_export_together_and_the_administrator_preset_is_refused()
    {
        await Seed();
        var viewOnly = await Holder(View, [], ScopeKind.Company, null);
        var exportOnly = await Holder([], Export, ScopeKind.Company, null);
        Fails(await Service.ExportAsync(Admin.Id, Company.Id, F()), ConfigStatus.Forbidden, "forbidden");
        Fails(await Service.ExportAsync(viewOnly.Id, Company.Id, F()), ConfigStatus.Forbidden, "forbidden");
        Fails(await Service.ExportAsync(exportOnly.Id, Company.Id, F()), ConfigStatus.Forbidden, "forbidden");
        var both = await Holder(View, Export, ScopeKind.Company, null);
        await using var doc = Ok(await Service.ExportAsync(both.Id, Company.Id, F()));
        Assert.Equal(2L + 1, doc.RowCount);
    }

    [PostgresFact]
    public async Task Export_equals_the_screen_and_the_total_value_is_the_sum_of_the_rows()
    {
        await Seed();
        var full = await Holder(View, Export, ScopeKind.Company, null);
        var page = Ok(await BalMgmt.BalancesAsync(full.Id, Company.Id, F()));
        await using var doc = Ok(await Service.ExportAsync(full.Id, Company.Id, F()));
        var rows = await Rows(doc);
        var value = doc.Columns.ToList().FindIndex(c => c.Key == "value");
        Assert.Equal(StockValuationDocument.RowCountOf(page.Total), doc.RowCount);
        Assert.Equal(page.TotalValue, rows.Last().Cells[value]);
        Assert.Equal(page.Items.Sum(r => r.Value), rows.Where(r => r.Kind == ReportRowKind.Detail).Sum(r => (decimal)r.Cells[value]!));
        Assert.Equal(140m, page.TotalValue);
    }

    [PostgresFact]
    public async Task Export_is_restricted_per_warehouse_to_those_holding_both_permissions()
    {
        await Seed();
        var user = await Holder(View, [], ScopeKind.Company, null);
        await AddOfflineRole(user, Export, ScopeKind.Warehouse, W1.Id);
        await using var doc = Ok(await Service.ExportAsync(user.Id, Company.Id, F()));
        var rows = await Rows(doc);
        var wh = doc.Columns.ToList().FindIndex(c => c.Key == "warehouseCode");
        var value = doc.Columns.ToList().FindIndex(c => c.Key == "value");
        Assert.Equal([W1.Data.Code], rows.Where(r => r.Kind == ReportRowKind.Detail).Select(r => (string)r.Cells[wh]!));
        Assert.Equal(100m, rows.Last().Cells[value]);
        // view on W1 and export on W2: nothing is both
        var split = await Holder(View, [], ScopeKind.Warehouse, W1.Id);
        await AddOfflineRole(split, Export, ScopeKind.Warehouse, W2.Id);
        Fails(await Service.ExportAsync(split.Id, Company.Id, F()), ConfigStatus.Forbidden, "forbidden");
    }

    [PostgresFact]
    public async Task The_as_of_date_uses_the_effective_date_and_a_report_run_changes_no_stored_cost()
    {
        await Seed();
        var full = await Holder(View, Export, ScopeKind.Company, null);
        var before = await Counts();
        await using var early = Ok(await Service.ExportAsync(full.Id, Company.Id, F("2026-03-09")));      // before both receipts
        Assert.Equal(1L, early.RowCount);
        await using var late = Ok(await Service.ExportAsync(full.Id, Company.Id, F("2026-03-10")));
        Assert.Equal(3L, late.RowCount);
        await Rows(late);
        Assert.Equal(before, await Counts());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }
}
