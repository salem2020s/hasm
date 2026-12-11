using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Sales;

/// <summary>
/// Authorized entry point for the sales foundation (Phase 3.16 slice S1). Permissions are re-read from Hasm_System on every call and are BRANCH-scoped: a sales document belongs to its branch, and a document of a branch the caller
/// does not hold (or that is not a sales document, or does not exist) answers exactly like an unknown id. A caller who holds the permission nowhere gets 403 before the company database is asked anything. Viewing needs
/// <c>company.sales.view</c>; saving the header needs <c>company.sales.update</c> (privileged). No preset role holds either (the Company Administrator is not widened), so today nobody can reach this service's effects. Nothing here
/// approves, numbers, posts, prices or values anything.
/// </summary>
public sealed class SalesDocumentManagementService(AccessService access, SalesDocumentService sales)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private static ConfigResult<T> Unknown<T>() => ConfigResult<T>.Fail(ConfigStatus.NotFound, "sales_document_not_found");

    private async Task<ConfigResult<T>?> Refusal<T>(Guid userId, Guid companyId, Guid id, string[] codes, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (codes.Any(c => !eff.HeldPermissionCodes.Contains(c))) return Denied<T>();
        var doc = await sales.GetRefAsync(companyId, id, ct);
        return doc is null || codes.Any(c => !eff.Has(c, ScopeTarget.Branch(doc.BranchId))) ? Unknown<T>() : null;
    }

    public async Task<ConfigResult<SalesDetailsView>> GetAsync(Guid userId, Guid companyId, Guid id, CancellationToken ct = default) =>
        await Refusal<SalesDetailsView>(userId, companyId, id, [PermissionCatalog.Codes.SalesView], ct)
        ?? (await sales.GetAsync(companyId, id, ct) is { } v ? ConfigResult<SalesDetailsView>.Ok(v) : Unknown<SalesDetailsView>());

    public async Task<ConfigResult<SalesDetailsView>> SaveHeaderAsync(Guid userId, Guid companyId, Guid id, long? revision, SalesHeaderInput? input, CancellationToken ct = default) =>
        await Refusal<SalesDetailsView>(userId, companyId, id, [PermissionCatalog.Codes.SalesUpdate], ct) ?? await sales.SaveHeaderAsync(userId, companyId, id, revision, input, ct);
}
