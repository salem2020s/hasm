using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

/// <summary>B-2: authorized, read-only report discovery (unit level, over a fixed set of grants).</summary>
public sealed class ReportDiscoveryServiceTests
{
    private static readonly Guid Company = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid OtherCompany = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid User = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid WarehouseA = Guid.Parse("30000000-0000-0000-0000-00000000000a");
    private static readonly Guid WarehouseB = Guid.Parse("30000000-0000-0000-0000-00000000000b");
    private static readonly Guid BranchA = Guid.Parse("40000000-0000-0000-0000-00000000000a");

    private static GrantedRole Grant(ScopeKind scope, Guid? id, params string[] codes) => new(Guid.NewGuid(), Guid.NewGuid(), scope, id, new HashSet<string>(codes, StringComparer.Ordinal));

    private static ReportDiscoveryService Service(params GrantedRole[] grants) =>
        new((u, c, _) => Task.FromResult(new EffectivePermissions(PermissionCatalog.Default, c == Company && u == User ? grants : [])), PermissionCatalog.Default);

    private static async Task<IReadOnlyList<DiscoveredReport>> Run(params GrantedRole[] grants) => await Service(grants).DiscoverAsync(User, Company);

    private static string[] Ids(IEnumerable<DiscoveredReport> l) => [.. l.Select(x => x.Definition.Id)];

    [Fact]
    public async Task A_caller_with_no_grant_sees_nothing_and_a_foreign_company_is_isolated()
    {
        Assert.Empty(await Run());
        var svc = Service(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.LedgerReportsView, PermissionCatalog.Codes.ReceivablesView));
        Assert.NotEmpty(await svc.DiscoverAsync(User, Company));
        Assert.Empty(await svc.DiscoverAsync(User, OtherCompany));
        Assert.Empty(await svc.DiscoverAsync(Guid.NewGuid(), Company));
    }

    [Fact]
    public async Task L1_an_inert_grant_never_lists_a_report_but_an_exercisable_one_does()
    {
        // company.receivables.view is branch level: a warehouse assignment cannot exercise it, so it lists nothing
        Assert.Empty(await Run(Grant(ScopeKind.Warehouse, WarehouseA, PermissionCatalog.Codes.ReceivablesView)));
        Assert.Equal(["receivables-ageing", "payables-ageing"], Ids(await Run(Grant(ScopeKind.Branch, BranchA, PermissionCatalog.Codes.ReceivablesView))));
        Assert.Equal(["receivables-ageing", "payables-ageing"], Ids(await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.ReceivablesView))));
        // company.stockbalance.view is warehouse level: a branch assignment is inert, a warehouse one is not
        Assert.Empty(await Run(Grant(ScopeKind.Branch, BranchA, PermissionCatalog.Codes.StockBalanceView, PermissionCatalog.Codes.StockBalanceExport)));
        Assert.Equal(["stock-valuation"], Ids(await Run(Grant(ScopeKind.Warehouse, WarehouseA, PermissionCatalog.Codes.StockBalanceView, PermissionCatalog.Codes.StockBalanceExport))));
    }

    [Fact]
    public async Task Ledger_family_follows_the_existing_rule_with_a_separate_export_flag()
    {
        var view = await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.LedgerReportsView));
        Assert.Equal(["trial-balance", "general-ledger"], Ids(view));   // the statements need the financial-statements code, cash movement a second code
        Assert.All(view, r => Assert.False(r.CanExport));
        var both = await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.LedgerReportsView, PermissionCatalog.Codes.LedgerReportsExport));
        Assert.All(both, r => Assert.True(r.CanExport));
        // export code without the view code lists nothing
        Assert.Empty(await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.LedgerReportsExport)));
        // a branch grant counts, exactly as the ledger service's scope rule
        Assert.Equal(["trial-balance", "general-ledger"], Ids(await Run(Grant(ScopeKind.Branch, BranchA, PermissionCatalog.Codes.LedgerReportsView))));
    }

    [Fact]
    public async Task The_second_permission_is_required_for_cash_movement()
    {
        var withCash = await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.LedgerReportsView, PermissionCatalog.Codes.CashAccountsView));
        Assert.Contains(withCash, r => r.Definition.Id == "cash-movement");
        Assert.DoesNotContain(await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.LedgerReportsView)), r => r.Definition.Id == "cash-movement");
        Assert.DoesNotContain(await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.CashAccountsView)), r => r.Definition.Id == "cash-movement");
    }

    [Fact]
    public async Task Receivables_and_cheque_reports_list_on_their_view_code_and_never_export()
    {
        var all = await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.ReceivablesView, PermissionCatalog.Codes.ChequesView, PermissionCatalog.Codes.LedgerReportsExport, PermissionCatalog.Codes.StockBalanceExport));
        Assert.Equal(["receivables-ageing", "payables-ageing", "cheque-register"], Ids(all));
        Assert.All(all, r => Assert.False(r.CanExport));   // no export code of their own; other export codes do not help
        Assert.Equal(["receivables-ageing", "payables-ageing"], Ids(await Run(Grant(ScopeKind.Branch, BranchA, PermissionCatalog.Codes.ReceivablesView))));
        Assert.Equal(["cheque-register"], Ids(await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.ChequesView))));
    }

    [Fact]
    public async Task Unavailable_or_unverified_reports_are_never_listed()
    {
        var everything = await Run(Grant(ScopeKind.Company, null, [.. PermissionCatalog.Default.All.Select(p => p.Code)]));
        var ids = Ids(everything);
        Assert.DoesNotContain("aggregation-trial-balance", ids);
        Assert.DoesNotContain("receivables-statement", ids);
        Assert.DoesNotContain("payables-statement", ids);
        Assert.DoesNotContain("receivables-open-items", ids);
        Assert.DoesNotContain("payables-open-items", ids);
        Assert.Contains("stock-valuation", ids);
    }

    [Fact]
    public async Task Stock_valuation_needs_the_view_code_to_list_and_view_plus_export_on_one_warehouse_to_export()
    {
        Assert.Empty(await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.StockBalanceExport)));
        var viewOnly = await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.StockBalanceView));
        Assert.Equal(["stock-valuation"], Ids(viewOnly)); Assert.False(viewOnly[0].CanExport);
        var both = await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.StockBalanceView, PermissionCatalog.Codes.StockBalanceExport));
        Assert.True(both.Single().CanExport);
        var sameWarehouse = await Run(Grant(ScopeKind.Warehouse, WarehouseA, PermissionCatalog.Codes.StockBalanceView, PermissionCatalog.Codes.StockBalanceExport));
        Assert.True(sameWarehouse.Single().CanExport);
        var split = await Run(Grant(ScopeKind.Warehouse, WarehouseA, PermissionCatalog.Codes.StockBalanceView), Grant(ScopeKind.Warehouse, WarehouseB, PermissionCatalog.Codes.StockBalanceExport));
        Assert.Equal(["stock-valuation"], Ids(split)); Assert.False(split[0].CanExport);
        var companyViewWarehouseExport = await Run(Grant(ScopeKind.Company, null, PermissionCatalog.Codes.StockBalanceView), Grant(ScopeKind.Warehouse, WarehouseB, PermissionCatalog.Codes.StockBalanceExport));
        Assert.True(companyViewWarehouseExport.Single().CanExport);
    }

    [Fact]
    public async Task Results_are_deterministic_and_unique()
    {
        var g = Grant(ScopeKind.Company, null, [.. PermissionCatalog.Default.All.Select(p => p.Code)]);
        var a = Ids(await Run(g)); var b = Ids(await Run(g));
        Assert.Equal(a, b);
        Assert.Equal(a.Length, a.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(ReportDefinitions.All.Count + 4, a.Length);   // ledger family + ageing x2 + cheque + stock
    }

    [Fact]
    public void Discovery_does_not_mutate_the_registered_lists()
    {
        var before = ReportDefinitionCatalog.Combined.Count;
        _ = ReportDiscoveryService.Entries;
        Assert.Equal(before, ReportDefinitionCatalog.Combined.Count);
        // only the stock valuation is registered in the catalogue (it passes the lint); the other B-1 reports stay out of it (permission decision)
        Assert.Equal(["stock-valuation"], [.. ReportDefinitionCatalog.Combined.Where(d => ReportDiscoveryService.Entries.Any(e => e.Definition.Id == d.Id)).Select(d => d.Id)]);
    }

    [Fact]
    public void Constructor_guards_reject_null()
    {
        Assert.Throws<ArgumentNullException>(() => new ReportDiscoveryService(null!, PermissionCatalog.Default));
        Assert.Throws<ArgumentNullException>(() => new ReportDiscoveryService((_, _, _) => Task.FromResult(new EffectivePermissions(PermissionCatalog.Default, [])), null!));
    }
}
