namespace Hasm.Infrastructure.DataMigration;

public enum MigrationStageState : short { Draft = 1, Prepared = 2, Approved = 3, Applied = 4, Accepted = 5, Rejected = 6, Cancelled = 7 }

public enum MigrationAction : short { Prepare = 1, Approve = 2, Reject = 3, Apply = 4, Accept = 5, Cancel = 6, Edit = 7 }

/// <summary>The persisted facts of one stage the rules need. <c>PreparedBy</c> is the user who created the draft and owns the prepare duty (set at creation); the other actor ids are the users that
/// performed each later duty (null = not yet performed). <c>FrozenPlanHash</c> and <c>FrozenEvidenceDigest</c> are frozen at Prepare.</summary>
public sealed record MigrationStageSnapshot(MigrationStageState State, long Revision, string? FrozenPlanHash, Guid? PreparedBy, Guid? ApprovedBy, Guid? AppliedBy, Guid? AcceptedBy,
    string? FrozenEvidenceDigest = null);

/// <summary>A requested transition and the evidence it presents. Flags are facts established by the caller (server side), never by the client.</summary>
/// <para><c>EvidenceDigest</c> is the digest of a reconciliation computed FRESHLY for this request (with the current company context); <c>ReconciliationPassed</c> is that reconciliation's outcome.</para>
public sealed record MigrationTransitionRequest(MigrationAction Action, Guid Actor, long ExpectedRevision, string? PlanHash = null, bool ReconciliationPassed = false,
    bool BackupVerified = false, bool RecoveryRehearsed = false, bool CutoverPeriodOpen = false, bool PostApplyReconciliationPassed = false, bool RequestsSmallCompanyFallback = false,
    string? EvidenceDigest = null);

/// <summary>Configuration the rules read. <c>ApplyAuthorized</c> is OFF in this phase (owner, 3.27 scope: no production cutover, no automatic posting).</summary>
public sealed record MigrationPolicy(bool ApplyAuthorized = false)
{
    public static MigrationPolicy Current { get; } = new();
}

public sealed record MigrationTransitionResult(bool Allowed, MigrationStageState NextState, IReadOnlyList<string> Refusals);

/// <summary>
/// The stage state machine of Phase 3.27 (design section 4; owner topics 9, 11 and 12). Pure. Four duties (prepare, approve, apply, accept) are performed by four DISTINCT users; the preparer never
/// approves; no small-company fallback exists until one is approved; an empty actor id is refused; in Draft only the preparer edits, cancels or prepares. Approving needs the frozen plan hash and
/// evidence digest; applying needs the authorized capability, an unchanged plan hash, a FRESH passed reconciliation whose evidence digest (company context included) equals the frozen one, a verified
/// recoverable backup, a rehearsed recovery and an open cutover period. Applied and accepted stages are immutable: corrections go through authorized accounting documents.
/// </summary>
public static class MigrationStageMachine
{
    public static MigrationTransitionResult Evaluate(MigrationStageSnapshot stage, MigrationTransitionRequest req, MigrationPolicy? policy = null)
    {
        policy ??= MigrationPolicy.Current;
        var refusals = new List<string>();
        if (req.ExpectedRevision != stage.Revision) return Refuse(stage, "stale_revision");
        if (req.Actor == Guid.Empty) return Refuse(stage, "actor_invalid");
        if (req.RequestsSmallCompanyFallback) return Refuse(stage, "duty_separation_fallback_not_approved");
        var preparerOnly = stage.State == MigrationStageState.Draft && req.Action is MigrationAction.Edit or MigrationAction.Cancel or MigrationAction.Prepare;
        if (preparerOnly && (stage.PreparedBy is null || req.Actor != stage.PreparedBy)) return Refuse(stage, "not_stage_preparer");

        var immutable = stage.State is MigrationStageState.Applied or MigrationStageState.Accepted;
        switch (req.Action)
        {
            case MigrationAction.Edit:
                if (immutable) return Refuse(stage, "opening_data_immutable");
                if (stage.State != MigrationStageState.Draft) return Refuse(stage, "stage_not_editable");
                return Allow(stage.State);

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
                if (stage.PreparedBy is null || req.Actor == stage.PreparedBy) return Refuse(stage, "self_approval_forbidden");
                if (req.Action == MigrationAction.Reject) return Allow(MigrationStageState.Rejected);
                if (!PlanMatches(stage, req)) return Refuse(stage, "plan_changed_since_approval");
                if (!EvidenceMatches(stage, req)) return Refuse(stage, "evidence_changed_since_approval");
                return Allow(MigrationStageState.Approved);

            case MigrationAction.Apply:
                if (stage.State != MigrationStageState.Approved) return Refuse(stage, immutable ? "opening_data_immutable" : "invalid_transition");
                if (!policy.ApplyAuthorized) refusals.Add("apply_not_authorized");
                if (stage.PreparedBy is null || stage.ApprovedBy is null || req.Actor == stage.PreparedBy || req.Actor == stage.ApprovedBy) refusals.Add("duty_separation_violation");
                if (!PlanMatches(stage, req)) refusals.Add("plan_changed_since_approval");
                if (!req.ReconciliationPassed) refusals.Add("reconciliation_failed");
                if (!EvidenceMatches(stage, req)) refusals.Add("evidence_changed_since_approval");
                if (!req.BackupVerified) refusals.Add("backup_not_verified");
                if (!req.RecoveryRehearsed) refusals.Add("recovery_not_rehearsed");
                if (!req.CutoverPeriodOpen) refusals.Add("cutover_period_not_open");
                return refusals.Count > 0 ? new(false, stage.State, refusals) : Allow(MigrationStageState.Applied);

            case MigrationAction.Accept:
                if (stage.State != MigrationStageState.Applied) return Refuse(stage, "invalid_transition");
                if (stage.PreparedBy is null || stage.ApprovedBy is null || stage.AppliedBy is null
                    || req.Actor == stage.PreparedBy || req.Actor == stage.ApprovedBy || req.Actor == stage.AppliedBy) refusals.Add("duty_separation_violation");
                if (!req.PostApplyReconciliationPassed) refusals.Add("post_apply_reconciliation_failed");
                return refusals.Count > 0 ? new(false, stage.State, refusals) : Allow(MigrationStageState.Accepted);

            default:
                return Refuse(stage, "invalid_transition");
        }
    }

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
