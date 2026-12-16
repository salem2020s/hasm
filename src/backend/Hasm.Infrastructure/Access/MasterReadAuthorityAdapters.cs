using Hasm.Infrastructure.Ledger.FxRates;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Access;

/// <summary>
/// The "all-scope" and actor authority adapters of the LB-MASTER-01 read services (F7), over the REAL permission evaluation (<see cref="EffectivePermissions"/>; deny by default). No permission code is invented and the protected catalogues are not
/// touched: every code below is an EXISTING catalogue code, and a code that is not in the catalogue is simply never held (<see cref="EffectivePermissions.Has"/> answers false for an unknown code), so the adapter fails closed. "All branches",
/// "all suppliers" and the other whole-company reads are answered by a COMPANY-WIDE grant of the code (<see cref="EffectivePermissions.HasCompanyWide"/>); a branch or warehouse grant never widens. An empty actor or company, or an evaluator that throws, denies.
/// The code mapping is the Cloud proposal recorded in docs/evidence/lbm-m1c2/N8.md and may be re-pointed through the constructor without changing the services.
/// </summary>
public sealed class MasterReadAuthorityAdapters(Func<Guid, Guid, CancellationToken, Task<EffectivePermissions>> permissions, MasterReadAuthorityAdapters.Codes? codes = null)
    : ISalesAllBranchesAuthority, IGrniAllSuppliersAuthority, IFxClosingRateReadAuthority, IRecurringReadAuthority
{
    /// <summary>The existing catalogue codes consulted.</summary>
    public sealed record Codes(string SalesAllBranches, string GrniAllSuppliers, string FxClosingRateRead, string RecurringRead)
    {
        public static Codes Default { get; } = new(PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.ExchangeRatesView, Recurring.Api.RecurringApiPermissions.View);
    }

    public MasterReadAuthorityAdapters(AccessService access, Codes? codes = null) : this((user, company, ct) => access.GetEffectivePermissionsAsync(user, company, ct), codes) { }

    private readonly Codes _codes = codes ?? Codes.Default;

    private async Task<bool> CompanyWideAsync(Guid actor, Guid companyId, string? code, CancellationToken ct)
    {
        if (actor == Guid.Empty || companyId == Guid.Empty || string.IsNullOrWhiteSpace(code)) return false;
        try { return (await permissions(actor, companyId, ct)).HasCompanyWide(code); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return false; }
    }

    public Task<bool> MayReadAllBranchesAsync(Guid actor, Guid companyId, CancellationToken ct = default) => CompanyWideAsync(actor, companyId, _codes.SalesAllBranches, ct);

    public Task<bool> MayReadAllSuppliersAsync(Guid actor, Guid companyId, CancellationToken ct = default) => CompanyWideAsync(actor, companyId, _codes.GrniAllSuppliers, ct);

    public Task<bool> MayReadClosingRatesAsync(Guid actor, Guid companyId, CancellationToken ct) => CompanyWideAsync(actor, companyId, _codes.FxClosingRateRead, ct);

    public Task<bool> MayReadAsync(Guid actor, Guid companyId, CancellationToken ct) => CompanyWideAsync(actor, companyId, _codes.RecurringRead, ct);
}

/// <summary>
/// <see cref="IFxApprovalCodeHolder"/> over the real permission evaluation, BOUND to one company (the port carries no company, so an instance answers for exactly the company it was created for and never for another). The default mapping holds only
/// FX classification approval = the code NAMED in the FXQ-6 register (<see cref="FxQ6Permissions.ClassificationApprove"/>), which is NOT in the catalogue until the owner answers FXQ-6, so it is never held today (fail closed); spot and estimated
/// confirmation have no code anywhere and are never held. The held code must be held company-wide. No code is invented.
/// </summary>
public sealed class FxApprovalCodeHolderAdapter(Guid companyId, Func<Guid, Guid, CancellationToken, Task<EffectivePermissions>> permissions, IReadOnlyDictionary<FxQ6Action, string>? codes = null) : IFxApprovalCodeHolder
{
    private static readonly IReadOnlyDictionary<FxQ6Action, string> Default = new Dictionary<FxQ6Action, string> { [FxQ6Action.ClassificationApprove] = FxQ6Permissions.ClassificationApprove };

    public FxApprovalCodeHolderAdapter(Guid companyId, AccessService access, IReadOnlyDictionary<FxQ6Action, string>? codes = null) : this(companyId, (user, company, ct) => access.GetEffectivePermissionsAsync(user, company, ct), codes) { }

    public async Task<bool> HoldsAsync(Guid actor, FxQ6Action action, CancellationToken ct)
    {
        if (actor == Guid.Empty || companyId == Guid.Empty || !(codes ?? Default).TryGetValue(action, out var code) || string.IsNullOrWhiteSpace(code)) return false;
        try { return (await permissions(actor, companyId, ct)).HasCompanyWide(code); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return false; }
    }
}
