using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Cash;

/// <summary>
/// Authorized entry point for cash transfers (the only thing the API calls). Permissions are re-read from Hasm_System on every call and are BRANCH-scoped: a transfer belongs to the branch of its cash or bank account, and a transfer of
/// a branch the caller does not hold is never listed, never returned and never changed, and answers exactly like an unknown id (404). A caller who holds the permission of the action nowhere gets 403 before the company database
/// is asked anything. Creating needs <c>create</c> on the branch of BOTH chosen accounts (an account of a branch the caller does not hold answers like an unknown account); updating needs <c>update</c>; submitting needs
/// <c>submit</c>; cancelling needs <c>cancel</c>. The business rules live in <see cref="CashTransferService"/> and PostgreSQL; the client is never trusted for any of them. Approval and the reverse action (S3b) need <c>approve</c> and <c>reverse</c> on the transfer's branch and are INERT until the D-214 gate is open (<see cref="CashTransferPostingService"/>); without a posting service they refuse like a closed gate.
/// </summary>
public sealed class CashTransferManagementService(AccessService access, CashTransferService transfers, CashTransferPostingService? posting = null)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private static ConfigResult<T> Unknown<T>() => ConfigResult<T>.Fail(ConfigStatus.NotFound, "cash_transfer_not_found");

    /// <summary>403 when the caller holds the permission nowhere; 404 when the transfer does not exist or belongs to a branch the caller does not hold it on; otherwise null (authorized). The branch of a transfer never changes.</summary>
    private async Task<ConfigResult<CashTransferView>?> Refusal(Guid userId, Guid companyId, Guid id, string code, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(code)) return Denied<CashTransferView>();
        var current = await transfers.GetAsync(companyId, id, ct);
        return current is null || !eff.Has(code, ScopeTarget.Branch(current.BranchId)) ? Unknown<CashTransferView>() : null;
    }

    public async Task<ConfigResult<CashTransferView>> GetAsync(Guid userId, Guid companyId, Guid id, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.CashTransfersView)) return Denied<CashTransferView>();
        var v = await transfers.GetAsync(companyId, id, ct);
        return v is null || !eff.Has(PermissionCatalog.Codes.CashTransfersView, ScopeTarget.Branch(v.BranchId)) ? Unknown<CashTransferView>() : ConfigResult<CashTransferView>.Ok(v);
    }

    /// <summary>Lists the transfers of the branches the caller may view (the restriction runs inside the query, before paging).</summary>
    public async Task<ConfigResult<IReadOnlyList<CashTransferView>>> ListAsync(Guid userId, Guid companyId, CashTransferFilter filter, CancellationToken ct = default)
    {
        var r = await ListPagedAsync(userId, companyId, filter, ct);
        return r.IsOk ? ConfigResult<IReadOnlyList<CashTransferView>>.Ok(r.Value!.Items) : new ConfigResult<IReadOnlyList<CashTransferView>>(r.Status, r.Code, default, r.Fields, r.CurrentRevision);
    }

    /// <summary>The same list with its permission-scoped total, offset and limit (D-367).</summary>
    public async Task<ConfigResult<Paged<CashTransferView>>> ListPagedAsync(Guid userId, Guid companyId, CashTransferFilter filter, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        IReadOnlyList<Guid>? allowed = null;   // null = company-wide view
        if (!eff.Has(PermissionCatalog.Codes.CashTransfersView, ScopeTarget.Company))
        {
            allowed = [.. eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(PermissionCatalog.Codes.CashTransfersView)).Select(g => g.ScopeId!.Value).Distinct()];
            if (allowed.Count == 0) return Denied<Paged<CashTransferView>>();
        }
        return ConfigResult<Paged<CashTransferView>>.Ok(await transfers.ListPagedAsync(companyId, filter with { AllowedBranches = allowed }, ct));
    }

    public async Task<ConfigResult<CashTransferView>> CreateAsync(Guid userId, Guid companyId, CashTransferInput? input, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.CashTransfersCreate)) return Denied<CashTransferView>();
        // the branch is the cash account's: it is authorized inside the transaction, on the branch read under the lock, and an account of a branch the caller does not hold answers like an unknown account
        var created = await transfers.CreateAsync(userId, companyId, input, branch => eff.Has(PermissionCatalog.Codes.CashTransfersCreate, ScopeTarget.Branch(branch)), ct);
        // a REPLAY returns the current state of the transfer: a caller who may create but no longer view it (or create on its branch) receives only the identifiers, never the amount, texts or history
        if (created.IsOk && created.Value!.Replayed && !(eff.Has(PermissionCatalog.Codes.CashTransfersView, ScopeTarget.Branch(created.Value.BranchId)) && eff.Has(PermissionCatalog.Codes.CashTransfersCreate, ScopeTarget.Branch(created.Value.BranchId))))
            return ConfigResult<CashTransferView>.Ok(created.Value with { Reference = null, Note = null, SubmittedBy = null, Amount = 0m, Events = [] });
        return created;
    }

    public async Task<ConfigResult<CashTransferView>> UpdateAsync(Guid userId, Guid companyId, Guid id, long? revision, CashTransferInput? input, CancellationToken ct = default) =>
        await Refusal(userId, companyId, id, PermissionCatalog.Codes.CashTransfersUpdate, ct) ?? await transfers.UpdateAsync(userId, companyId, id, revision, input, ct);

    public async Task<ConfigResult<CashTransferView>> SubmitAsync(Guid userId, Guid companyId, Guid id, long? revision, CancellationToken ct = default) =>
        await Refusal(userId, companyId, id, PermissionCatalog.Codes.CashTransfersSubmit, ct) ?? await transfers.SubmitAsync(userId, companyId, id, revision, ct);

    public async Task<ConfigResult<CashTransferView>> CancelAsync(Guid userId, Guid companyId, Guid id, long? revision, string? reason, CancellationToken ct = default) =>
        await Refusal(userId, companyId, id, PermissionCatalog.Codes.CashTransfersCancel, ct) ?? await transfers.CancelAsync(userId, companyId, id, revision, reason, ct);

    public Task<ConfigResult<CashTransferView>> ApproveAsync(Guid userId, Guid companyId, Guid id, long? revision, CancellationToken ct = default) =>
        ActAsync(userId, companyId, id, PermissionCatalog.Codes.CashTransfersApprove, async soft => await posting!.ApproveAsync(userId, companyId, id, revision, (await access.GetEffectivePermissionsAsync(userId, companyId, ct)).Grants, soft, ct), ct);

    public Task<ConfigResult<CashTransferView>> ReverseAsync(Guid userId, Guid companyId, Guid id, long? revision, string? reason, DateOnly? reversalDate, CancellationToken ct = default) =>
        ActAsync(userId, companyId, id, PermissionCatalog.Codes.CashTransfersReverse, soft => posting!.ReverseAsync(userId, companyId, id, revision, reason, reversalDate, soft, ct), ct);

    /// <summary>
    /// Approval inbox (D-576, FR-NC-1): would an approval by the caller pass the approve path's own checks right now? Null = yes; otherwise the refusal code. The same authorization as the decision (approve on the record's
    /// branch, 403/404 as there), a posting service at all, then the posting service's own pre-lock checks (<see cref="CashTransferPostingService.DecisionRefusalAsync"/>). Reads only.
    /// </summary>
    internal async Task<string?> DecisionRefusalAsync(Guid userId, Guid companyId, Guid id, CancellationToken ct = default)
    {
        if (await Refusal(userId, companyId, id, PermissionCatalog.Codes.CashTransfersApprove, ct) is { } refusal) return refusal.Code ?? "forbidden";
        if (posting is null) return CashVoucherPostingCodes.NotEnabled;
        var cur = await transfers.GetAsync(companyId, id, ct);
        if (cur is null) return "cash_transfer_not_found";
        return await posting.DecisionRefusalAsync(userId, companyId, cur, (await access.GetEffectivePermissionsAsync(userId, companyId, ct)).Grants, ct);
    }

    /// <summary>The permission of the action on the transfer's branch (403 / 404 as everywhere), then the action. The result carries the transfer's content only when the caller may also VIEW it on that branch (an approver without view receives the identifiers and the state, never the amount, texts or history).</summary>
    private async Task<ConfigResult<CashTransferView>> ActAsync(Guid userId, Guid companyId, Guid id, string code, Func<bool, Task<ConfigResult<CashTransferView>>> action, CancellationToken ct)
    {
        if (await Refusal(userId, companyId, id, code, ct) is { } refusal) return refusal;
        if (posting is null) return ConfigResult<CashTransferView>.Fail(ConfigStatus.Conflict, CashVoucherPostingCodes.NotEnabled);
        // PA-1 (D-157, owner decision D-545): the approver or reverser may act into a Soft Closed period only with the existing company-scope permission company.journalsoftclosed.post (the journal's own rule); Final Closed stays refused
        var soft = await access.IsAllowedAsync(userId, companyId, PermissionCatalog.Codes.JournalSoftClosedPost, ScopeTarget.Company, ct);
        var r = await action(soft);
        if (!r.IsOk) return r;
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        return eff.Has(PermissionCatalog.Codes.CashTransfersView, ScopeTarget.Branch(r.Value!.BranchId)) ? r
            : ConfigResult<CashTransferView>.Ok(r.Value with { Reference = null, Note = null, SubmittedBy = null, Amount = 0m, Events = [], Approval = null });
    }
}
