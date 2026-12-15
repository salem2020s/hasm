namespace Hasm.Infrastructure.DataMigration.Apply;

/// <summary>The persisted record of one migration stage (DATA-10 / T-MIG-002, design section 8: "stage record, cutover record, plan hash, duty actors, evidence digests"). The production store needs company SQL that is NOT authorized and NOT installed; this
/// application layer is written against the <see cref="IMigrationStageStore"/> port and tested with a fake. Nothing here creates a schema.</summary>
public sealed record MigrationStageRecord(Guid Id, Guid CompanyId, MigrationStageState State, long Revision, string? FrozenPlanHash, string? FrozenEvidenceDigest, Guid PreparedBy, Guid? ApprovedBy, Guid? AppliedBy,
    Guid? AcceptedBy, MigrationDutyProfile Profile, DateOnly Cutover, string TimeZoneId, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc)
{
    public MigrationStageSnapshot ToSnapshot() => new(State, Revision, FrozenPlanHash, PreparedBy, ApprovedBy, AppliedBy, AcceptedBy, FrozenEvidenceDigest, Profile);
}

/// <summary>One audit row of a stage transition (ids, actions and codes only; never file content). Written in the SAME unit as the state change.</summary>
public sealed record MigrationStageEvent(Guid StageId, Guid CompanyId, MigrationAction Action, MigrationStageState From, MigrationStageState To, Guid Actor, long NewRevision, DateTimeOffset AtUtc);

/// <summary>Port: stage persistence. <see cref="TryCommitAsync"/> is ONE atomic compare-and-set on the revision together with the audit event; false = the revision moved (a concurrent writer won), nothing was written.</summary>
public interface IMigrationStageStore
{
    Task<MigrationStageRecord?> GetAsync(Guid companyId, Guid stageId, CancellationToken ct = default);
    Task<IReadOnlyList<MigrationStageState>> OpeningStageStatesAsync(Guid companyId, CancellationToken ct = default);
    /// <summary>Creates the record (revision 1) with its creation event; false when the company already has an open or applied opening stage (the store enforces it atomically).</summary>
    Task<bool> TryCreateAsync(MigrationStageRecord stage, MigrationStageEvent created, CancellationToken ct = default);
    Task<bool> TryCommitAsync(MigrationStageRecord updated, long expectedRevision, MigrationStageEvent evt, CancellationToken ct = default);
}

/// <summary>Port: the actor's CURRENT permissions in the company, read server side on every call (never taken from a request).</summary>
public interface IMigrationPermissionSource { Task<IReadOnlySet<string>> PermissionsAsync(Guid companyId, Guid userId, CancellationToken ct = default); }

/// <summary>Port: the company's stored duty profile now (null = unknown, refused). No production source exists yet (the setting needs SQL, M4).</summary>
public interface IMigrationDutyProfileSource { Task<MigrationDutyProfile?> CurrentAsync(Guid companyId, CancellationToken ct = default); }

/// <summary>Facts the SERVER established for a transition (never client claims): the analysis outputs recomputed for this request and the preconditions of an apply.</summary>
public sealed record MigrationTransitionEvidence(string? PlanHash = null, string? EvidenceDigest = null, bool ReconciliationPassed = false, bool BackupVerified = false, bool RecoveryRehearsed = false,
    bool CutoverPeriodOpen = false, bool PostApplyReconciliationPassed = false);

public sealed record MigrationStageResult(bool IsOk, MigrationStageRecord? Stage, IReadOnlyList<string> Refusals)
{
    public static MigrationStageResult Ok(MigrationStageRecord s) => new(true, s, []);
    public static MigrationStageResult Refused(params string[] codes) => new(false, null, codes);
}

/// <summary>
/// DATA-10 (T-MIG-002): the application service over the pure <see cref="MigrationStageMachine"/>. Every transition: company-scoped load (another company's stage is <c>stage_not_found</c>, never visible), the actor's permissions and the company
/// duty profile re-read server side, the machine decides, then ONE atomic compare-and-set with its audit event (a lost race is <c>stale_revision</c>; nothing is partially written). Approval and frozen hashes are set or cleared EXACTLY as
/// the machine says (Prepare freezes plan hash and evidence digest; Withdraw clears approval and both; Approve/Apply/Accept record the actor). <c>ApplyAuthorized</c> stays false in the default policy (D-214): an apply is refused, never executed here.
/// </summary>
/// <summary>Wraps the stage commit: the executor receives the compare-and-set and must run it inside the unit that also writes the business effect (DATA-15); false = nothing committed.</summary>
public delegate Task<bool> StageCommitExecutor(Func<CancellationToken, Task<bool>> commit, CancellationToken ct);

public sealed class MigrationStageService(IMigrationStageStore store, IMigrationPermissionSource permissions, IMigrationDutyProfileSource profiles, TimeProvider clock, MigrationPolicy? policy = null)
{
    private readonly MigrationPolicy _policy = policy ?? MigrationPolicy.Current;

    public async Task<MigrationStageResult> CreateDraftAsync(Guid companyId, Guid actor, DateOnly cutover, string? timeZoneId, CancellationToken ct = default)
    {
        if (companyId == Guid.Empty || actor == Guid.Empty) return MigrationStageResult.Refused("actor_invalid");
        if (string.IsNullOrWhiteSpace(timeZoneId)) return MigrationStageResult.Refused("timezone_unknown");
        var perms = await permissions.PermissionsAsync(companyId, actor, ct);
        if (!perms.Contains(MigrationPermissions.Prepare)) return MigrationStageResult.Refused("permission_denied");
        if (await profiles.CurrentAsync(companyId, ct) is not { } profile || !Enum.IsDefined(profile)) return MigrationStageResult.Refused("duty_profile_unknown");
        if (MigrationStageMachine.CanStartOpeningStage(await store.OpeningStageStatesAsync(companyId, ct)) is { } blocked) return MigrationStageResult.Refused(blocked);
        var now = clock.GetUtcNow();
        var stage = new MigrationStageRecord(Guid.NewGuid(), companyId, MigrationStageState.Draft, 1, null, null, actor, null, null, null, profile, cutover, timeZoneId, now, now);
        var created = new MigrationStageEvent(stage.Id, companyId, MigrationAction.Edit, MigrationStageState.Draft, MigrationStageState.Draft, actor, 1, now);
        return await store.TryCreateAsync(stage, created, ct) ? MigrationStageResult.Ok(stage) : MigrationStageResult.Refused("opening_already_applied");
    }

    public async Task<MigrationStageResult> TransitionAsync(Guid companyId, Guid stageId, Guid actor, MigrationAction action, long expectedRevision, MigrationTransitionEvidence? evidence = null, StageCommitExecutor? executor = null, CancellationToken ct = default)
    {
        evidence ??= new MigrationTransitionEvidence();
        var stage = await store.GetAsync(companyId, stageId, ct);
        if (stage is null || stage.CompanyId != companyId) return MigrationStageResult.Refused("stage_not_found");
        var perms = await permissions.PermissionsAsync(companyId, actor, ct);
        var current = await profiles.CurrentAsync(companyId, ct);
        var request = new MigrationTransitionRequest(action, actor, expectedRevision, evidence.PlanHash, evidence.ReconciliationPassed, evidence.BackupVerified, evidence.RecoveryRehearsed, evidence.CutoverPeriodOpen,
            evidence.PostApplyReconciliationPassed, false, evidence.EvidenceDigest, current, perms);
        var snapshot = stage.ToSnapshot();
        var decision = MigrationStageMachine.Evaluate(snapshot, request, _policy);
        if (!decision.Allowed) return new MigrationStageResult(false, null, decision.Refusals);

        var now = clock.GetUtcNow();
        var next = stage with { State = decision.NextState, Revision = stage.Revision + 1, UpdatedAtUtc = now };
        switch (action)
        {
            case MigrationAction.Prepare: next = next with { FrozenPlanHash = evidence.PlanHash, FrozenEvidenceDigest = evidence.EvidenceDigest }; break;
            case MigrationAction.Approve: next = next with { ApprovedBy = actor }; break;
            case MigrationAction.Apply: next = next with { AppliedBy = actor }; break;
            case MigrationAction.Accept: next = next with { AcceptedBy = actor }; break;
        }
        if (decision.ClearsApproval) next = next with { ApprovedBy = null, FrozenPlanHash = null, FrozenEvidenceDigest = null };
        var evt = new MigrationStageEvent(stage.Id, companyId, action, stage.State, next.State, actor, next.Revision, now);
        Task<bool> Commit(CancellationToken c) => store.TryCommitAsync(next, expectedRevision, evt, c);
        var committed = executor is null ? await Commit(ct) : await executor(Commit, ct);
        return committed ? MigrationStageResult.Ok(next) : MigrationStageResult.Refused("stale_revision");
    }
}
