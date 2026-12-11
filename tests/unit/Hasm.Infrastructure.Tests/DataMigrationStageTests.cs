using Hasm.Infrastructure.DataMigration;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.27 slice M1: stage state machine (four distinct duties, apply preconditions, immutability), cutover rules and Trial classification (pure).</summary>
public sealed class DataMigrationStageTests
{
    private static readonly Guid Preparer = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Approver = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Applier = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid Accepter = Guid.Parse("00000000-0000-0000-0000-000000000004");
    private const string Plan = "abc123";
    private const string Evidence = "ev456";
    private static readonly MigrationPolicy Authorized = new(ApplyAuthorized: true);

    private static MigrationStageSnapshot S(MigrationStageState state, long rev = 5) => new(state, rev,
        state == MigrationStageState.Draft ? null : Plan,
        Preparer,
        state is MigrationStageState.Approved or MigrationStageState.Applied or MigrationStageState.Accepted ? Approver : null,
        state is MigrationStageState.Applied or MigrationStageState.Accepted ? Applier : null,
        state == MigrationStageState.Accepted ? Accepter : null,
        state == MigrationStageState.Draft ? null : Evidence);

    private static MigrationTransitionRequest Apply(Guid actor, bool backup = true, bool rehearsed = true, bool open = true, string plan = Plan, string evidence = Evidence, bool reconciled = true) =>
        new(MigrationAction.Apply, actor, 5, plan, ReconciliationPassed: reconciled, BackupVerified: backup, RecoveryRehearsed: rehearsed, CutoverPeriodOpen: open, EvidenceDigest: evidence);

    [Fact]
    public void Happy_path_with_four_distinct_users()
    {
        var p = MigrationStageMachine.Evaluate(S(MigrationStageState.Draft), new(MigrationAction.Prepare, Preparer, 5, Plan, ReconciliationPassed: true, EvidenceDigest: Evidence));
        Assert.True(p.Allowed); Assert.Equal(MigrationStageState.Prepared, p.NextState);
        var a = MigrationStageMachine.Evaluate(S(MigrationStageState.Prepared), new(MigrationAction.Approve, Approver, 5, Plan, EvidenceDigest: Evidence));
        Assert.True(a.Allowed); Assert.Equal(MigrationStageState.Approved, a.NextState);
        var x = MigrationStageMachine.Evaluate(S(MigrationStageState.Approved), Apply(Applier), Authorized);
        Assert.True(x.Allowed, string.Join(",", x.Refusals)); Assert.Equal(MigrationStageState.Applied, x.NextState);
        var c = MigrationStageMachine.Evaluate(S(MigrationStageState.Applied), new(MigrationAction.Accept, Accepter, 5, PostApplyReconciliationPassed: true));
        Assert.True(c.Allowed); Assert.Equal(MigrationStageState.Accepted, c.NextState);
    }

    [Fact]
    public void Apply_is_not_authorized_in_this_phase_by_default()
    {
        var r = MigrationStageMachine.Evaluate(S(MigrationStageState.Approved), Apply(Applier));
        Assert.False(r.Allowed);
        Assert.Equal(["apply_not_authorized"], r.Refusals);
        Assert.False(MigrationPolicy.Current.ApplyAuthorized);
    }

    [Fact]
    public void Prepare_needs_a_passed_reconciliation_and_a_plan_hash()
    {
        var r = MigrationStageMachine.Evaluate(S(MigrationStageState.Draft), new(MigrationAction.Prepare, Preparer, 5, null, ReconciliationPassed: false));
        Assert.Equal(["reconciliation_failed", "plan_hash_missing", "evidence_digest_missing"], r.Refusals);
    }

    [Fact]
    public void The_preparer_never_approves_or_rejects_their_own_migration()
    {
        Assert.Equal(["self_approval_forbidden"], MigrationStageMachine.Evaluate(S(MigrationStageState.Prepared), new(MigrationAction.Approve, Preparer, 5, Plan)).Refusals);
        Assert.Equal(["self_approval_forbidden"], MigrationStageMachine.Evaluate(S(MigrationStageState.Prepared), new(MigrationAction.Reject, Preparer, 5)).Refusals);
        Assert.Equal(MigrationStageState.Rejected, MigrationStageMachine.Evaluate(S(MigrationStageState.Prepared), new(MigrationAction.Reject, Approver, 5)).NextState);
    }

    [Fact]
    public void Approval_binds_the_frozen_plan_hash()
    {
        Assert.Equal(["plan_changed_since_approval"], MigrationStageMachine.Evaluate(S(MigrationStageState.Prepared), new(MigrationAction.Approve, Approver, 5, "other", EvidenceDigest: Evidence)).Refusals);
        Assert.Equal(["evidence_changed_since_approval"], MigrationStageMachine.Evaluate(S(MigrationStageState.Prepared), new(MigrationAction.Approve, Approver, 5, Plan, EvidenceDigest: "other")).Refusals);
        Assert.Contains("plan_changed_since_approval", MigrationStageMachine.Evaluate(S(MigrationStageState.Approved), Apply(Applier, plan: "other"), Authorized).Refusals);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Applier_differs_from_preparer_and_approver(int who)
    {
        var actor = who == 1 ? Preparer : Approver;
        Assert.Equal(["duty_separation_violation"], MigrationStageMachine.Evaluate(S(MigrationStageState.Approved), Apply(actor), Authorized).Refusals);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Accepter_differs_from_every_earlier_duty(int who)
    {
        var actor = who switch { 1 => Preparer, 2 => Approver, _ => Applier };
        Assert.Equal(["duty_separation_violation"], MigrationStageMachine.Evaluate(S(MigrationStageState.Applied), new(MigrationAction.Accept, actor, 5, PostApplyReconciliationPassed: true)).Refusals);
    }

    [Fact]
    public void Accept_needs_a_passed_post_apply_reconciliation() =>
        Assert.Equal(["post_apply_reconciliation_failed"], MigrationStageMachine.Evaluate(S(MigrationStageState.Applied), new(MigrationAction.Accept, Accepter, 5)).Refusals);

    [Fact]
    public void Apply_needs_verified_backup_rehearsed_recovery_and_an_open_cutover_period()
    {
        var r = MigrationStageMachine.Evaluate(S(MigrationStageState.Approved), Apply(Applier, backup: false, rehearsed: false, open: false), Authorized);
        Assert.Equal(["backup_not_verified", "recovery_not_rehearsed", "cutover_period_not_open"], r.Refusals);
        Assert.Equal(["recovery_not_rehearsed"], MigrationStageMachine.Evaluate(S(MigrationStageState.Approved), Apply(Applier, rehearsed: false), Authorized).Refusals);
    }

    [Fact]
    public void Small_company_fallback_is_not_approved()
    {
        var r = MigrationStageMachine.Evaluate(S(MigrationStageState.Approved), Apply(Approver) with { RequestsSmallCompanyFallback = true }, Authorized);
        Assert.Equal(["duty_separation_fallback_not_approved"], r.Refusals);
    }

    [Theory]
    [InlineData(MigrationStageState.Applied, MigrationAction.Edit)]
    [InlineData(MigrationStageState.Accepted, MigrationAction.Edit)]
    [InlineData(MigrationStageState.Applied, MigrationAction.Cancel)]
    [InlineData(MigrationStageState.Accepted, MigrationAction.Cancel)]
    [InlineData(MigrationStageState.Applied, MigrationAction.Prepare)]
    [InlineData(MigrationStageState.Accepted, MigrationAction.Approve)]
    [InlineData(MigrationStageState.Accepted, MigrationAction.Apply)]
    public void Applied_and_accepted_opening_data_is_immutable(MigrationStageState state, MigrationAction action) =>
        Assert.Equal(["opening_data_immutable"], MigrationStageMachine.Evaluate(S(state), new(action, Accepter, 5, Plan, true, true, true, true, true, EvidenceDigest: Evidence), Authorized).Refusals);

    [Theory]
    [InlineData(MigrationStageState.Draft, MigrationAction.Approve)]
    [InlineData(MigrationStageState.Draft, MigrationAction.Apply)]
    [InlineData(MigrationStageState.Prepared, MigrationAction.Apply)]
    [InlineData(MigrationStageState.Approved, MigrationAction.Accept)]
    [InlineData(MigrationStageState.Rejected, MigrationAction.Approve)]
    [InlineData(MigrationStageState.Cancelled, MigrationAction.Prepare)]
    [InlineData(MigrationStageState.Rejected, MigrationAction.Cancel)]
    public void Invalid_transitions_are_refused(MigrationStageState state, MigrationAction action) =>
        Assert.Equal(["invalid_transition"], MigrationStageMachine.Evaluate(new(state, 5, Plan, Preparer, Approver, null, null), new(action, Accepter, 5, Plan, true, true, true, true, true, EvidenceDigest: Evidence), Authorized).Refusals);

    [Fact]
    public void Apply_recomputes_the_reconciliation_and_needs_the_frozen_evidence_digest()
    {
        // review M-3: a context or data change after approval changes the fresh digest and blocks BEFORE any write
        Assert.Equal(["evidence_changed_since_approval"], MigrationStageMachine.Evaluate(S(MigrationStageState.Approved), Apply(Applier, evidence: "changed"), Authorized).Refusals);
        Assert.Equal(["reconciliation_failed"], MigrationStageMachine.Evaluate(S(MigrationStageState.Approved), Apply(Applier, reconciled: false), Authorized).Refusals);
        Assert.Equal(["evidence_changed_since_approval"], MigrationStageMachine.Evaluate(S(MigrationStageState.Approved) with { FrozenEvidenceDigest = null }, Apply(Applier), Authorized).Refusals);
    }

    [Fact]
    public void Empty_actor_is_refused_everywhere()
    {
        foreach (var state in new[] { MigrationStageState.Draft, MigrationStageState.Prepared, MigrationStageState.Approved, MigrationStageState.Applied })
            foreach (var action in Enum.GetValues<MigrationAction>())
                Assert.Equal(["actor_invalid"], MigrationStageMachine.Evaluate(S(state), new(action, Guid.Empty, 5, Plan, true, true, true, true, true, EvidenceDigest: Evidence), Authorized).Refusals);
    }

    [Theory]
    [InlineData(MigrationAction.Edit)]
    [InlineData(MigrationAction.Cancel)]
    [InlineData(MigrationAction.Prepare)]
    public void Only_the_preparer_works_on_a_draft(MigrationAction action)
    {
        var req = new MigrationTransitionRequest(action, Approver, 5, Plan, ReconciliationPassed: true, EvidenceDigest: Evidence);
        Assert.Equal(["not_stage_preparer"], MigrationStageMachine.Evaluate(S(MigrationStageState.Draft), req).Refusals);
        Assert.Equal(["not_stage_preparer"], MigrationStageMachine.Evaluate(S(MigrationStageState.Draft) with { PreparedBy = null }, req with { Actor = Preparer }).Refusals);
        Assert.True(MigrationStageMachine.Evaluate(S(MigrationStageState.Draft), req with { Actor = Preparer }).Allowed);
    }

    [Fact]
    public void Edit_only_in_draft_and_stale_revisions_refused()
    {
        Assert.True(MigrationStageMachine.Evaluate(S(MigrationStageState.Draft), new(MigrationAction.Edit, Preparer, 5)).Allowed);
        Assert.Equal(["stage_not_editable"], MigrationStageMachine.Evaluate(S(MigrationStageState.Prepared), new(MigrationAction.Edit, Preparer, 5)).Refusals);
        Assert.Equal(["stale_revision"], MigrationStageMachine.Evaluate(S(MigrationStageState.Draft), new(MigrationAction.Edit, Preparer, 4)).Refusals);
    }

    [Fact]
    public void Cancel_before_apply_by_preparer_or_approver_only()
    {
        Assert.Equal(MigrationStageState.Cancelled, MigrationStageMachine.Evaluate(S(MigrationStageState.Approved), new(MigrationAction.Cancel, Approver, 5)).NextState);
        Assert.Equal(MigrationStageState.Cancelled, MigrationStageMachine.Evaluate(S(MigrationStageState.Prepared), new(MigrationAction.Cancel, Preparer, 5)).NextState);
        Assert.Equal(["duty_separation_violation"], MigrationStageMachine.Evaluate(S(MigrationStageState.Prepared), new(MigrationAction.Cancel, Applier, 5)).Refusals);
    }

    [Fact]
    public void A_second_opening_stage_is_refused_after_an_applied_one()
    {
        Assert.Equal("opening_already_applied", MigrationStageMachine.CanStartOpeningStage([MigrationStageState.Cancelled, MigrationStageState.Applied]));
        Assert.Equal("opening_already_applied", MigrationStageMachine.CanStartOpeningStage([MigrationStageState.Accepted]));
        Assert.Null(MigrationStageMachine.CanStartOpeningStage([MigrationStageState.Rejected, MigrationStageState.Cancelled]));
    }

    // ------------------------------------------------------------------------------------------------------------------------------ cutover

    private static readonly FiscalPeriodInfo[] Periods =
    [
        new(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), FiscalPeriodStatus.Closed),
        new(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), FiscalPeriodStatus.Open),
        new(new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28), FiscalPeriodStatus.Locked),
    ];

    [Fact]
    public void Cutover_must_be_the_first_day_of_an_open_period()
    {
        Assert.Null(MigrationCutoverRules.ValidateCutover(new DateOnly(2027, 1, 1), Periods));
        Assert.Equal("cutover_not_period_start", MigrationCutoverRules.ValidateCutover(new DateOnly(2027, 1, 2), Periods));
        Assert.Equal("cutover_period_not_open", MigrationCutoverRules.ValidateCutover(new DateOnly(2026, 12, 1), Periods));
        Assert.Equal("cutover_period_not_open", MigrationCutoverRules.ValidateCutover(new DateOnly(2027, 2, 1), Periods));
        Assert.Equal("cutover_period_unknown", MigrationCutoverRules.ValidateCutover(new DateOnly(2028, 1, 1), Periods));
    }

    [Fact]
    public void Cutover_side_is_decided_in_the_company_timezone()
    {
        var cutover = new DateOnly(2027, 1, 1);
        // 2026-12-31 23:30 UTC is already 2027-01-01 in Damascus (UTC+3) but still 2026-12-31 in UTC-5
        var instant = new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero);
        Assert.Equal((false, (string?)null), MigrationCutoverRules.IsBeforeCutover(instant, cutover, "Asia/Damascus"));
        Assert.Equal((true, (string?)null), MigrationCutoverRules.IsBeforeCutover(instant, cutover, "America/New_York"));
        Assert.Equal((false, "timezone_unknown"), MigrationCutoverRules.IsBeforeCutover(instant, cutover, "Mars/Olympus"));
        Assert.Equal((false, "timezone_unknown"), MigrationCutoverRules.IsBeforeCutover(instant, cutover, null));
    }

    [Fact]
    public void Cutover_date_comparison_survives_a_dst_transition()
    {
        // Europe/Vienna springs forward at 2027-03-28 02:00 local; the day boundary is unaffected
        var cutover = new DateOnly(2027, 3, 28);
        Assert.True(MigrationCutoverRules.IsBeforeCutover(new DateTimeOffset(2027, 3, 27, 22, 59, 59, TimeSpan.Zero), cutover, "Europe/Vienna").Before);
        Assert.False(MigrationCutoverRules.IsBeforeCutover(new DateTimeOffset(2027, 3, 27, 23, 0, 0, TimeSpan.Zero), cutover, "Europe/Vienna").Before);
    }

    // ------------------------------------------------------------------------------------------------------------------------------ Trial

    [Theory]
    [InlineData(MigrationContentKind.OpeningTrialBalance, false)]
    [InlineData(MigrationContentKind.OpeningOpenItems, false)]
    [InlineData(MigrationContentKind.OpeningStock, false)]
    [InlineData(MigrationContentKind.ApprovedOpeningEntry, false)]
    [InlineData(MigrationContentKind.ReferenceHistory, false)]
    [InlineData(MigrationContentKind.EffectiveHistoryTransaction, true)]
    [InlineData(MigrationContentKind.Unknown, true)]
    [InlineData((MigrationContentKind)42, true)]
    public void Trial_counting_follows_owner_topic_8(MigrationContentKind kind, bool counted) =>
        Assert.Equal(counted, MigrationTrialCounting.CountsTowardTransactionLimit(kind));
}
