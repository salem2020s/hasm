using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Cash;

/// <summary>
/// Authorized entry point for cash vouchers (the only thing the API calls). Permissions are re-read from Hasm_System on every call and are BRANCH-scoped: a voucher belongs to the branch of its cash or bank account, and a voucher of
/// a branch the caller does not hold is never listed, never returned and never changed, and answers exactly like an unknown id (404). A caller who holds the permission of the action nowhere gets 403 before the company database
/// is asked anything. Creating needs <c>create</c> on the branch of the chosen cash account (an account of another branch answers like an unknown account); updating needs <c>update</c>; submitting needs
/// <c>submit</c>; cancelling needs <c>cancel</c>. The business rules live in <see cref="CashVoucherService"/> and PostgreSQL; the client is never trusted for any of them. Approval and the reverse action (S2b, D-522) need <c>approve</c> and <c>reverse</c> on the voucher's branch and are INERT until the D-214 gate is open (<see cref="CashVoucherPostingService"/>); without a posting service they refuse like a closed gate.
/// </summary>
public sealed class CashVoucherManagementService(AccessService access, CashVoucherService vouchers, CashVoucherPostingService? posting = null)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private static ConfigResult<T> Unknown<T>() => ConfigResult<T>.Fail(ConfigStatus.NotFound, "cash_voucher_not_found");

    /// <summary>403 when the caller holds the permission nowhere; 404 when the voucher does not exist or belongs to a branch the caller does not hold it on; otherwise null (authorized). The branch of a voucher never changes.</summary>
    private async Task<ConfigResult<CashVoucherView>?> Refusal(Guid userId, Guid companyId, Guid id, string code, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(code)) return Denied<CashVoucherView>();
        var current = await vouchers.GetAsync(companyId, id, ct);
        return current is null || !eff.Has(code, ScopeTarget.Branch(current.BranchId)) ? Unknown<CashVoucherView>() : null;
    }

    public async Task<ConfigResult<CashVoucherView>> GetAsync(Guid userId, Guid companyId, Guid id, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.CashVouchersView)) return Denied<CashVoucherView>();
        var v = await vouchers.GetAsync(companyId, id, ct);
        return v is null || !eff.Has(PermissionCatalog.Codes.CashVouchersView, ScopeTarget.Branch(v.BranchId)) ? Unknown<CashVoucherView>() : ConfigResult<CashVoucherView>.Ok(v);
    }

    /// <summary>Lists the vouchers of the branches the caller may view (the restriction runs inside the query, before paging).</summary>
    public async Task<ConfigResult<IReadOnlyList<CashVoucherView>>> ListAsync(Guid userId, Guid companyId, CashVoucherFilter filter, CancellationToken ct = default)
    {
        var r = await ListPagedAsync(userId, companyId, filter, ct);
        return r.IsOk ? ConfigResult<IReadOnlyList<CashVoucherView>>.Ok(r.Value!.Items) : new ConfigResult<IReadOnlyList<CashVoucherView>>(r.Status, r.Code, default, r.Fields, r.CurrentRevision);
    }

    /// <summary>The same list with its permission-scoped total, offset and limit (D-367).</summary>
    public async Task<ConfigResult<Paged<CashVoucherView>>> ListPagedAsync(Guid userId, Guid companyId, CashVoucherFilter filter, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        IReadOnlyList<Guid>? allowed = null;   // null = company-wide view
        if (!eff.Has(PermissionCatalog.Codes.CashVouchersView, ScopeTarget.Company))
        {
            allowed = [.. eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(PermissionCatalog.Codes.CashVouchersView)).Select(g => g.ScopeId!.Value).Distinct()];
            if (allowed.Count == 0) return Denied<Paged<CashVoucherView>>();
        }
        return ConfigResult<Paged<CashVoucherView>>.Ok(await vouchers.ListPagedAsync(companyId, filter with { AllowedBranches = allowed }, ct));
    }

    public async Task<ConfigResult<CashVoucherView>> CreateAsync(Guid userId, Guid companyId, CashVoucherInput? input, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.CashVouchersCreate)) return Denied<CashVoucherView>();
        // the branch is the cash account's: it is authorized inside the transaction, on the branch read under the lock, and an account of a branch the caller does not hold answers like an unknown account
        var created = await vouchers.CreateAsync(userId, companyId, input, branch => eff.Has(PermissionCatalog.Codes.CashVouchersCreate, ScopeTarget.Branch(branch)), ct);
        // a REPLAY returns the current state of the voucher: a caller who may create but no longer view it (or create on its branch) receives only the identifiers, never the party, texts, lines or history
        if (created.IsOk && created.Value!.Replayed && !(eff.Has(PermissionCatalog.Codes.CashVouchersView, ScopeTarget.Branch(created.Value.BranchId)) && eff.Has(PermissionCatalog.Codes.CashVouchersCreate, ScopeTarget.Branch(created.Value.BranchId))))
            return ConfigResult<CashVoucherView>.Ok(created.Value with { PartyId = null, Reference = null, Note = null, SubmittedBy = null, Total = 0m, Lines = [], Events = [], Approval = null });
        return created;
    }

    public async Task<ConfigResult<CashVoucherView>> UpdateAsync(Guid userId, Guid companyId, Guid id, long? revision, CashVoucherInput? input, CancellationToken ct = default) =>
        await Refusal(userId, companyId, id, PermissionCatalog.Codes.CashVouchersUpdate, ct) ?? await vouchers.UpdateAsync(userId, companyId, id, revision, input, ct);

    public async Task<ConfigResult<CashVoucherView>> SubmitAsync(Guid userId, Guid companyId, Guid id, long? revision, CancellationToken ct = default) =>
        await Refusal(userId, companyId, id, PermissionCatalog.Codes.CashVouchersSubmit, ct) ?? await vouchers.SubmitAsync(userId, companyId, id, revision, ct);

    public async Task<ConfigResult<CashVoucherView>> CancelAsync(Guid userId, Guid companyId, Guid id, long? revision, string? reason, CancellationToken ct = default) =>
        await Refusal(userId, companyId, id, PermissionCatalog.Codes.CashVouchersCancel, ct) ?? await vouchers.CancelAsync(userId, companyId, id, revision, reason, ct);

    public Task<ConfigResult<CashVoucherView>> ApproveAsync(Guid userId, Guid companyId, Guid id, long? revision, CancellationToken ct = default) =>
        ActAsync(userId, companyId, id, PermissionCatalog.Codes.CashVouchersApprove, async soft => await posting!.ApproveAsync(userId, companyId, id, revision, (await access.GetEffectivePermissionsAsync(userId, companyId, ct)).Grants, soft, ct), ct);

    public Task<ConfigResult<CashVoucherView>> ReverseAsync(Guid userId, Guid companyId, Guid id, long? revision, string? reason, DateOnly? reversalDate, CancellationToken ct = default) =>
        ActAsync(userId, companyId, id, PermissionCatalog.Codes.CashVouchersReverse, soft => posting!.ReverseAsync(userId, companyId, id, revision, reason, reversalDate, soft, ct), ct);

    /// <summary>
    /// Approval inbox (D-576, FR-NC-1): would an approval by the caller pass the approve path's own checks right now? Null = yes; otherwise the refusal code. The same authorization as the decision (approve on the record's
    /// branch, 403/404 as there), a posting service at all, then the posting service's own pre-lock checks (<see cref="CashVoucherPostingService.DecisionRefusalAsync"/>). Reads only.
    /// </summary>
    internal async Task<string?> DecisionRefusalAsync(Guid userId, Guid companyId, Guid id, CancellationToken ct = default)
    {
        if (await Refusal(userId, companyId, id, PermissionCatalog.Codes.CashVouchersApprove, ct) is { } refusal) return refusal.Code ?? "forbidden";
        if (posting is null) return CashVoucherPostingCodes.NotEnabled;
        var cur = await vouchers.GetAsync(companyId, id, ct);
        if (cur is null) return "cash_voucher_not_found";
        return await posting.DecisionRefusalAsync(userId, companyId, cur, (await access.GetEffectivePermissionsAsync(userId, companyId, ct)).Grants, ct);
    }

    /// <summary>The permission of the action on the voucher's branch (403 / 404 as everywhere), then the action. The result carries the voucher's content only when the caller may also VIEW it on that branch (an approver without view receives the identifiers and the state, never the party, texts, lines or history).</summary>
    private async Task<ConfigResult<CashVoucherView>> ActAsync(Guid userId, Guid companyId, Guid id, string code, Func<bool, Task<ConfigResult<CashVoucherView>>> action, CancellationToken ct)
    {
        if (await Refusal(userId, companyId, id, code, ct) is { } refusal) return refusal;
        if (posting is null) return ConfigResult<CashVoucherView>.Fail(ConfigStatus.Conflict, CashVoucherPostingCodes.NotEnabled);
        // PA-1 (D-157, owner decision D-545): the approver or reverser may act into a Soft Closed period only with the existing company-scope permission company.journalsoftclosed.post (the journal's own rule); Final Closed stays refused
        var soft = await access.IsAllowedAsync(userId, companyId, PermissionCatalog.Codes.JournalSoftClosedPost, ScopeTarget.Company, ct);
        var r = await action(soft);
        if (!r.IsOk) return r;
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        return eff.Has(PermissionCatalog.Codes.CashVouchersView, ScopeTarget.Branch(r.Value!.BranchId)) ? r
            : ConfigResult<CashVoucherView>.Ok(r.Value with { PartyId = null, Reference = null, Note = null, SubmittedBy = null, Total = 0m, Lines = [], Events = [], Approval = null });
    }
}
