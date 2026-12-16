using Hasm.Infrastructure.Access;

namespace Hasm.Infrastructure.Reporting;

/// <summary>One report offered to a caller. <see cref="CanExport"/> is separate from listing: it is true only when the report advertises an export, has its OWN registered export code and the caller holds it.</summary>
public sealed record DiscoveredReport(string Family, ReportDefinition Definition, bool CanExport);

/// <summary>
/// B-2: read-only, authorized report discovery over the ledger family (the same rule as <c>LedgerReportManagementService.DefinitionsAsync</c>) and the B-1 families (receivables, stock, cheque register, aggregation).
/// One permission read of the caller in ONE company (company isolation: a grant of another company is never consulted); nothing is written, no route or registration exists here.
/// Rules: a report is listed only when it has a verified route and a non-empty, registered view code that the caller holds (<see cref="ExtraReportEntry.Listable"/>) AND, when it has one, its second permission
/// (<see cref="ReportDefinition.AlsoAllowedAsync"/>, alternatives and fail-closed empty list included). The export flag is false whenever the report has no export code of its own, whatever else the caller holds.
/// Order is fixed: the ledger definitions in their list order, then the B-1 families in list order.
/// </summary>
public sealed class ReportDiscoveryService
{
    private readonly Func<Guid, Guid, CancellationToken, Task<EffectivePermissions>> effective;
    private readonly PermissionCatalog catalog;

    public ReportDiscoveryService(AccessService access) : this((user, company, ct) => access.GetEffectivePermissionsAsync(user, company, ct), PermissionCatalog.Default) { }

    public ReportDiscoveryService(Func<Guid, Guid, CancellationToken, Task<EffectivePermissions>> effective, PermissionCatalog catalog)
    {
        this.effective = effective ?? throw new ArgumentNullException(nameof(effective));
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    /// <summary>The B-1 entries in the order they are offered.</summary>
    public static IReadOnlyList<ExtraReportEntry> Entries { get; } = [.. ReceivablesReportDefinitions.All, .. StockReportDefinitions.All, .. ChequeAndAggregationReportDefinitions.All];

    /// <summary>The ledger-family rule: held company-wide, or through any branch or cost-centre grant (the scope is applied inside each report call, not here).</summary>
    private static bool LedgerAllowed(EffectivePermissions eff, string code) =>
        eff.Has(code, ScopeTarget.Company) || eff.Grants.Any(g => g.ScopeId is not null && g.Scope is ScopeKind.Branch or ScopeKind.CostCenter && g.Permissions.Contains(code));

    /// <summary>
    /// "Held for an exercisable target" (review L-1 decision): the code is held company-wide, or by a grant whose scope the code's resource can actually exercise (<see cref="EffectivePermissions.Has"/> on that grant's own target).
    /// An inert grant (for example a warehouse assignment of a branch-level code) does NOT list a report: the sibling routes would answer 200 with an empty scope for it, so listing it only advertises an empty report.
    /// Strictly narrower than the sibling "held anywhere" gates: it can hide a report, never expose one the route would refuse.
    /// </summary>
    private static bool HeldAnywhere(EffectivePermissions eff, string code) =>
        !string.IsNullOrWhiteSpace(code) && (eff.Has(code, ScopeTarget.Company) || eff.Grants.Any(g => g.ScopeId is not null && g.Permissions.Contains(code) && eff.Has(code, new ScopeTarget(g.Scope, g.ScopeId))));

    /// <summary>True when ONE target holds both codes (the stock valuation needs view AND export for the same warehouse); company-wide holding of both covers every target.</summary>
    private bool BothOnOneTarget(EffectivePermissions eff, string a, string b)
    {
        if (!catalog.TryGet(a, out _) || !catalog.TryGet(b, out _)) return false;
        if (eff.Has(a, ScopeTarget.Company) && eff.Has(b, ScopeTarget.Company)) return true;
        foreach (var g in eff.Grants.Where(g => g.ScopeId is not null && g.Scope is ScopeKind.Branch or ScopeKind.Warehouse))
        {
            var target = g.Scope == ScopeKind.Branch ? ScopeTarget.Branch(g.ScopeId!.Value) : ScopeTarget.Warehouse(g.ScopeId!.Value);
            if (eff.Has(a, target) && eff.Has(b, target)) return true;
        }
        return false;
    }

    public async Task<IReadOnlyList<DiscoveredReport>> DiscoverAsync(Guid userId, Guid companyId, CancellationToken ct = default)
    {
        var eff = await effective(userId, companyId, ct);
        var list = new List<DiscoveredReport>();
        foreach (var d in ReportDefinitions.All)
            if (LedgerAllowed(eff, d.ViewPermission) && await d.AlsoAllowedAsync(code => Task.FromResult(LedgerAllowed(eff, code))))
                list.Add(new DiscoveredReport("ledger", d, LedgerAllowed(eff, d.ExportPermission)));
        foreach (var e in Entries)
        {
            if (!e.Listable || !HeldAnywhere(eff, e.Definition.ViewPermission)) continue;
            if (!await e.Definition.AlsoAllowedAsync(code => Task.FromResult(HeldAnywhere(eff, code)))) continue;
            var canExport = e.ExportAdvertisable && BothOnOneTarget(eff, e.Definition.ViewPermission, e.Definition.ExportPermission);
            list.Add(new DiscoveredReport(e.Family, e.Definition, canExport));
        }
        return list;
    }
}
