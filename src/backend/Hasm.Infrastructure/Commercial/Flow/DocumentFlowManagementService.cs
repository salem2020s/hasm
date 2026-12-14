using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Commercial.Flow;

/// <summary>
/// Authorized entry point of the document flow. The ROOT must be viewable by exactly the rules of the link management service (<c>company.commercialdocs.view</c> on the document's branch, plus the purchasing or sales view of that branch for a purchase or sales type):
/// otherwise it answers not found (the same for a missing document). Every other node is checked with the same rule; one the caller may not view is returned hidden and is not expanded. Read only; permissions are read once per call.
/// </summary>
public sealed class DocumentFlowManagementService(AccessService access, DocumentLinkService links, CommercialDocumentService documents)
{
    public const int DefaultDepth = 4;

    public async Task<bool> CanViewAnywhereAsync(Guid user, Guid company, CancellationToken ct = default) =>
        HoldsAnywhere(await access.GetEffectivePermissionsAsync(user, company, ct), PermissionCatalog.Codes.CommercialView);

    private static bool HoldsAnywhere(EffectivePermissions eff, string code) =>
        eff.Has(code, ScopeTarget.Company) || eff.Grants.Any(g => g.Scope == ScopeKind.Branch && g.Permissions.Contains(code));

    private static bool Covers(EffectivePermissions eff, string code, Guid branch) => eff.Has(code, ScopeTarget.Company) || eff.Has(code, ScopeTarget.Branch(branch));

    private static bool CanView(EffectivePermissions eff, CommercialDocumentView v) =>
        Covers(eff, PermissionCatalog.Codes.CommercialView, v.BranchId)
        && (!PurchaseDocumentTypes.IsPurchaseType(v.DocType) || Covers(eff, PurchaseGate.RequiredCode(PermissionCatalog.Codes.CommercialView), v.BranchId))
        && (!SalesDocumentTypes.IsSalesType(v.DocType) || Covers(eff, SalesGate.RequiredCode(PermissionCatalog.Codes.CommercialView), v.BranchId));

    private static FlowNodeInfo Info(CommercialDocumentView v, bool visible) => new(v.Id, v.DocType, v.OfficialNumber, v.Status.ToString().ToLowerInvariant(), v.DocumentDate, v.PartyId, visible);

    public async Task<ConfigResult<DocumentFlow>> FlowAsync(Guid user, Guid company, Guid documentId, int depth, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(user, company, ct);
        if (!HoldsAnywhere(eff, PermissionCatalog.Codes.CommercialView)) return ConfigResult<DocumentFlow>.Fail(ConfigStatus.Forbidden, "forbidden");
        if (depth is < 0 or > DocumentFlowBuilder.MaxDepthLimit) return ConfigResult<DocumentFlow>.Invalid([new FieldError("depth", "out_of_range")]);
        var root = await documents.GetAsync(company, documentId, ct);
        if (root is null || !CanView(eff, root)) return ConfigResult<DocumentFlow>.Fail(ConfigStatus.NotFound, "commercial_document_not_found");
        var flow = await DocumentFlowBuilder.BuildAsync(Info(root, true), depth,
            id => links.ListAsync(company, id, ct),
            async id => await documents.GetAsync(company, id, ct) is { } v ? Info(v, CanView(eff, v)) : null);
        return ConfigResult<DocumentFlow>.Ok(flow);
    }
}
