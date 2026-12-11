namespace Hasm.Infrastructure.Licensing.State;

/// <summary>
/// The closed set of operation classes the licence enforcement understands (design 3.3 READ-ONLY set, 7.1, 7.4, 7.5). Every business endpoint will map to exactly one class in the wiring slice (L4b/L4c);
/// a value outside this enumeration is refused (fail closed). No class is wired to any existing endpoint in this slice.
/// </summary>
public enum LicensedOperation
{
    // --- always allowed in every state (3.3 READ-ONLY set as amended by owner decision D-577 / Q-4: data is never held hostage) ---
    SignIn,
    Read,
    Report,
    Export,
    Backup,
    /// <summary>Restore of the installation's OWN backup (design 3.3; a DESIGN READING, not part of the owner's D-577 text, review L10): state-independent, but allowed ONLY with a positive <see cref="OwnBackupVerdict"/> from <see cref="OwnBackupRule"/> (review L7); never a generic restore. A restore never lowers the Trial or t_eff floors (<see cref="OwnBackupRule.FloorsAfterRestore"/>).</summary>
    RestoreOwnBackup,
    /// <summary>
    /// Keeping an EXISTING in-progress draft when the licence state changes (SRS 19 rule 6: drafts are never lost; D-577 Q-4): the draft stays stored and readable. This class never creates or modifies a draft;
    /// no state ever deletes, hides or discards a draft.
    /// </summary>
    DraftRetain,
    /// <summary>Licence screens and licence recovery: activate, import file/token, refresh, renew.</summary>
    LicenceManagement,

    // --- writes: refused in every licence read-only state (D-577 Q-4 mode 2). Marked [L] = still allowed at the Trial LIMIT (mode 1, strict reading, review M1); unmarked = refused at the Trial limit too ---
    /// <summary>[L] Creating a new draft or editing an existing one (refused when read-only: drafts are preserved, not created or edited further).</summary>
    DraftCreateOrEdit,
    /// <summary>A posting that is a counted Trial event (D-215, 7.6 classification). Refused at the Trial limit (the counter is the atomic authority).</summary>
    CountedPosting,
    /// <summary>[L] A genuine correction or reversal linked to an already posted event. The counter decides whether it counts (only a link to an already counted event is free).</summary>
    CorrectionPosting,
    /// <summary>Approval or execution of a document that is not itself a posting.</summary>
    DocumentApproval,
    /// <summary>[L] Master-data management (chart of accounts, items, parties, units, groups) within the Trial limits.</summary>
    MasterDataWrite,
    /// <summary>Any other business-data write that is neither master data, a draft nor a posting.</summary>
    BusinessDataWrite,
    /// <summary>A business-affecting company or system setting (personal display preferences are not a licensed operation).</summary>
    SettingsWrite,
    /// <summary>[L] Import of master data or genuine opening data (excluded from the Trial count per owner R-3; an opening import outside the criteria is counted, and refused by the counter at the limit).</summary>
    MasterDataImport,
    /// <summary>Import of ordinary transactions (counted when posted, R-3).</summary>
    TransactionImport,
    /// <summary>[L, within the creation limit]</summary>
    CreateCompany,
    /// <summary>Creating or enabling a user (enabled users count, 7.1).</summary>
    CreateOrEnableUser,
    CreateBranch,
    CreateWarehouse,
    /// <summary>Using a gated module; <see cref="EnforcementRequest.FeatureCode"/> names it.</summary>
    UseFeature,
}

/// <param name="OwnBackup">Required for <see cref="LicensedOperation.RestoreOwnBackup"/> only: the verdict of <see cref="OwnBackupRule.Evaluate"/> on the backup to restore.</param>
public sealed record EnforcementRequest(LicensedOperation Operation, string? FeatureCode = null, OwnBackupVerdict? OwnBackup = null);

/// <summary>Allowed, or refused with a stable code (design 7.7 global refusal codes; HTTP 403 <c>{code}</c> in the wiring slice).</summary>
public sealed record EnforcementDecision(bool Allowed, string Code)
{
    public static EnforcementDecision Allow { get; } = new(true, "allowed");
    public static EnforcementDecision Refuse(string code) => new(false, code);
}

/// <summary>
/// The read-only and limit enforcement contract as a PURE policy: (state, usage, request) -> decision. Total; unknown operations, null inputs and inconsistent states are refused. Two modes (owner decision D-577):
/// (1) TRIAL LIMIT REACHED (Capability TrialRules; strict reading, review M1): allowed ONLY the always-allowed classes, linked corrections, draft create/edit, master-data management and master/opening-data imports
/// within the Trial limits; refused with <c>trial_limit_reached</c>: counted postings, document approvals, other business-data writes, business-affecting settings and transaction imports.
/// (2) LICENCE READ-ONLY (Capability ReadOnly: expired, unverified, suspended, unentitled version, unlicensed over limit): only sign-in, read, report, export, backup, verified restore of own backup, retaining existing
/// drafts and licence recovery are allowed; new or edited drafts, postings, reversals/corrections, approvals, imports, master-data, business-data and settings writes and new companies/users/branches/warehouses are refused.
/// </summary>
public static class LicenceEnforcementPolicy
{
    public static EnforcementDecision Decide(LicenceSnapshot? state, UsageSnapshot? usage, EnforcementRequest? request)
    {
        if (request is null || !Enum.IsDefined(request.Operation)) return EnforcementDecision.Refuse("license_operation_unknown");
        if (request.Operation == LicensedOperation.RestoreOwnBackup)
            return request.OwnBackup is { IsOwn: true } ? EnforcementDecision.Allow : EnforcementDecision.Refuse(request.OwnBackup?.Code ?? "backup_not_verified");
        if (IsAlwaysAllowed(request.Operation)) return EnforcementDecision.Allow;
        if (state is null || usage is null) return EnforcementDecision.Refuse("license_read_only");
        if (state.Capability == Capability.ReadOnly || !Consistent(state)) return EnforcementDecision.Refuse("license_read_only");

        var l = state.Limits;
        switch (request.Operation)
        {
            case LicensedOperation.CountedPosting:
            case LicensedOperation.DocumentApproval:
            case LicensedOperation.BusinessDataWrite:
            case LicensedOperation.SettingsWrite:
            case LicensedOperation.TransactionImport:
                // Trial: the counter itself is the atomic authority for postings (TrialCounterModel / draft SQL); this check refuses at or above the limit and on inconsistent evidence.
                return AtTrialLimit(state, usage) ? EnforcementDecision.Refuse("trial_limit_reached") : EnforcementDecision.Allow;
            case LicensedOperation.CorrectionPosting:
            case LicensedOperation.DraftCreateOrEdit:
            case LicensedOperation.MasterDataWrite:
            case LicensedOperation.MasterDataImport:
                return EnforcementDecision.Allow;
            case LicensedOperation.CreateCompany:
                return usage.Companies < l.Companies ? EnforcementDecision.Allow : EnforcementDecision.Refuse("company_limit_reached");
            case LicensedOperation.CreateOrEnableUser:
                return l.Users is not { } u || usage.EnabledUsers < u ? EnforcementDecision.Allow : EnforcementDecision.Refuse("user_limit_reached");
            case LicensedOperation.CreateBranch:
                return l.Branches is not { } b || usage.BranchesEverCreated < b ? EnforcementDecision.Allow : EnforcementDecision.Refuse("branch_limit_reached");
            case LicensedOperation.CreateWarehouse:
                return l.Warehouses is not { } w || usage.WarehousesEverCreated < w ? EnforcementDecision.Allow : EnforcementDecision.Refuse("warehouse_limit_reached");
            case LicensedOperation.UseFeature:
                return IsFeatureAllowed(state, request.FeatureCode) ? EnforcementDecision.Allow : EnforcementDecision.Refuse("module_not_licensed");
            default:
                return EnforcementDecision.Refuse("license_operation_unknown");
        }
    }

    public static bool IsAlwaysAllowed(LicensedOperation op) => op is LicensedOperation.SignIn or LicensedOperation.Read or LicensedOperation.Report or LicensedOperation.Export or LicensedOperation.Backup
        or LicensedOperation.RestoreOwnBackup or LicensedOperation.DraftRetain or LicensedOperation.LicenceManagement;

    private static bool AtTrialLimit(LicenceSnapshot state, UsageSnapshot usage) =>
        state.Capability == Capability.TrialRules && (state.Kind != LicenceStateKind.TrialActive || usage.TrialCounted >= (state.Limits.TrialTransactions ?? 0) || !usage.TrialEvidenceConsistent);

    /// <summary>CLOSED catalogue (review M3): a catalogued base module is allowed; a gated module only with a licensed Full state whose SIGNED features list it (Trial never: SRS 15); any other code, including a typo such as <c>multicurrency</c>, is refused.</summary>
    public static bool IsFeatureAllowed(LicenceSnapshot state, string? code)
    {
        if (code is null || !FeatureCatalogue.IsKnown(code)) return false;
        if (FeatureCatalogue.BaseModules.Contains(code)) return true;
        if (state.Capability != Capability.Full || state.Basis == EntitlementBasis.Trial || state.Entitlement is null) return false;
        return state.Limits.Features.Contains(code);
    }

    /// <summary>Capability Full requires a licensed basis with an entitlement; TrialRules requires the Trial basis. Anything else is treated as read-only (fail closed).</summary>
    private static bool Consistent(LicenceSnapshot s) => s.Capability switch
    {
        Capability.Full => s.Basis != EntitlementBasis.Trial && s.Entitlement is not null,
        Capability.TrialRules => s.Basis == EntitlementBasis.Trial && s.Entitlement is null,
        _ => false,
    };
}

/// <summary>
/// The enforcement SEAM a later wiring slice will call from the write pipeline (7.5). In this slice it is exercised ONLY by tests (no endpoint, service or host references it; pinned by wiring scans).
/// </summary>
public interface ILicenceEnforcementGate
{
    EnforcementDecision Check(EnforcementRequest request);
}

/// <summary>Seam implementation over the state service and a usage source. Never throws: any failure is a refusal (writes) and an allowance only for the always-allowed classes.</summary>
public sealed class LicenceEnforcementGate(LicenceStateService state, Func<UsageSnapshot> usage) : ILicenceEnforcementGate
{
    public EnforcementDecision Check(EnforcementRequest request)
    {
        // state-independent classes never depend on usage or state (and RestoreOwnBackup still needs its own-backup verdict)
        if (request is not null && Enum.IsDefined(request.Operation) && LicenceEnforcementPolicy.IsAlwaysAllowed(request.Operation)) return LicenceEnforcementPolicy.Decide(null, null, request);
        try
        {
            var u = usage();
            return LicenceEnforcementPolicy.Decide(state.Current(u), u, request);
        }
        catch (Exception) { return EnforcementDecision.Refuse("license_read_only"); }
    }
}

/// <summary>Provenance facts of a backup, read by the backup slice (4.6) from the backup's SIGNED manifest. Nothing here reads a file.</summary>
public sealed record BackupProvenance(bool ManifestSignatureValid, string? InstallationId, Guid? TrialLineageId, long TrialCountAtBackup, DateTimeOffset? HighWaterAtBackup);

/// <summary>The verdict that <see cref="LicensedOperation.RestoreOwnBackup"/> requires. Only <see cref="OwnBackupRule.Evaluate"/> creates one.</summary>
public sealed class OwnBackupVerdict
{
    internal OwnBackupVerdict(bool isOwn, string code) { IsOwn = isOwn; Code = code; }
    public bool IsOwn { get; }
    public string Code { get; }
}

/// <summary>Contract the restore path must satisfy before <see cref="LicensedOperation.RestoreOwnBackup"/> (review L7).</summary>
public interface IOwnBackupVerifier
{
    OwnBackupVerdict Verify(BackupProvenance? provenance);
}

/// <summary>Pure own-backup rule: own = a valid signed manifest naming THIS installation. A restore keeps the higher of the current and the backed-up floors (never lowers them).</summary>
public static class OwnBackupRule
{
    public static OwnBackupVerdict Evaluate(BackupProvenance? p, string? currentInstallationId)
    {
        if (p is null || !p.ManifestSignatureValid || p.TrialCountAtBackup < 0) return new(false, "backup_provenance_invalid");
        if (string.IsNullOrEmpty(currentInstallationId) || !string.Equals(p.InstallationId, currentInstallationId, StringComparison.Ordinal)) return new(false, "backup_not_own");
        return new(true, "backup_own");
    }

    public static (long TrialFloor, DateTimeOffset? HighWater) FloorsAfterRestore(long currentTrialFloor, DateTimeOffset? currentHighWater, BackupProvenance p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var hw = currentHighWater is { } c && (p.HighWaterAtBackup is not { } b || c >= b) ? currentHighWater : p.HighWaterAtBackup;
        return (Math.Max(Math.Max(0, currentTrialFloor), p.TrialCountAtBackup), hw);
    }
}

/// <summary>Verifier bound to the current installation id (an implementation of the contract over the pure rule).</summary>
public sealed class OwnBackupVerifier(string installationId) : IOwnBackupVerifier
{
    public OwnBackupVerdict Verify(BackupProvenance? provenance) => OwnBackupRule.Evaluate(provenance, installationId);
}
