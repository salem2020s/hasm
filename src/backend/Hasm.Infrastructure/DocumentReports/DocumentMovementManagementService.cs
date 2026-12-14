using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.DocumentReports;

/// <summary>
/// The branch restrictions of the document reports, derived from the caller's effective permissions on EVERY call (the same rules as <c>CommercialDocumentManagementService.ListPageAsync</c> and <c>TaxReportManagementService</c>):
/// the commercial view per branch, the purchasing view per branch for purchase types, the sales view per branch for sales types. null = company-wide.
/// </summary>
public sealed record DocumentReportScope(IReadOnlyList<Guid>? Commercial, IReadOnlyList<Guid>? Purchase, IReadOnlyList<Guid>? Sales)
{
    private static IReadOnlyList<Guid>? Branches(EffectivePermissions eff, string code) =>
        eff.Has(code, ScopeTarget.Company) ? null : [.. eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(code)).Select(g => g.ScopeId!.Value).Distinct()];

    /// <summary>Null when the caller may not read the family at all (no commercial view anywhere, or no purchasing/sales view anywhere for the requested family).</summary>
    public static async Task<DocumentReportScope?> ResolveAsync(AccessService access, Guid userId, Guid companyId, string? family, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        var commercial = Branches(eff, PermissionCatalog.Codes.CommercialView);
        if (commercial is { Count: 0 }) return null;
        var purchase = Branches(eff, PermissionCatalog.Codes.PurchasingView);
        var sales = Branches(eff, PermissionCatalog.Codes.SalesView);
        if (family == "purchase" && purchase is { Count: 0 }) return null;
        if (family == "sales" && sales is { Count: 0 }) return null;
        if (family is null && purchase is { Count: 0 } && sales is { Count: 0 }) return null;
        return new DocumentReportScope(commercial, purchase, sales);
    }
}

/// <summary>
/// Authorized entry point of the movement report. Needs <c>company.commercialdocs.view</c> per branch AND the family view (<c>company.purchasing.view</c> or <c>company.sales.view</c>) per branch; the restriction runs in the SQL before
/// paging and totals (a branch the caller cannot see contributes nothing). No export code exists: the export uses these same view permissions (temporary fail-closed default, see the contract).
/// </summary>
public sealed class DocumentMovementManagementService(AccessService access, DocumentMovementService service)
{
    public async Task<ConfigResult<DocumentMovementView>> ReadAsync(Guid userId, Guid companyId, DocumentMovementQuery q, CancellationToken ct = default)
    {
        if (q.To < q.From || q.To.DayNumber - q.From.DayNumber > 366 * 5) return ConfigResult<DocumentMovementView>.Invalid([new("to", "invalid_range")]);
        if (q.Family is not ("sales" or "purchase")) return ConfigResult<DocumentMovementView>.Invalid([new("family", "invalid_family")]);
        if (q.DocType is not null && Hasm.Infrastructure.DocumentReports.DocumentSnapshotVerifier.FamilyOf(q.DocType) != q.Family) return ConfigResult<DocumentMovementView>.Invalid([new("docType", "invalid_doc_type")]);
        var scope = await DocumentReportScope.ResolveAsync(access, userId, companyId, q.Family, ct);
        if (scope is null) return ConfigResult<DocumentMovementView>.Fail(ConfigStatus.Forbidden, "forbidden");
        try { return ConfigResult<DocumentMovementView>.Ok(await service.ReadAsync(companyId, q with { CommercialBranches = scope.Commercial, PurchaseBranches = scope.Purchase, SalesBranches = scope.Sales }, ct)); }
        catch (ReportTooLargeException) { return ConfigResult<DocumentMovementView>.Fail(ConfigStatus.Conflict, "report_too_large"); }
    }
}
