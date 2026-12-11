namespace Hasm.Infrastructure.DataMigration;

public enum MigrationStageState : short { Draft = 1, Prepared = 2, Approved = 3, Applied = 4, Accepted = 5, Rejected = 6, Cancelled = 7 }

/// <summary><c>Withdraw</c> returns a Prepared or Approved stage to Draft so that ANY change after preparation or approval goes through preparation and approval again (the caller clears the
/// approver and the frozen plan hash and evidence digest when it applies the transition: <see cref="MigrationTransitionResult.ClearsApproval"/>).</summary>
public enum MigrationAction : short { Prepare = 1, Approve = 2, Reject = 3, Apply = 4, Accept = 5, Cancel = 6, Edit = 7, Withdraw = 8 }

/// <summary>
/// Separation-of-duties profile of a company's migrations (owner decision OWNER-2026-12-11-3.27-DUTIES-VS-TRIAL, D-578). Both profiles always perform all four duties (prepare, approve, apply,
/// accept); no profile skips a duty and none can be completed by one person.
/// <list type="bullet">
/// <item><b>FourPerson</b> (default, stricter): the four duties are performed by four pairwise-distinct users.</item>
/// <item><b>TwoPerson</b> (configurable maker-checker for Trial and small companies): preparer != approver (no self-approval); the approver never applies; the accepter is neither the preparer nor the
/// applier. Allowed coincidences: preparer = applier (the maker executes the approved, hash-bound plan) and approver = accepter (the checker accepts the applied result). Minimum: two users.</item>
/// </list>
/// The profile is a stored per-company setting (slice M4, needs SQL), changeable only with independent approval and never while a migration stage is open; the profile in force is frozen on the
/// stage and recorded in the evidence (context fingerprint).
/// </summary>
public enum MigrationDutyProfile : short { FourPerson = 1, TwoPerson = 2 }

/// <summary>Permission codes the rules require (proposed for the permission catalog in slice M4; names follow the catalog process and may be renamed there, never merged).</summary>
public static class MigrationPermissions
{
    public const string Prepare = "company.migration.prepare";
    public const string Approve = "company.migration.approve";
    public const string Apply = "company.migration.apply";
    public const string Accept = "company.migration.accept";
    public const string ProfileRequest = "company.migration.profile.request";
    public const string ProfileApprove = "company.migration.profile.approve";
}

/// <summary>The persisted facts of one stage the rules need. <c>PreparedBy</c> is the user who created the draft and owns the prepare duty (set at creation); the other actor ids are the users that
/// performed each later duty (null = not yet performed). <c>FrozenPlanHash</c> and <c>FrozenEvidenceDigest</c> are frozen at Prepare. <c>Profile</c> is the company's duty profile frozen when the stage
/// was created (default: the stricter FourPerson).</summary>
public sealed record MigrationStageSnapshot(MigrationStageState State, long Revision, string? FrozenPlanHash, Guid? PreparedBy, Guid? ApprovedBy, Guid? AppliedBy, Guid? AcceptedBy,
    string? FrozenEvidenceDigest = null, MigrationDutyProfile Profile = MigrationDutyProfile.FourPerson);

/// <summary>A requested transition and the evidence it presents. Flags are facts established by the caller (server side), never by the client.
/// <para><c>EvidenceDigest</c> is the digest of a reconciliation computed FRESHLY for this request (with the current company context, duty profile included); <c>ReconciliationPassed</c> is that
/// reconciliation's outcome. <c>CompanyProfile</c> is the company's CURRENT stored duty profile (null = unknown, refused). <c>Permissions</c> are the actor's current permissions re-read server side
/// (null = none).</para></summary>
public sealed record MigrationTransitionRequest(MigrationAction Action, Guid Actor, long ExpectedRevision, string? PlanHash = null, bool ReconciliationPassed = false,
    bool BackupVerified = false, bool RecoveryRehearsed = false, bool CutoverPeriodOpen = false, bool PostApplyReconciliationPassed = false, bool RequestsSmallCompanyFallback = false,
    string? EvidenceDigest = null, MigrationDutyProfile? CompanyProfile = null, IReadOnlySet<string>? Permissions = null);

/// <summary>Configuration the rules read. <c>ApplyAuthorized</c> is OFF in this phase (owner, 3.27 scope: no production cutover, no automatic posting; D-578 is a policy authorization only).</summary>
public sealed record MigrationPolicy(bool ApplyAuthorized = false)
{
    public static MigrationPolicy Current { get; } = new();
}

/// <summary><c>ClearsApproval</c>: the caller must clear ApprovedBy and the frozen plan hash and evidence digest when it applies this transition (Withdraw).</summary>
public sealed record MigrationTransitionResult(bool Allowed, MigrationStageState NextState, IReadOnlyList<string> Refusals, bool ClearsApproval = false);

/// <summary>
/// The stage state machine of Phase 3.27 (design section 4; owner topics 9, 11 and 12; duty profiles D-578). Pure. All four duties are always performed; the duty-coincidence rules depend on the
/// stage's frozen profile (see <see cref="MigrationDutyProfile"/>); the preparer never approves in any profile. Every action needs its permission. The company's current profile must equal the stage's
/// frozen profile (no profile change mid-flight). An empty actor id is refused; in Draft only the preparer edits, cancels or prepares. Approving needs the frozen plan hash and evidence digest;
/// applying needs the authorized capability, an unchanged plan hash, a FRESH passed reconciliation whose evidence digest (company context and profile included) equals the frozen one, a verified
/// recoverable backup, a rehearsed recovery and an open cutover period. Any change after preparation or approval needs Withdraw, then preparation and approval again. Applied and accepted stages are
/// immutable: corrections go through authorized accounting documents.
/// </summary>
public static class MigrationStageMachine
{
    public static MigrationTransitionResult Evaluate(MigrationStageSnapshot stage, MigrationTransitionRequest req, MigrationPolicy? policy = null)
    {
        policy ??= MigrationPolicy.Current;
        var refusals = new List<string>();
        if (req.ExpectedRevision != stage.Revision) return Refuse(stage, "stale_revision");
        if (req.Actor == Guid.Empty) return Refuse(stage, "actor_invalid");
        if (!Enum.IsDefined(stage.Profile)) return Refuse(stage, "duty_profile_invalid");
        if (req.CompanyProfile is not { } companyProfile || !Enum.IsDefined(companyProfile)) return Refuse(stage, "duty_profile_unknown");
        if (companyProfile != stage.Profile) return Refuse(stage, "duty_profile_changed");
        if (req.RequestsSmallCompanyFallback) return Refuse(stage, "duty_separation_fallback_not_approved");     // no ad-hoc relaxation beyond the stored profile
        var preparerOnly = stage.State == MigrationStageState.Draft && req.Action is MigrationAction.Edit or MigrationAction.Cancel or MigrationAction.Prepare;
        if (preparerOnly && (stage.PreparedBy is null || req.Actor != stage.PreparedBy)) return Refuse(stage, "not_stage_preparer");
        if (RequiredPermission(stage, req) is { } permission && !(req.Permissions?.Contains(permission) ?? false)) return Refuse(stage, "permission_denied");

        var four = stage.Profile == MigrationDutyProfile.FourPerson;
        var immutable = stage.State is MigrationStageState.Applied or MigrationStageState.Accepted;
        switch (req.Action)
        {
            case MigrationAction.Edit:
                if (immutable) return Refuse(stage, "opening_data_immutable");
                if (stage.State != MigrationStageState.Draft) return Refuse(stage, "stage_not_editable");
                return Allow(stage.State);

            case MigrationAction.Withdraw:
                if (immutable) return Refuse(stage, "opening_data_immutable");
                if (stage.State is not (MigrationStageState.Prepared or MigrationStageState.Approved)) return Refuse(stage, "invalid_transition");
                if (req.Actor != stage.PreparedBy) return Refuse(stage, "not_stage_preparer");
                return new(true, MigrationStageState.Draft, [], ClearsApproval: true);

            case MigrationAction.Cancel:
                if (immutable) return Refuse(stage, "opening_data_immutable");
                if (stage.State is not (MigrationStageState.Draft or MigrationStageState.Prepared or MigrationStageState.Approved)) return Refuse(stage, "invalid_transition");
                if (req.Actor != stage.PreparedBy && req.Actor != stage.ApprovedBy && stage.State != MigrationStageState.Draft) return Refuse(stage, "duty_separation_violation");
                return Allow(MigrationStageState.Cancelled);

            case MigrationAction.Prepare:
                if (stage.State != MigrationStageState.Draft) return Refuse(stage, immutable ? "opening_data_immutable" : "invalid_transition");
                if (!req.ReconciliationPassed) refusals.Add("reconciliation_failed");
                if (string.IsNullOrEmpty(req.PlanHash)) refusals.Add("plan_hash_missing");
                if (string.IsNullOrEmpty(req.EvidenceDigest)) refusals.Add("evidence_digest_missing");
                return refusals.Count > 0 ? new(false, stage.State, refusals) : Allow(MigrationStageState.Prepared);

            case MigrationAction.Approve or MigrationAction.Reject:
                if (stage.State != MigrationStageState.Prepared) return Refuse(stage, immutable ? "opening_data_immutable" : "invalid_transition");
                if (stage.PreparedBy is null || req.Actor == stage.PreparedBy) return Refuse(stage, "self_approval_forbidden");      // every profile
                if (req.Action == MigrationAction.Reject) return Allow(MigrationStageState.Rejected);
                if (!PlanMatches(stage, req)) return Refuse(stage, "plan_changed_since_approval");
                if (!EvidenceMatches(stage, req)) return Refuse(stage, "evidence_changed_since_approval");
                return Allow(MigrationStageState.Approved);

            case MigrationAction.Apply:
                if (stage.State != MigrationStageState.Approved) return Refuse(stage, immutable ? "opening_data_immutable" : "invalid_transition");
                if (!policy.ApplyAuthorized) refusals.Add("apply_not_authorized");
                // the approver never applies (both profiles); FourPerson: the preparer neither
                if (stage.PreparedBy is null || stage.ApprovedBy is null || req.Actor == stage.ApprovedBy || (four && req.Actor == stage.PreparedBy)) refusals.Add("duty_separation_violation");
                if (!PlanMatches(stage, req)) refusals.Add("plan_changed_since_approval");
                if (!req.ReconciliationPassed) refusals.Add("reconciliation_failed");
                if (!EvidenceMatches(stage, req)) refusals.Add("evidence_changed_since_approval");
                if (!req.BackupVerified) refusals.Add("backup_not_verified");
                if (!req.RecoveryRehearsed) refusals.Add("recovery_not_rehearsed");
                if (!req.CutoverPeriodOpen) refusals.Add("cutover_period_not_open");
                return refusals.Count > 0 ? new(false, stage.State, refusals) : Allow(MigrationStageState.Applied);

            case MigrationAction.Accept:
                if (stage.State != MigrationStageState.Applied) return Refuse(stage, "invalid_transition");
                // the accepter is never the preparer nor the applier (both profiles); FourPerson: nor the approver
                if (stage.PreparedBy is null || stage.ApprovedBy is null || stage.AppliedBy is null
                    || req.Actor == stage.PreparedBy || req.Actor == stage.AppliedBy || (four && req.Actor == stage.ApprovedBy)) refusals.Add("duty_separation_violation");
                if (!req.PostApplyReconciliationPassed) refusals.Add("post_apply_reconciliation_failed");
                return refusals.Count > 0 ? new(false, stage.State, refusals) : Allow(MigrationStageState.Accepted);

            default:
                return Refuse(stage, "invalid_transition");
        }
    }

    /// <summary>The permission an action needs. Cancel of a Prepared/Approved stage: the preparer needs the prepare permission, the approver the approve permission.</summary>
    public static string? RequiredPermission(MigrationStageSnapshot stage, MigrationTransitionRequest req) => req.Action switch
    {
        MigrationAction.Prepare or MigrationAction.Edit or MigrationAction.Withdraw => MigrationPermissions.Prepare,
        MigrationAction.Approve or MigrationAction.Reject => MigrationPermissions.Approve,
        MigrationAction.Apply => MigrationPermissions.Apply,
        MigrationAction.Accept => MigrationPermissions.Accept,
        MigrationAction.Cancel => stage.State != MigrationStageState.Draft && req.Actor == stage.ApprovedBy && req.Actor != stage.PreparedBy ? MigrationPermissions.Approve : MigrationPermissions.Prepare,
        _ => MigrationPermissions.Prepare,
    };

    /// <summary>Re-run guard (ROADMAP acceptance: no duplicate documents or balances on re-run): a new opening stage is refused when the company already has an applied or accepted opening stage.</summary>
    public static string? CanStartOpeningStage(IEnumerable<MigrationStageState> existingOpeningStages) =>
        existingOpeningStages.Any(s => s is MigrationStageState.Applied or MigrationStageState.Accepted) ? "opening_already_applied" : null;

    private static bool PlanMatches(MigrationStageSnapshot stage, MigrationTransitionRequest req) =>
        !string.IsNullOrEmpty(stage.FrozenPlanHash) && string.Equals(stage.FrozenPlanHash, req.PlanHash, StringComparison.Ordinal);

    private static bool EvidenceMatches(MigrationStageSnapshot stage, MigrationTransitionRequest req) =>
        !string.IsNullOrEmpty(stage.FrozenEvidenceDigest) && string.Equals(stage.FrozenEvidenceDigest, req.EvidenceDigest, StringComparison.Ordinal);

    private static MigrationTransitionResult Allow(MigrationStageState next) => new(true, next, []);
    private static MigrationTransitionResult Refuse(MigrationStageSnapshot stage, string code) => new(false, stage.State, [code]);
}

/// <summary>A request to change the company's stored duty profile (slice M4 stores it; this is the pure rule). <c>OpenStageStates</c>: the states of every migration stage of the company.</summary>
public sealed record DutyProfileChangeRequest(MigrationDutyProfile Current, MigrationDutyProfile Requested, Guid RequestedBy, Guid ApprovedBy, IReadOnlySet<string>? RequesterPermissions,
    IReadOnlySet<string>? ApproverPermissions, IEnumerable<MigrationStageState> StageStates, int EligibleUsers);

/// <summary>
/// Duty-profile rules (D-578): minimum users per profile, and the independent approval of a profile change, never while a migration stage is in flight (Draft, Prepared, Approved or Applied
/// awaiting acceptance).
/// </summary>
public static class MigrationDutyProfileRules
{
    /// <summary>Distinct users needed to complete a migration under the profile (unknown profile: int.MaxValue, never feasible).</summary>
    public static int MinimumUsers(MigrationDutyProfile profile) => profile switch
    {
        MigrationDutyProfile.FourPerson => 4,
        MigrationDutyProfile.TwoPerson => 2,
        _ => int.MaxValue,
    };

    /// <summary>Null when <paramref name="eligibleUsers"/> distinct users can complete a migration under the profile; otherwise a refusal code.</summary>
    public static string? Feasible(MigrationDutyProfile profile, int eligibleUsers) =>
        !Enum.IsDefined(profile) ? "duty_profile_invalid" : eligibleUsers >= MinimumUsers(profile) ? null : "duty_profile_needs_more_users";

    public static IReadOnlyList<string> EvaluateChange(DutyProfileChangeRequest r)
    {
        if (r.RequestedBy == Guid.Empty || r.ApprovedBy == Guid.Empty) return ["actor_invalid"];
        if (!Enum.IsDefined(r.Current) || !Enum.IsDefined(r.Requested)) return ["duty_profile_invalid"];
        if (r.Current == r.Requested) return ["profile_unchanged"];
        var refusals = new List<string>();
        if (r.RequestedBy == r.ApprovedBy) refusals.Add("profile_change_self_approval");
        if (!(r.RequesterPermissions?.Contains(MigrationPermissions.ProfileRequest) ?? false) || !(r.ApproverPermissions?.Contains(MigrationPermissions.ProfileApprove) ?? false)) refusals.Add("permission_denied");
        if (r.StageStates.Any(s => s is MigrationStageState.Draft or MigrationStageState.Prepared or MigrationStageState.Approved or MigrationStageState.Applied)) refusals.Add("profile_change_during_migration");
        if (Feasible(r.Requested, r.EligibleUsers) is { } f) refusals.Add(f);
        return refusals;
    }
}

public enum FiscalPeriodStatus : short { Open = 1, Closed = 2, Locked = 3 }

public sealed record FiscalPeriodInfo(DateOnly StartDate, DateOnly EndDate, FiscalPeriodStatus Status);

/// <summary>Cutover rules (design section 6; owner topic 2): one cutover on the first day of an OPEN fiscal period, in the company timezone (mandatory, no server default).</summary>
public static class MigrationCutoverRules
{
    public static string? ValidateCutover(DateOnly cutover, IReadOnlyList<FiscalPeriodInfo> periods)
    {
        var containing = periods.FirstOrDefault(p => p.StartDate <= cutover && cutover <= p.EndDate);
        if (containing is null) return "cutover_period_unknown";
        if (containing.StartDate != cutover) return "cutover_not_period_start";
        return containing.Status == FiscalPeriodStatus.Open ? null : "cutover_period_not_open";
    }

    /// <summary>True when the instant's date in the company timezone is before the cutover date. Throws nothing: an unknown or empty timezone id gives <c>timezone_unknown</c>.</summary>
    public static (bool Before, string? Refusal) IsBeforeCutover(DateTimeOffset instant, DateOnly cutover, string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId)) return (false, "timezone_unknown");
        TimeZoneInfo tz;
        try { tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return (false, "timezone_unknown"); }
        var local = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, tz).DateTime);
        return (local < cutover, null);
    }
}

public enum MigrationContentKind : short { OpeningTrialBalance = 1, OpeningOpenItems = 2, OpeningStock = 3, ApprovedOpeningEntry = 4, ReferenceHistory = 5, EffectiveHistoryTransaction = 6, Unknown = 99 }

/// <summary>
/// Trial transaction-limit classification (owner topic 8, option B): genuine opening-only content and the approved opening entry do NOT consume the limit; non-posting reference history is not a
/// posted transaction; effective-history transactions are counted (or need a paid entitlement); anything unknown is counted (fail closed). Wiring to the licensing counter and anti-circumvention
/// rules are slice M9 (PENDING-EVIDENCE).
/// </summary>
public static class MigrationTrialCounting
{
    public static bool CountsTowardTransactionLimit(MigrationContentKind kind) => kind switch
    {
        MigrationContentKind.OpeningTrialBalance or MigrationContentKind.OpeningOpenItems or MigrationContentKind.OpeningStock or MigrationContentKind.ApprovedOpeningEntry => false,
        MigrationContentKind.ReferenceHistory => false,
        _ => true,
    };
}
