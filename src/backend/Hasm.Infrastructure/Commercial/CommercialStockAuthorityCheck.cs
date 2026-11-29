using Hasm.Infrastructure.Access;

namespace Hasm.Infrastructure.Commercial;

/// <summary>Whether the stock authority of a direct-mode approval holds: success, or a stable refusal code (<c>approver_not_independent</c>, <c>stock_authority_missing</c>, <c>warehouse_required</c>, <c>document_not_submitted</c>).</summary>
public sealed record StockAuthorityResult(bool IsOk, string? Code)
{
    public static StockAuthorityResult Ok { get; } = new(true, null);
    public static StockAuthorityResult Refused(string code) => new(false, code);
}

/// <summary>
/// The READ-ONLY stock-authority check of a direct-mode approval (Q17 / D-206, design (a) of docs/PHASE-3.13.md section 6.2; S3a, not wired into any approval path). It writes nothing and changes no state: it only reads the
/// permissions of the users involved (re-read on every call, no cache, so a revocation between two calls is seen by the second). Reading of D-206 adopted by the team (R-1, stricter than the owner text, which names the approver only):
/// the document's SUBMITTER must hold <c>company.stockdocs.create</c> and <c>company.stockdocs.submit</c>, and the APPROVER <c>company.stockdocs.approve</c> and <c>company.stockdocs.post</c>, each on EVERY warehouse of the document
/// (warehouse-scoped, no inheritance from branches, a company-wide grant covers all warehouses), and the approver is never the creator, the last editor or the submitter. A document with no warehouse on a line, or no submitter, is refused.
/// Order of refusal: independence, submitted, warehouses, submitter authority, approver authority.
/// </summary>
public sealed class CommercialStockAuthorityCheck(AccessService access)
{
    public async Task<StockAuthorityResult> CheckAsync(Guid companyId, CommercialDocumentView document, Guid approver, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (approver == document.CreatedBy || approver == document.LastEditedBy || approver == document.SubmittedBy) return StockAuthorityResult.Refused("approver_not_independent");
        if (document.SubmittedBy is not { } submitter) return StockAuthorityResult.Refused("document_not_submitted");
        if (document.Lines.Count == 0 || document.Lines.Any(l => l.WarehouseId is null || l.WarehouseId == Guid.Empty)) return StockAuthorityResult.Refused("warehouse_required");
        var warehouses = document.Lines.Select(l => l.WarehouseId!.Value).Distinct().ToList();

        var submitterPermissions = await access.GetEffectivePermissionsAsync(submitter, companyId, ct);
        if (!HoldsAll(submitterPermissions, [PermissionCatalog.Codes.StockDocsCreate, PermissionCatalog.Codes.StockDocsSubmit], warehouses)) return StockAuthorityResult.Refused("stock_authority_missing");
        var approverPermissions = await access.GetEffectivePermissionsAsync(approver, companyId, ct);
        if (!HoldsAll(approverPermissions, [PermissionCatalog.Codes.StockDocsApprove, PermissionCatalog.Codes.StockDocsPost], warehouses)) return StockAuthorityResult.Refused("stock_authority_missing");
        return StockAuthorityResult.Ok;
    }

    private static bool HoldsAll(EffectivePermissions held, string[] codes, IEnumerable<Guid> warehouses) =>
        warehouses.All(w => codes.All(c => held.Has(c, ScopeTarget.Warehouse(w))));
}
