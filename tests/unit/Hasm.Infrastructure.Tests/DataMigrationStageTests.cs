using Hasm.Infrastructure.DataMigration;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.27 slice M1: stage state machine (duty profiles of D-578, apply preconditions, immutability, permissions), cutover rules and Trial classification (pure).
/// Acceptance-test ids AT-327-DUTY-nn are listed in docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md section 4.</summary>
public sealed class DataMigrationStageTests
{
    private static readonly Guid Preparer = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Approver = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Applier = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid Accepter = Guid.Parse("00000000-0000-0000-0000-000000000004");
    private static readonly Guid Outsider = Guid.Parse("00000000-0000-0000-0000-000000000005");
    private const string Plan = "abc123";
    private const string Evidence = "ev456";
    private static readonly MigrationPolicy Authorized = new(ApplyAuthorized: true);
    private const MigrationDutyProfile Four = MigrationDutyProfile.FourPerson;
    private const MigrationDutyProfile Two = MigrationDutyProfile.TwoPerson;
    private static readonly IReadOnlySet<string> All = new HashSet<string> { MigrationPermissions.Prepare, MigrationPermissions.Approve, MigrationPermissions.Apply, MigrationPermissions.Accept };

    /// <summary>A stage in <paramref name="state"/> with the duties performed so far by the given users (defaults: four distinct users).</summary>
    private static MigrationStageSnapshot S(MigrationStageState state, MigrationDutyProfile profile = Four, Guid? approvedBy = null, Guid? appliedBy = null, long rev = 5) => new(state, rev,
        state == MigrationStageState.Draft ? null : Plan,
        Preparer,
        state is MigrationStageState.Approved or MigrationStageState.Applied or MigrationStageState.Accepted ? approvedBy ?? Approver : null,
        state is MigrationStageState.Applied or MigrationStageState.Accepted ? appliedBy ?? Applier : null,
        state == MigrationStageState.Accepted ? Accepter : null,
        state == MigrationStageState.Draft ? null : Evidence,
        profile);

    /// <summary>A fully evidenced request: current company profile = <paramref name="companyProfile"/> (default: the stage's), every permission, plan and evidence matching, all preconditions true.</summary>
    private static MigrationTransitionRequest R(MigrationAction action, Guid actor, MigrationDutyProfile companyProfile = Four, IReadOnlySet<string>? perms = null, string plan = Plan,
        string? evidence = Evidence, bool reconciled = true, bool backup = true, bool rehearsed = true, bool open = true, bool postApply = true) =>
        new(action, actor, 5, plan, reconciled, backup, rehearsed, open, postApply, EvidenceDigest: evidence, CompanyProfile: companyProfile, Permissions: perms ?? All);

    private static MigrationTransitionResult E(MigrationStageSnapshot s, MigrationTransitionRequest r, MigrationPolicy? p = null) => MigrationStageMachine.Evaluate(s, r, p ?? Authorized);
    private static IReadOnlyList<string> Refusals(MigrationStageSnapshot s, MigrationTransitionRequest r, MigrationPolicy? p = null) => E(s, r, p).Refusals;

    // ------------------------------------------------------------------------------------------------------------------------------ both profiles: happy paths

    [Fact]
    public void AT_327_DUTY_01_four_person_profile_completes_with_four_distinct_users()
    {
        var p = E(S(MigrationStageState.Draft), R(MigrationAction.Prepare, Preparer));
        Assert.True(p.Allowed); Assert.Equal(MigrationStageState.Prepared, p.NextState);
        Assert.Equal(MigrationStageState.Approved, E(S(MigrationStageState.Prepared), R(MigrationAction.Approve, Approver)).NextState);
        var x = E(S(MigrationStageState.Approved), R(MigrationAction.Apply, Applier));
        Assert.True(x.Allowed, string.Join(",", x.Refusals)); Assert.Equal(MigrationStageState.Applied, x.NextState);
        Assert.Equal(MigrationStageState.Accepted, E(S(MigrationStageState.Applied), R(MigrationAction.Accept, Accepter)).NextState);
    }

    [Fact]
    public void AT_327_DUTY_02_trial_two_user_company_completes_the_two_person_profile()
    {
        // two users only: A prepares and applies, B approves and accepts
        Guid a = Preparer, b = Approver;
        Assert.Null(MigrationDutyProfileRules.Feasible(Two, 2));
        Assert.Equal(MigrationStageState.Prepared, E(S(MigrationStageState.Draft, Two), R(MigrationAction.Prepare, a, Two)).NextState);
        Assert.Equal(MigrationStageState.Approved, E(S(MigrationStageState.Prepared, Two), R(MigrationAction.Approve, b, Two)).NextState);
        var x = E(S(MigrationStageState.Approved, Two, approvedBy: b), R(MigrationAction.Apply, a, Two));
        Assert.True(x.Allowed, string.Join(",", x.Refusals));
        var c = E(S(MigrationStageState.Applied, Two, approvedBy: b, appliedBy: a), R(MigrationAction.Accept, b, Two));
        Assert.True(c.Allowed, string.Join(",", c.Refusals)); Assert.Equal(MigrationStageState.Accepted, c.NextState);
    }

    [Fact]
    public void AT_327_DUTY_03_trial_two_user_company_cannot_use_four_person_and_no_profile_needs_fewer_than_two()
    {
        Assert.Equal("duty_profile_needs_more_users", MigrationDutyProfileRules.Feasible(Four, 2));
        Assert.Equal("duty_profile_needs_more_users", MigrationDutyProfileRules.Feasible(Two, 1));
        Assert.Null(MigrationDutyProfileRules.Feasible(Four, 4));
        Assert.Equal("duty_profile_invalid", MigrationDutyProfileRules.Feasible((MigrationDutyProfile)3, 100));
        Assert.Equal(2, MigrationDutyProfileRules.MinimumUsers(Two));
        Assert.Equal(4, MigrationDutyProfileRules.MinimumUsers(Four));
        Assert.Equal(int.MaxValue, MigrationDutyProfileRules.MinimumUsers((MigrationDutyProfile)0));
        Assert.Equal(2, Enum.GetValues<MigrationDutyProfile>().Length);       // no one-person or reduced-duty profile exists
    }

    [Fact]
    public void AT_327_DUTY_04_no_duty_can_be_skipped_in_either_profile()
    {
        foreach (var profile in new[] { Four, Two })
        {
            Assert.Equal(["invalid_transition"], Refusals(S(MigrationStageState.Draft, profile), R(MigrationAction.Approve, Approver, profile)));
            Assert.Equal(["invalid_transition"], Refusals(S(MigrationStageState.Prepared, profile), R(MigrationAction.Apply, Applier, profile)));
            Assert.Equal(["invalid_transition"], Refusals(S(MigrationStageState.Approved, profile), R(MigrationAction.Accept, Accepter, profile)));
            Assert.Equal(["invalid_transition"], Refusals(S(MigrationStageState.Draft, profile), R(MigrationAction.Accept, Accepter, profile)));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------ actor-role matrix

    [Theory]
    [InlineData(MigrationDutyProfile.FourPerson)]
    [InlineData(MigrationDutyProfile.TwoPerson)]
    public void AT_327_DUTY_05_the_preparer_never_approves_or_rejects_in_any_profile(MigrationDutyProfile profile)
    {
        Assert.Equal(["self_approval_forbidden"], Refusals(S(MigrationStageState.Prepared, profile), R(MigrationAction.Approve, Preparer, profile)));
        Assert.Equal(["self_approval_forbidden"], Refusals(S(MigrationStageState.Prepared, profile), R(MigrationAction.Reject, Preparer, profile)));
        Assert.Equal(["self_approval_forbidden"], Refusals(S(MigrationStageState.Prepared, profile) with { PreparedBy = null }, R(MigrationAction.Approve, Approver, profile)));
        Assert.Equal(MigrationStageState.Rejected, E(S(MigrationStageState.Prepared, profile), R(MigrationAction.Reject, Approver, profile)).NextState);
    }

    [Theory]
    [InlineData(MigrationDutyProfile.FourPerson)]
    [InlineData(MigrationDutyProfile.TwoPerson)]
    public void AT_327_DUTY_06_the_approver_never_applies_in_any_profile(MigrationDutyProfile profile) =>
        Assert.Equal(["duty_separation_violation"], Refusals(S(MigrationStageState.Approved, profile), R(MigrationAction.Apply, Approver, profile)));

    [Theory]
    [InlineData(MigrationDutyProfile.FourPerson, 1)]
    [InlineData(MigrationDutyProfile.FourPerson, 3)]
    [InlineData(MigrationDutyProfile.TwoPerson, 1)]
    [InlineData(MigrationDutyProfile.TwoPerson, 3)]
    public void AT_327_DUTY_07_the_accepter_is_never_the_preparer_nor_the_applier(MigrationDutyProfile profile, int who)
    {
        var actor = who == 1 ? Preparer : Applier;
        Assert.Equal(["duty_separation_violation"], Refusals(S(MigrationStageState.Applied, profile), R(MigrationAction.Accept, actor, profile)));
    }

    [Fact]
    public void AT_327_DUTY_08_four_person_forbids_the_coincidences_two_person_allows()
    {
        // preparer applies: forbidden in FourPerson, allowed in TwoPerson
        Assert.Equal(["duty_separation_violation"], Refusals(S(MigrationStageState.Approved, Four), R(MigrationAction.Apply, Preparer, Four)));
        Assert.True(E(S(MigrationStageState.Approved, Two), R(MigrationAction.Apply, Preparer, Two)).Allowed);
        // approver accepts: forbidden in FourPerson, allowed in TwoPerson
        Assert.Equal(["duty_separation_violation"], Refusals(S(MigrationStageState.Applied, Four), R(MigrationAction.Accept, Approver, Four)));
        Assert.True(E(S(MigrationStageState.Applied, Two), R(MigrationAction.Accept, Approver, Two)).Allowed);
        // a third person may still take any duty the profile allows
        Assert.True(E(S(MigrationStageState.Approved, Two), R(MigrationAction.Apply, Outsider, Two)).Allowed);
        Assert.True(E(S(MigrationStageState.Applied, Two), R(MigrationAction.Accept, Outsider, Two)).Allowed);
    }

    [Fact]
    public void AT_327_DUTY_09_two_person_matrix_is_exhaustive_for_two_users()
    {
        // with exactly two users (A prepares, B approves) the only completion is A applies and B accepts
        Guid a = Preparer, b = Approver;
        Assert.False(E(S(MigrationStageState.Approved, Two, approvedBy: b), R(MigrationAction.Apply, b, Two)).Allowed);
        Assert.True(E(S(MigrationStageState.Approved, Two, approvedBy: b), R(MigrationAction.Apply, a, Two)).Allowed);
        Assert.False(E(S(MigrationStageState.Applied, Two, approvedBy: b, appliedBy: a), R(MigrationAction.Accept, a, Two)).Allowed);
        Assert.True(E(S(MigrationStageState.Applied, Two, approvedBy: b, appliedBy: a), R(MigrationAction.Accept, b, Two)).Allowed);
    }

    // ------------------------------------------------------------------------------------------------------------------------------ profile frozen on the stage

    [Theory]
    [InlineData(MigrationDutyProfile.FourPerson, MigrationDutyProfile.TwoPerson)]
    [InlineData(MigrationDutyProfile.TwoPerson, MigrationDutyProfile.FourPerson)]
    public void AT_327_DUTY_10_a_profile_change_mid_flight_blocks_every_transition(MigrationDutyProfile stageProfile, MigrationDutyProfile companyNow)
    {
        foreach (var (state, action, actor) in new[] { (MigrationStageState.Draft, MigrationAction.Prepare, Preparer), (MigrationStageState.Prepared, MigrationAction.Approve, Approver),
                     (MigrationStageState.Approved, MigrationAction.Apply, Applier), (MigrationStageState.Applied, MigrationAction.Accept, Accepter) })
            Assert.Equal(["duty_profile_changed"], Refusals(S(state, stageProfile), R(action, actor, companyNow)));
    }

    [Fact]
    public void AT_327_DUTY_11_unknown_or_invalid_profiles_are_refused()
    {
        Assert.Equal(["duty_profile_unknown"], Refusals(S(MigrationStageState.Prepared), R(MigrationAction.Approve, Approver) with { CompanyProfile = null }));
        Assert.Equal(["duty_profile_unknown"], Refusals(S(MigrationStageState.Prepared), R(MigrationAction.Approve, Approver) with { CompanyProfile = (MigrationDutyProfile)9 }));
        Assert.Equal(["duty_profile_invalid"], Refusals(S(MigrationStageState.Prepared) with { Profile = (MigrationDutyProfile)0 }, R(MigrationAction.Approve, Approver)));
        Assert.Equal(Four, new MigrationStageSnapshot(MigrationStageState.Draft, 1, null, Preparer, null, null, null).Profile);     // the default is the stricter profile
    }

    [Fact]
    public void AT_327_DUTY_12_profile_change_needs_independent_approval_permissions_and_no_open_stage()
    {
        var reqPerm = new HashSet<string> { MigrationPermissions.ProfileRequest };
        var appPerm = new HashSet<string> { MigrationPermissions.ProfileApprove };
        DutyProfileChangeRequest Ok() => new(Four, Two, Preparer, Approver, reqPerm, appPerm, [MigrationStageState.Cancelled, MigrationStageState.Accepted, MigrationStageState.Rejected], 2);
        Assert.Empty(MigrationDutyProfileRules.EvaluateChange(Ok()));
        Assert.Equal(["profile_change_self_approval"], MigrationDutyProfileRules.EvaluateChange(Ok() with { ApprovedBy = Preparer }));
        Assert.Equal(["permission_denied"], MigrationDutyProfileRules.EvaluateChange(Ok() with { RequesterPermissions = appPerm }));
        Assert.Equal(["permission_denied"], MigrationDutyProfileRules.EvaluateChange(Ok() with { ApproverPermissions = reqPerm }));
        Assert.Equal(["permission_denied"], MigrationDutyProfileRules.EvaluateChange(Ok() with { ApproverPermissions = null }));
        foreach (var open in new[] { MigrationStageState.Draft, MigrationStageState.Prepared, MigrationStageState.Approved, MigrationStageState.Applied })
            Assert.Equal(["profile_change_during_migration"], MigrationDutyProfileRules.EvaluateChange(Ok() with { StageStates = [MigrationStageState.Accepted, open] }));
        Assert.Equal(["profile_unchanged"], MigrationDutyProfileRules.EvaluateChange(Ok() with { Requested = Four }));
        Assert.Equal(["actor_invalid"], MigrationDutyProfileRules.EvaluateChange(Ok() with { ApprovedBy = Guid.Empty }));
        Assert.Equal(["duty_profile_invalid"], MigrationDutyProfileRules.EvaluateChange(Ok() with { Requested = (MigrationDutyProfile)7 }));
        Assert.Equal(["duty_profile_needs_more_users"], MigrationDutyProfileRules.EvaluateChange(Ok() with { Current = Two, Requested = Four }));
        Assert.Empty(MigrationDutyProfileRules.EvaluateChange(Ok() with { Current = Two, Requested = Four, EligibleUsers = 4 }));
    }

    // ------------------------------------------------------------------------------------------------------------------------------ approval binding and renewed approval

    [Theory]
    [InlineData(MigrationDutyProfile.FourPerson)]
    [InlineData(MigrationDutyProfile.TwoPerson)]
    public void AT_327_DUTY_13_any_modification_after_approval_blocks_apply(MigrationDutyProfile profile)
    {
        var approved = S(MigrationStageState.Approved, profile);
        var applier = profile == Two ? Preparer : Applier;
        Assert.Contains("plan_changed_since_approval", Refusals(approved, R(MigrationAction.Apply, applier, profile, plan: "files-changed")));
        Assert.Contains("evidence_changed_since_approval", Refusals(approved, R(MigrationAction.Apply, applier, profile, evidence: "context-changed")));
        Assert.Contains("reconciliation_failed", Refusals(approved, R(MigrationAction.Apply, applier, profile, reconciled: false)));
        Assert.Equal(["stage_not_editable"], Refusals(approved, R(MigrationAction.Edit, Preparer, profile)));
        Assert.Contains("evidence_changed_since_approval", Refusals(approved with { FrozenEvidenceDigest = null }, R(MigrationAction.Apply, applier, profile)));
    }

    [Theory]
    [InlineData(MigrationStageState.Prepared)]
    [InlineData(MigrationStageState.Approved)]
    public void AT_327_DUTY_14_withdraw_returns_to_draft_and_requires_renewed_preparation_and_approval(MigrationStageState state)
    {
        var w = E(S(state), R(MigrationAction.Withdraw, Preparer));
        Assert.True(w.Allowed); Assert.Equal(MigrationStageState.Draft, w.NextState); Assert.True(w.ClearsApproval);
        // after withdraw (approval cleared) the stage cannot be approved or applied without a new Prepare
        var cleared = new MigrationStageSnapshot(MigrationStageState.Draft, 5, null, Preparer, null, null, null);
        Assert.Equal(["invalid_transition"], Refusals(cleared, R(MigrationAction.Approve, Approver)));
        Assert.Equal(["invalid_transition"], Refusals(cleared, R(MigrationAction.Apply, Applier)));
        Assert.Equal(["not_stage_preparer"], Refusals(S(state), R(MigrationAction.Withdraw, Approver)));
    }

    [Theory]
    [InlineData(MigrationStageState.Draft)]
    [InlineData(MigrationStageState.Applied)]
    [InlineData(MigrationStageState.Accepted)]
    [InlineData(MigrationStageState.Rejected)]
    public void AT_327_DUTY_15_withdraw_only_from_prepared_or_approved(MigrationStageState state)
    {
        var expected = state is MigrationStageState.Applied or MigrationStageState.Accepted ? "opening_data_immutable" : "invalid_transition";
        Assert.Equal([expected], Refusals(S(state), R(MigrationAction.Withdraw, Preparer)));
    }

    [Fact]
    public void AT_327_DUTY_16_approval_binds_the_frozen_plan_hash_and_evidence_digest()
    {
        Assert.Equal(["plan_changed_since_approval"], Refusals(S(MigrationStageState.Prepared), R(MigrationAction.Approve, Approver, plan: "other")));
        Assert.Equal(["evidence_changed_since_approval"], Refusals(S(MigrationStageState.Prepared), R(MigrationAction.Approve, Approver, evidence: "other")));
        Assert.Equal(["reconciliation_failed", "plan_hash_missing", "evidence_digest_missing"],
            Refusals(S(MigrationStageState.Draft), new(MigrationAction.Prepare, Preparer, 5, null, false, CompanyProfile: Four, Permissions: All)));
    }

    [Fact]
    public void AT_327_DUTY_17_evidence_records_the_profile_in_force()
    {
        var ctx = new MigrationContext("SYP", new Dictionary<string, int> { ["SYP"] = 2 }, new DateOnly(2027, 1, 1), false);
        var controls = new Dictionary<string, ControlKind>();
        Assert.Equal(Four, ctx.DutyProfile);
        Assert.NotEqual(MigrationEvidence.ContextFingerprint(ctx, controls), MigrationEvidence.ContextFingerprint(ctx with { DutyProfile = Two }, controls));
    }

    // ------------------------------------------------------------------------------------------------------------------------------ permissions

    [Theory]
    [InlineData(MigrationStageState.Draft, MigrationAction.Prepare, 1, MigrationPermissions.Prepare)]
    [InlineData(MigrationStageState.Draft, MigrationAction.Edit, 1, MigrationPermissions.Prepare)]
    [InlineData(MigrationStageState.Draft, MigrationAction.Cancel, 1, MigrationPermissions.Prepare)]
    [InlineData(MigrationStageState.Prepared, MigrationAction.Approve, 2, MigrationPermissions.Approve)]
    [InlineData(MigrationStageState.Prepared, MigrationAction.Reject, 2, MigrationPermissions.Approve)]
    [InlineData(MigrationStageState.Prepared, MigrationAction.Withdraw, 1, MigrationPermissions.Prepare)]
    [InlineData(MigrationStageState.Approved, MigrationAction.Apply, 3, MigrationPermissions.Apply)]
    [InlineData(MigrationStageState.Approved, MigrationAction.Cancel, 2, MigrationPermissions.Approve)]
    [InlineData(MigrationStageState.Approved, MigrationAction.Cancel, 1, MigrationPermissions.Prepare)]
    [InlineData(MigrationStageState.Applied, MigrationAction.Accept, 4, MigrationPermissions.Accept)]
    public void AT_327_DUTY_18_every_action_needs_its_permission(MigrationStageState state, MigrationAction action, int who, string permission)
    {
        var actor = who switch { 1 => Preparer, 2 => Approver, 3 => Applier, _ => Accepter };
        var without = new HashSet<string>(All); without.Remove(permission);
        Assert.Equal(["permission_denied"], Refusals(S(state), R(action, actor, perms: without)));
        Assert.Equal(["permission_denied"], Refusals(S(state), R(action, actor) with { Permissions = null }));
        Assert.True(E(S(state), R(action, actor, perms: new HashSet<string> { permission })).Allowed);
    }

    // ------------------------------------------------------------------------------------------------------------------------------ general rules (both profiles)

    [Fact]
    public void Apply_is_not_authorized_in_this_phase_by_default()
    {
        Assert.Equal(["apply_not_authorized"], MigrationStageMachine.Evaluate(S(MigrationStageState.Approved), R(MigrationAction.Apply, Applier)).Refusals);
        Assert.Equal(["apply_not_authorized"], MigrationStageMachine.Evaluate(S(MigrationStageState.Approved, Two), R(MigrationAction.Apply, Preparer, Two)).Refusals);
        Assert.False(MigrationPolicy.Current.ApplyAuthorized);
    }

    [Fact]
    public void Apply_needs_verified_backup_rehearsed_recovery_and_an_open_cutover_period()
    {
        Assert.Equal(["backup_not_verified", "recovery_not_rehearsed", "cutover_period_not_open"],
            Refusals(S(MigrationStageState.Approved), R(MigrationAction.Apply, Applier, backup: false, rehearsed: false, open: false)));
        Assert.Equal(["recovery_not_rehearsed"], Refusals(S(MigrationStageState.Approved), R(MigrationAction.Apply, Applier, rehearsed: false)));
    }

    [Fact]
    public void Accept_needs_a_passed_post_apply_reconciliation() =>
        Assert.Equal(["post_apply_reconciliation_failed"], Refusals(S(MigrationStageState.Applied), R(MigrationAction.Accept, Accepter, postApply: false)));

    [Fact]
    public void An_ad_hoc_small_company_fallback_beyond_the_stored_profile_is_refused() =>
        Assert.Equal(["duty_separation_fallback_not_approved"], Refusals(S(MigrationStageState.Approved, Two), R(MigrationAction.Apply, Approver, Two) with { RequestsSmallCompanyFallback = true }));

    [Theory]
    [InlineData(MigrationStageState.Applied, MigrationAction.Edit)]
    [InlineData(MigrationStageState.Accepted, MigrationAction.Edit)]
    [InlineData(MigrationStageState.Applied, MigrationAction.Cancel)]
    [InlineData(MigrationStageState.Accepted, MigrationAction.Cancel)]
    [InlineData(MigrationStageState.Applied, MigrationAction.Prepare)]
    [InlineData(MigrationStageState.Accepted, MigrationAction.Approve)]
    [InlineData(MigrationStageState.Accepted, MigrationAction.Apply)]
    public void Applied_and_accepted_opening_data_is_immutable(MigrationStageState state, MigrationAction action)
    {
        Assert.Equal(["opening_data_immutable"], Refusals(S(state), R(action, Accepter)));
        Assert.Equal(["opening_data_immutable"], Refusals(S(state, Two), R(action, Accepter, Two)));
    }

    [Theory]
    [InlineData(MigrationStageState.Draft, MigrationAction.Approve)]
    [InlineData(MigrationStageState.Draft, MigrationAction.Apply)]
    [InlineData(MigrationStageState.Prepared, MigrationAction.Apply)]
    [InlineData(MigrationStageState.Approved, MigrationAction.Accept)]
    [InlineData(MigrationStageState.Rejected, MigrationAction.Approve)]
    [InlineData(MigrationStageState.Cancelled, MigrationAction.Prepare)]
    [InlineData(MigrationStageState.Rejected, MigrationAction.Cancel)]
    public void Invalid_transitions_are_refused(MigrationStageState state, MigrationAction action) =>
        Assert.Equal(["invalid_transition"], Refusals(new(state, 5, Plan, Preparer, Approver, null, null, Evidence), R(action, Accepter)));

    [Fact]
    public void Empty_actor_is_refused_everywhere()
    {
        foreach (var state in new[] { MigrationStageState.Draft, MigrationStageState.Prepared, MigrationStageState.Approved, MigrationStageState.Applied })
            foreach (var action in Enum.GetValues<MigrationAction>())
                Assert.Equal(["actor_invalid"], Refusals(S(state), R(action, Guid.Empty)));
    }

    [Theory]
    [InlineData(MigrationAction.Edit)]
    [InlineData(MigrationAction.Cancel)]
    [InlineData(MigrationAction.Prepare)]
    public void Only_the_preparer_works_on_a_draft(MigrationAction action)
    {
        Assert.Equal(["not_stage_preparer"], Refusals(S(MigrationStageState.Draft), R(action, Approver)));
        Assert.Equal(["not_stage_preparer"], Refusals(S(MigrationStageState.Draft) with { PreparedBy = null }, R(action, Preparer)));
        Assert.True(E(S(MigrationStageState.Draft), R(action, Preparer)).Allowed);
    }

    [Fact]
    public void Edit_only_in_draft_and_stale_revisions_refused()
    {
        Assert.True(E(S(MigrationStageState.Draft), R(MigrationAction.Edit, Preparer)).Allowed);
        Assert.Equal(["stage_not_editable"], Refusals(S(MigrationStageState.Prepared), R(MigrationAction.Edit, Preparer)));
        Assert.Equal(["stale_revision"], Refusals(S(MigrationStageState.Draft, rev: 4), R(MigrationAction.Edit, Preparer)));
    }

    [Fact]
    public void Cancel_before_apply_by_preparer_or_approver_only()
    {
        Assert.Equal(MigrationStageState.Cancelled, E(S(MigrationStageState.Approved), R(MigrationAction.Cancel, Approver)).NextState);
        Assert.Equal(MigrationStageState.Cancelled, E(S(MigrationStageState.Prepared), R(MigrationAction.Cancel, Preparer)).NextState);
        Assert.Equal(["duty_separation_violation"], Refusals(S(MigrationStageState.Prepared), R(MigrationAction.Cancel, Applier)));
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
