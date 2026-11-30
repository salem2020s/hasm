using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// Authorized entry point for the purchase foundation (Phase 3.15 slice S1). Permissions are re-read from Hasm_System on every call and are BRANCH-scoped: a purchase document belongs to its branch, and a document of a branch
/// the caller does not hold (or that is not a purchase document, or does not exist) answers exactly like an unknown id. A caller who holds the permission nowhere gets 403 before the company database is asked anything.
/// Viewing needs <c>company.purchasing.view</c>; saving the header needs <c>company.purchasing.update</c> (privileged); entering prices needs <c>company.purchasing.update</c> AND the separate privileged
/// <c>company.purchasing.pricing.update</c> on the branch of the document. No preset role holds any of them (the Company Administrator is not widened), so today nobody can reach this service's effects. The business rules live
/// in <see cref="PurchaseDocumentService"/> and PostgreSQL; the client is never trusted for any of them. Nothing here approves, numbers, posts or values anything.
/// </summary>
public sealed class PurchaseDocumentManagementService(AccessService access, PurchaseDocumentService purchases)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private static ConfigResult<T> Unknown<T>() => ConfigResult<T>.Fail(ConfigStatus.NotFound, "purchase_document_not_found");

    /// <summary>403 when the caller lacks any required permission anywhere; 404 when the document is unknown, not a purchase document, or in a branch the caller does not hold every required permission on; otherwise null (authorized).</summary>
    private async Task<ConfigResult<T>?> Refusal<T>(Guid userId, Guid companyId, Guid id, string[] codes, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (codes.Any(c => !eff.HeldPermissionCodes.Contains(c))) return Denied<T>();
        var doc = await purchases.GetRefAsync(companyId, id, ct);
        return doc is null || codes.Any(c => !eff.Has(c, ScopeTarget.Branch(doc.BranchId))) ? Unknown<T>() : null;
    }

    public async Task<ConfigResult<PurchaseDetailsView>> GetAsync(Guid userId, Guid companyId, Guid id, CancellationToken ct = default) =>
        await Refusal<PurchaseDetailsView>(userId, companyId, id, [PermissionCatalog.Codes.PurchasingView], ct)
        ?? (await purchases.GetAsync(companyId, id, ct) is { } v ? ConfigResult<PurchaseDetailsView>.Ok(v) : Unknown<PurchaseDetailsView>());

    public async Task<ConfigResult<PurchaseDetailsView>> SaveHeaderAsync(Guid userId, Guid companyId, Guid id, long? revision, PurchaseHeaderInput? input, CancellationToken ct = default) =>
        await Refusal<PurchaseDetailsView>(userId, companyId, id, [PermissionCatalog.Codes.PurchasingUpdate], ct) ?? await purchases.SaveHeaderAsync(userId, companyId, id, revision, input, ct);

    public async Task<ConfigResult<PurchaseDetailsView>> SetPricesAsync(Guid userId, Guid companyId, Guid id, long? revision, PurchasePricesInput? input, CancellationToken ct = default) =>
        await Refusal<PurchaseDetailsView>(userId, companyId, id, [PermissionCatalog.Codes.PurchasingUpdate, PermissionCatalog.Codes.PurchasingPricingUpdate], ct) ?? await purchases.SetPricesAsync(userId, companyId, id, revision, input, ct);
}
