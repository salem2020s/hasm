using Hasm.Infrastructure.Access;

namespace Hasm.Infrastructure.Reporting.Designer;

/// <summary>The designer's own permissions from the effective permissions of the user in the company (company scope: the designer has no branch scope; the base report's scope is enforced by its producer).</summary>
public sealed class AccessDesignerAccess(AccessService access) : IDesignerAccess
{
    public async Task<bool> HoldsAsync(Guid userId, Guid companyId, string code, CancellationToken ct) =>
        (await access.GetEffectivePermissionsAsync(userId, companyId, ct)).Has(code, ScopeTarget.Company);
}
