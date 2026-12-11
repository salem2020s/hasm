using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Commercial;

/// <summary>
/// Authorized entry point for commercial documents (the only thing the API calls). Permissions are BRANCH-scoped like the journal (SRS 3.5, 4.2): an operation needs the permission company-wide or for the
/// document's branch, re-read from Hasm_System on EVERY call. A caller who cannot see a document gets the same refusal whether or not it exists (nothing is revealed); only a company-wide viewer is told NotFound.
/// Business rules (state machine, revision fences, idempotency, immutability) live in <see cref="CommercialDocumentService"/> and PostgreSQL.
/// </summary>
public sealed class CommercialDocumentManagementService(AccessService access, CommercialDocumentService documents)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");

    private async Task<bool> CoversAsync(Guid user, Guid company, string code, Guid branchId, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(user, company, ct);
        return eff.Has(code, ScopeTarget.Company) || eff.Has(code, ScopeTarget.Branch(branchId));
    }

    private static bool HoldsAnywhere(EffectivePermissions eff, string code) =>
        eff.Has(code, ScopeTarget.Company) || eff.Grants.Any(g => g.Scope == ScopeKind.Branch && g.Permissions.Contains(code));

    /// <summary>
    /// The STAGE AUTHORITY of a caller for one branch: the roles held through an assignment that covers that branch (company-wide, or for exactly this branch). A role held only for another branch, a warehouse or a
    /// cost center gives no authority over a stage of this branch's documents. Read from the authorization store on the very call that decides.
    /// </summary>
    internal static IReadOnlySet<Guid> StageRolesOnBranch(EffectivePermissions eff, Guid branchId) =>
        eff.Grants.Where(g => g.Scope == ScopeKind.Company || (g.Scope == ScopeKind.Branch && g.ScopeId == branchId)).Select(g => g.RoleId).ToHashSet();

    /// <summary>Loads the document and authorizes one permission on its branch. A missing or invisible document is the same refusal for a branch-scoped caller.</summary>
    private async Task<ConfigResult<CommercialDocumentView>> Authorized(Guid user, Guid company, Guid id, string code, CancellationToken ct)
    {
        if (!HoldsAnywhere(await access.GetEffectivePermissionsAsync(user, company, ct), code)) return Denied<CommercialDocumentView>();   // a caller with no grant for this permission never makes the company database answer
        var view = await documents.GetAsync(company, id, ct);
        if (view is null) return await access.IsAllowedAsync(user, company, code, ScopeTarget.Company, ct) ? ConfigResult<CommercialDocumentView>.Fail(ConfigStatus.NotFound, "commercial_document_not_found") : Denied<CommercialDocumentView>();
        if (!await CoversAsync(user, company, code, view.BranchId, ct)) return Denied<CommercialDocumentView>();
        // Phase 3.15 S2: a purchase document additionally needs the purchasing permission of its branch (view to read, the privileged update for every change), so activating the type changes nothing for a caller who holds no purchasing code
        if (PurchaseDocumentTypes.IsPurchaseType(view.DocType) && !await CoversAsync(user, company, PurchaseGate.RequiredCode(code), view.BranchId, ct)) return Denied<CommercialDocumentView>();
        // Phase 3.16 S2b: the same for a sales document (the sales view to read, the privileged sales update for every change)
        if (SalesDocumentTypes.IsSalesType(view.DocType) && !await CoversAsync(user, company, SalesGate.RequiredCode(code), view.BranchId, ct)) return Denied<CommercialDocumentView>();
        return ConfigResult<CommercialDocumentView>.Ok(view);
    }

    /// <summary>The approval plan of the document's current revision and the decisions cast on it (view permission on the document's branch).</summary>
    public async Task<ConfigResult<CommercialApprovalProgress>> ApprovalProgressAsync(Guid user, Guid company, Guid id, CancellationToken ct = default)
    {
        var a = await Authorized(user, company, id, PermissionCatalog.Codes.CommercialView, ct);
        if (!a.IsOk) return ConfigResult<CommercialApprovalProgress>.Fail(a.Status, a.Code!);
        var progress = await documents.ApprovalProgressAsync(company, id, ct);
        return progress is null ? ConfigResult<CommercialApprovalProgress>.Fail(ConfigStatus.NotFound, "commercial_document_not_found") : ConfigResult<CommercialApprovalProgress>.Ok(progress);
    }

    /// <summary>The registered document types and link pairs (names and kinds only, static registry data). Allowed when the caller holds <c>view</c> or <c>create</c> on any scope, otherwise the same refusal as every other call.</summary>
    public async Task<ConfigResult<CommercialTypesView>> TypesAsync(Guid user, Guid company, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(user, company, ct);
        return HoldsAnywhere(eff, PermissionCatalog.Codes.CommercialView) || HoldsAnywhere(eff, PermissionCatalog.Codes.CommercialCreate)
            ? ConfigResult<CommercialTypesView>.Ok(new CommercialTypesView(documents.RegisteredTypes, documents.RegisteredLinkPairs, documents.RegisteredShortCloseTypes)) : Denied<CommercialTypesView>();
    }

    public async Task<ConfigResult<CommercialDocumentView>> GetAsync(Guid user, Guid company, Guid id, CancellationToken ct = default) =>
        await Authorized(user, company, id, PermissionCatalog.Codes.CommercialView, ct);

    /// <summary>Lists the documents of the branches the caller may view (the restriction runs inside the query, before paging).</summary>
    public async Task<ConfigResult<IReadOnlyList<CommercialDocumentView>>> ListAsync(Guid user, Guid company, CommercialDocumentFilter filter, CancellationToken ct = default)
    {
        var page = await ListPageAsync(user, company, filter, ct);
        return page.IsOk ? ConfigResult<IReadOnlyList<CommercialDocumentView>>.Ok(page.Value!.Items) : ConfigResult<IReadOnlyList<CommercialDocumentView>>.Fail(page.Status, page.Code!);
    }

    /// <summary>The same branch-restricted list with the exact total of the matching documents (every filter, including party, currency and number search, is applied by the query before paging).</summary>
    public async Task<ConfigResult<CommercialDocumentPage>> ListPageAsync(Guid user, Guid company, CommercialDocumentFilter filter, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(user, company, ct);
        IReadOnlyList<Guid>? allowed = null;   // null = company-wide view
        if (!eff.Has(PermissionCatalog.Codes.CommercialView, ScopeTarget.Company))
        {
            allowed = [.. eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(PermissionCatalog.Codes.CommercialView)).Select(g => g.ScopeId!.Value).Distinct()];
            if (allowed.Count == 0) return Denied<CommercialDocumentPage>();
        }
        // Phase 3.15 S2: purchase documents are listed only on the branches where the caller also holds the purchasing view permission
        IReadOnlyList<Guid>? purchaseBranches = null;
        if (!eff.Has(PermissionCatalog.Codes.PurchasingView, ScopeTarget.Company))
            purchaseBranches = [.. eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(PermissionCatalog.Codes.PurchasingView)).Select(g => g.ScopeId!.Value).Distinct()];
        // Phase 3.16 S2b: sales documents are listed only on the branches where the caller also holds the sales view permission
        IReadOnlyList<Guid>? salesBranches = null;
        if (!eff.Has(PermissionCatalog.Codes.SalesView, ScopeTarget.Company))
            salesBranches = [.. eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(PermissionCatalog.Codes.SalesView)).Select(g => g.ScopeId!.Value).Distinct()];
        return ConfigResult<CommercialDocumentPage>.Ok(await documents.ListPageAsync(company, filter with { AllowedBranches = allowed, AllowedPurchaseBranches = purchaseBranches, AllowedSalesBranches = salesBranches }, ct));
    }

    public async Task<ConfigResult<CommercialDocumentView>> CreateAsync(Guid user, Guid company, CommercialDocumentInput? input, CancellationToken ct = default)
    {
        if (PurchaseDocumentTypes.IsPurchaseType(input?.DocType?.Trim()))   // Phase 3.15 S2: creating a purchase document needs the privileged purchasing update on the branch (anywhere when no branch is given)
        {
            var eff = await access.GetEffectivePermissionsAsync(user, company, ct);
            if (input?.BranchId is { } pb ? !(eff.Has(PermissionCatalog.Codes.PurchasingUpdate, ScopeTarget.Company) || eff.Has(PermissionCatalog.Codes.PurchasingUpdate, ScopeTarget.Branch(pb))) : !HoldsAnywhere(eff, PermissionCatalog.Codes.PurchasingUpdate)) return Denied<CommercialDocumentView>();
        }
        if (SalesDocumentTypes.IsSalesType(input?.DocType?.Trim()))   // Phase 3.16 S2b: creating a sales document needs the privileged sales update on the branch (anywhere when no branch is given)
        {
            var eff = await access.GetEffectivePermissionsAsync(user, company, ct);
            if (input?.BranchId is { } sbr ? !(eff.Has(PermissionCatalog.Codes.SalesUpdate, ScopeTarget.Company) || eff.Has(PermissionCatalog.Codes.SalesUpdate, ScopeTarget.Branch(sbr))) : !HoldsAnywhere(eff, PermissionCatalog.Codes.SalesUpdate)) return Denied<CommercialDocumentView>();
        }
        if (input?.BranchId is { } branch)
        {
            if (!await CoversAsync(user, company, PermissionCatalog.Codes.CommercialCreate, branch, ct)) return Denied<CommercialDocumentView>();
        }
        else if (!HoldsAnywhere(await access.GetEffectivePermissionsAsync(user, company, ct), PermissionCatalog.Codes.CommercialCreate)) return Denied<CommercialDocumentView>();
        if (HasSources(input) && input?.BranchId is { } sb && !await MaySeeSourcesAsync(user, company, sb, input.DocType?.Trim(), ct)) return Denied<CommercialDocumentView>();   // L-1 (PR 332 review)
        var created = await documents.CreateAsync(user, company, input, ct);   // a missing branch is then a validation error for a caller who may create somewhere
        // a REPLAY returns the current state of the document: a caller who may create but not view it receives ONLY the document id and the replayed flag (decided in S1b; nothing else of the document is disclosed)
        if (created.IsOk && created.Value!.Replayed && (!await CoversAsync(user, company, PermissionCatalog.Codes.CommercialView, created.Value.BranchId, ct)
            || (PurchaseDocumentTypes.IsPurchaseType(created.Value.DocType) && !await CoversAsync(user, company, PermissionCatalog.Codes.PurchasingView, created.Value.BranchId, ct))
            || (SalesDocumentTypes.IsSalesType(created.Value.DocType) && !await CoversAsync(user, company, PermissionCatalog.Codes.SalesView, created.Value.BranchId, ct))))
            return ConfigResult<CommercialDocumentView>.Ok(Redacted(created.Value));
        return created;
    }

    public async Task<ConfigResult<CommercialDocumentView>> UpdateAsync(Guid user, Guid company, Guid id, long? revision, CommercialDocumentInput? input, CancellationToken ct = default)
    {
        var a = await Authorized(user, company, id, PermissionCatalog.Codes.CommercialUpdate, ct);
        if (a.IsOk && HasSources(input) && !await MaySeeSourcesAsync(user, company, a.Value!.BranchId, a.Value.DocType, ct)) return Denied<CommercialDocumentView>();   // L-1 (PR 332 review)
        return a.IsOk ? await documents.UpdateAsync(user, company, id, revision, input, ct) : a;
    }

    private static bool StoresSources(CommercialDocumentView d) => d.Lines.Any(l => l.Sources is { Count: > 0 });

    private static bool HasSources(CommercialDocumentInput? input) => input?.Lines?.Any(l => l?.Sources is { Count: > 0 }) == true;

    /// <summary>
    /// L-1 (PR 332 review): naming a source document makes the validation answer with its status, party and currency checks, so a caller who may create or update but may not VIEW documents of the branch (commercialdocs.view, and purchasing.view for a
    /// purchase type) would learn those facts about a same-branch document whose id they know. Such a caller is refused as a whole, before the company database answers anything about the sources.
    /// </summary>
    private async Task<bool> MaySeeSourcesAsync(Guid user, Guid company, Guid branchId, string? docType, CancellationToken ct) =>
        await CoversAsync(user, company, PermissionCatalog.Codes.CommercialView, branchId, ct)
        && (!PurchaseDocumentTypes.IsPurchaseType(docType) || await CoversAsync(user, company, PermissionCatalog.Codes.PurchasingView, branchId, ct))
        && (!SalesDocumentTypes.IsSalesType(docType) || await CoversAsync(user, company, PermissionCatalog.Codes.SalesView, branchId, ct));   // Phase 3.16 S2b: and the sales view for a sales type

    public async Task<ConfigResult<CommercialDocumentView>> SubmitAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default)
    {
        var a = await Authorized(user, company, id, PermissionCatalog.Codes.CommercialSubmit, ct);
        if (a.IsOk && StoresSources(a.Value!) && !await MaySeeSourcesAsync(user, company, a.Value!.BranchId, a.Value.DocType, ct)) return Denied<CommercialDocumentView>();   // the re-validation answers about the sources (PR 340 review L-3)
        return a.IsOk ? await documents.SubmitAsync(user, company, id, revision, ct) : a;
    }

    /// <summary>Withdrawal needs the submit permission (the reverse of submitting).</summary>
    public async Task<ConfigResult<CommercialDocumentView>> WithdrawAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default)
    {
        var a = await Authorized(user, company, id, PermissionCatalog.Codes.CommercialSubmit, ct);
        return a.IsOk ? await documents.WithdrawAsync(user, company, id, revision, ct) : a;
    }

    /// <summary>The only thing a creator without the view permission learns from a replay: the id and the replayed flag.</summary>
    private static CommercialDocumentView Redacted(CommercialDocumentView v) =>
        new(v.Id, "", Guid.Empty, Guid.Empty, "", default, 0, 0, null, null, 0, Guid.Empty, default, default, [], [], true);

    /// <summary>Approval (<c>company.commercialdocs.approve</c> on the document's branch) is separate from every other permission and is not in the Company Administrator preset; the service additionally requires the approver to be independent.</summary>
    public async Task<ConfigResult<CommercialDocumentView>> ApproveAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default)
    {
        var a = await Authorized(user, company, id, PermissionCatalog.Codes.CommercialApprove, ct);
        if (!a.IsOk) return a;
        if (StoresSources(a.Value!) && !await MaySeeSourcesAsync(user, company, a.Value!.BranchId, a.Value.DocType, ct)) return Denied<CommercialDocumentView>();   // the approval re-validation answers about the sources (PR 340 review L-3)
        // a policy stage bound to a role takes decisions only from holders of that role FOR THE DOCUMENT'S BRANCH: the roles are read from the authorization store on this very call (S5a)
        var roles = StageRolesOnBranch(await access.GetEffectivePermissionsAsync(user, company, ct), a.Value!.BranchId);
        return await documents.ApproveAsync(user, company, id, revision, ct, roles);
    }

    /// <summary>
    /// Rejection needs the same authority as approval (owner decision of 2026-11-21): the approve permission on the document's branch, independence, and, when the open stage of the plan is bound to a role, that role
    /// held for the document's branch. The server decides; hiding a button is never the control.
    /// </summary>
    public async Task<ConfigResult<CommercialDocumentView>> RejectAsync(Guid user, Guid company, Guid id, long? revision, string? reason, CancellationToken ct = default)
    {
        var a = await Authorized(user, company, id, PermissionCatalog.Codes.CommercialApprove, ct);
        if (!a.IsOk) return a;
        var roles = StageRolesOnBranch(await access.GetEffectivePermissionsAsync(user, company, ct), a.Value!.BranchId);
        return await documents.RejectAsync(user, company, id, revision, reason, ct, roles);
    }

    /// <summary>
    /// Approval inbox (D-576, FR-NC-1): would an approval by the caller pass <see cref="ApproveAsync"/>'s own checks right now? Null = yes; otherwise the refusal code. The same authorization (approve on the branch, the
    /// purchasing gate, the source-visibility rule), the same stage authority on the branch and the same pure rules (<see cref="Ledger.ApprovalEligibility"/>); reads only, records nothing. The pricing, period and
    /// stock checks of the approval transaction are NOT anticipated: they answer at decision time as today.
    /// </summary>
    internal async Task<string?> DecisionRefusalAsync(Guid user, Guid company, Guid id, CancellationToken ct = default) => (await DecisionCheckAsync(user, company, id, ct)).Refusal;

    /// <summary>The same check, also answering the document and the open stage it loaded (when the caller may decide) so the inbox needs no second read (review M-2).</summary>
    internal async Task<(string? Refusal, CommercialDocumentView? View, int? Stage)> DecisionCheckAsync(Guid user, Guid company, Guid id, CancellationToken ct = default)
    {
        var a = await Authorized(user, company, id, PermissionCatalog.Codes.CommercialApprove, ct);
        if (!a.IsOk) return (a.Code ?? "forbidden", null, null);
        var v = a.Value!;
        if (StoresSources(v) && !await MaySeeSourcesAsync(user, company, v.BranchId, PurchaseDocumentTypes.IsPurchaseType(v.DocType), ct)) return ("forbidden", null, null);
        if (v.Status != CommercialStatus.Submitted) return ("document_not_submitted", null, null);
        if (Ledger.ApprovalEligibility.IsNotIndependent(user, v.CreatedBy, v.LastEditedBy, v.SubmittedBy)) return ("approver_not_independent", null, null);
        var progress = await documents.ApprovalProgressAsync(company, id, ct);
        if (progress is null) return ("commercial_document_not_found", null, null);
        if (progress.Plan.Count == 0) return (null, v, null);
        var open = Ledger.ApprovalEligibility.OpenStage(progress.Plan);
        if (open is null) return ("approval_stage_complete", null, null);
        if (Ledger.ApprovalEligibility.StageRoleMissing(open, StageRolesOnBranch(await access.GetEffectivePermissionsAsync(user, company, ct), v.BranchId))) return ("approver_role_required", null, null);
        return Ledger.ApprovalEligibility.AlreadyDecided(progress.Decisions, user, v.Revision) ? ("already_decided", null, null) : (null, v, open.Stage);
    }

    public async Task<ConfigResult<CommercialDocumentView>> CancelAsync(Guid user, Guid company, Guid id, long? revision, string? reason, CancellationToken ct = default)
    {
        var a = await Authorized(user, company, id, PermissionCatalog.Codes.CommercialCancel, ct);
        return a.IsOk ? await documents.CancelAsync(user, company, id, revision, reason, ct) : a;
    }
}
