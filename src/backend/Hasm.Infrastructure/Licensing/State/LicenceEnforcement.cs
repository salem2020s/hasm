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
    /// <summary>Verified restore of the installation's OWN backup (3.3). A restore never lowers the Trial or t_eff floors (7.6).</summary>
    RestoreOwnBackup,
    /// <summary>
    /// Keeping an EXISTING in-progress draft when the licence state changes (SRS 19 rule 6: drafts are never lost; D-577 Q-4): the draft stays stored and readable. This class never creates or modifies a draft;
    /// no state ever deletes, hides or discards a draft.
    /// </summary>
    DraftRetain,
    /// <summary>Licence screens and licence recovery: activate, import file/token, refresh, renew.</summary>
    LicenceManagement,

    // --- writes: refused in every licence read-only state (D-577 Q-4 mode 2) ---
    /// <summary>Creating a new draft or editing an existing one. Allowed under Trial rules (also at the Trial limit) and Full; refused when read-only (drafts are preserved, not created or edited further).</summary>
    DraftCreateOrEdit,
    /// <summary>A posting that is a counted Trial event (D-215, 7.6 classification).</summary>
    CountedPosting,
    /// <summary>A genuine correction or reversal linked to an already posted event (never counted when its target is a counted event, allowed at the Trial limit, refused when read-only). The counter decides whether it counts.</summary>
    CorrectionPosting,
    /// <summary>Approval or execution of a document that is not itself a posting.</summary>
    DocumentApproval,
    MasterDataWrite,
    BusinessDataWrite,
    SettingsWrite,
    /// <summary>Any import (master data, opening data, transactions). Refused when read-only; otherwise allowed (imported postings are counted at the posting chokepoint like any other).</summary>
    Import,
    CreateCompany,
    /// <summary>Creating or enabling a user (enabled users count, 7.1).</summary>
    CreateOrEnableUser,
    CreateBranch,
    CreateWarehouse,
    /// <summary>Using a gated module; <see cref="EnforcementRequest.FeatureCode"/> names it.</summary>
    UseFeature,
}

public sealed record EnforcementRequest(LicensedOperation Operation, string? FeatureCode = null);

/// <summary>Allowed, or refused with a stable code (design 7.7 global refusal codes; HTTP 403 <c>{code}</c> in the wiring slice).</summary>
public sealed record EnforcementDecision(bool Allowed, string Code)
{
    public static EnforcementDecision Allow { get; } = new(true, "allowed");
    public static EnforcementDecision Refuse(string code) => new(false, code);
}

/// <summary>
/// The read-only and limit enforcement contract as a PURE policy: (state, usage, request) -> decision. Total; unknown operations, null inputs and inconsistent states are refused. Two modes (owner decision D-577):
/// (1) TRIAL LIMIT REACHED (Capability TrialRules): new counted postings are refused; linked corrections, drafts, master-data management within the Trial limits and every always-allowed class stay allowed.
/// (2) LICENCE READ-ONLY (Capability ReadOnly: expired, unverified, suspended, unentitled version, unlicensed over limit): only sign-in, read, report, export, backup, verified restore of own backup, retaining existing
/// drafts and licence recovery are allowed; new or edited drafts, postings, reversals/corrections, approvals, imports, master-data, business-data and settings writes and new companies/users/branches/warehouses are refused.
/// </summary>
public static class LicenceEnforcementPolicy
{
    public static EnforcementDecision Decide(LicenceSnapshot? state, UsageSnapshot? usage, EnforcementRequest? request)
    {
        if (request is null || !Enum.IsDefined(request.Operation)) return EnforcementDecision.Refuse("license_operation_unknown");
        if (IsAlwaysAllowed(request.Operation)) return EnforcementDecision.Allow;
        if (state is null || usage is null) return EnforcementDecision.Refuse("license_read_only");
        if (state.Capability == Capability.ReadOnly || !Consistent(state)) return EnforcementDecision.Refuse("license_read_only");

        var l = state.Limits;
        switch (request.Operation)
        {
            case LicensedOperation.CountedPosting:
                // Trial: the counter itself is the atomic authority (TrialCounterModel / draft SQL); this pre-check refuses early at or above the limit and on inconsistent evidence.
                if (state.Capability == Capability.TrialRules && (state.Kind != LicenceStateKind.TrialActive || usage.TrialCounted >= (l.TrialTransactions ?? 0) || !usage.TrialEvidenceConsistent))
                    return EnforcementDecision.Refuse("trial_limit_reached");
                return EnforcementDecision.Allow;
            case LicensedOperation.CorrectionPosting:
            case LicensedOperation.DraftCreateOrEdit:
            case LicensedOperation.Import:
            case LicensedOperation.DocumentApproval:
            case LicensedOperation.MasterDataWrite:
            case LicensedOperation.BusinessDataWrite:
            case LicensedOperation.SettingsWrite:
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

    /// <summary>A base module (not gated) is always allowed; a gated module only with a licensed state whose SIGNED features list it. Trial never has a gated module (SRS 15). A malformed code is refused.</summary>
    public static bool IsFeatureAllowed(LicenceSnapshot state, string? code)
    {
        if (code is null || code.Length is 0 or > 32 || !code.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')) return false;
        if (!GatedFeatures.All.Contains(code)) return true;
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
        if (request is not null && Enum.IsDefined(request.Operation) && LicenceEnforcementPolicy.IsAlwaysAllowed(request.Operation)) return EnforcementDecision.Allow;
        try
        {
            var u = usage();
            return LicenceEnforcementPolicy.Decide(state.Current(u), u, request);
        }
        catch (Exception) { return EnforcementDecision.Refuse("license_read_only"); }
    }
}
