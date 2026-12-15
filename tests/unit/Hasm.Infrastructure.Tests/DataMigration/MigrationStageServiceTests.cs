using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Apply;

namespace Hasm.Infrastructure.Tests;

/// <summary>DATA-10: the stage application service over the pure machine, against fakes (no SQL is installed or authorized for stage persistence).</summary>
public sealed class MigrationStageServiceTests
{
    private static readonly Guid Company = Guid.NewGuid(), Other = Guid.NewGuid(), Maker = Guid.NewGuid(), Checker = Guid.NewGuid(), Applier = Guid.NewGuid(), Accepter = Guid.NewGuid();
    private const string Plan = "plan-hash-1", Digest = "evidence-digest-1";

    private sealed class Rig
    {
        public readonly FakeStageStore Store = new();
        public readonly FakePermissions Perms = new FakePermissions().Grant(Maker, MigrationPermissions.Prepare).Grant(Checker, MigrationPermissions.Approve).Grant(Applier, MigrationPermissions.Apply).Grant(Accepter, MigrationPermissions.Accept);
        public readonly FakeProfile Profile = new(MigrationDutyProfile.FourPerson);
        public readonly FakeClock Clock = new();
        public MigrationStageService Service(MigrationPolicy? p = null) => new(Store, Perms, Profile, Clock, p);
    }

    private static MigrationTransitionEvidence Prepared() => new(Plan, Digest, ReconciliationPassed: true);
    private static MigrationTransitionEvidence ApplyEvidence() => new(Plan, Digest, true, true, true, true);

    private static async Task<(Rig rig, MigrationStageRecord stage)> Approved(MigrationPolicy? policy = null)
    {
        var rig = new Rig();
        var svc = rig.Service(policy);
        var s = (await svc.CreateDraftAsync(Company, Maker, new DateOnly(2027, 1, 1), "Asia/Damascus")).Stage!;
        s = (await svc.TransitionAsync(Company, s.Id, Maker, MigrationAction.Prepare, s.Revision, Prepared())).Stage!;
        s = (await svc.TransitionAsync(Company, s.Id, Checker, MigrationAction.Approve, s.Revision, Prepared())).Stage!;
        return (rig, s);
    }

    [Fact]
    public async Task Create_refuses_without_permission_unknown_profile_missing_zone_and_empty_actor()
    {
        var rig = new Rig();
        Assert.Equal(["permission_denied"], (await rig.Service().CreateDraftAsync(Company, Checker, new DateOnly(2027, 1, 1), "Asia/Damascus")).Refusals);
        rig.Profile.Value = null;
        Assert.Equal(["duty_profile_unknown"], (await rig.Service().CreateDraftAsync(Company, Maker, new DateOnly(2027, 1, 1), "Asia/Damascus")).Refusals);
        rig.Profile.Value = MigrationDutyProfile.TwoPerson;
        Assert.Equal(["timezone_unknown"], (await rig.Service().CreateDraftAsync(Company, Maker, new DateOnly(2027, 1, 1), " ")).Refusals);
        Assert.Equal(["actor_invalid"], (await rig.Service().CreateDraftAsync(Company, Guid.Empty, new DateOnly(2027, 1, 1), "Asia/Damascus")).Refusals);
        Assert.Empty(rig.Store.Stages);
        var ok = await rig.Service().CreateDraftAsync(Company, Maker, new DateOnly(2027, 1, 1), "Asia/Damascus");
        Assert.True(ok.IsOk);
        Assert.Equal((MigrationStageState.Draft, 1L, MigrationDutyProfile.TwoPerson, Maker), (ok.Stage!.State, ok.Stage.Revision, ok.Stage.Profile, ok.Stage.PreparedBy));
    }

    [Fact]
    public async Task Create_is_refused_once_an_opening_was_applied_for_that_company_only()
    {
        var (rig, s) = await Approved(new MigrationPolicy(ApplyAuthorized: true));
        var svc = rig.Service(new MigrationPolicy(true));
        var applied = await svc.TransitionAsync(Company, s.Id, Applier, MigrationAction.Apply, s.Revision, ApplyEvidence());
        Assert.True(applied.IsOk, string.Join(",", applied.Refusals));
        Assert.Equal(["opening_already_applied"], (await svc.CreateDraftAsync(Company, Maker, new DateOnly(2027, 1, 1), "Asia/Damascus")).Refusals);
        rig.Perms.Grant(Maker, MigrationPermissions.Prepare);
        Assert.True((await svc.CreateDraftAsync(Other, Maker, new DateOnly(2027, 1, 1), "Asia/Damascus")).IsOk);
    }

    [Fact]
    public async Task Full_four_person_lifecycle_freezes_hashes_and_records_each_actor_and_audit_event()
    {
        var (rig, s) = await Approved(new MigrationPolicy(true));
        Assert.Equal((MigrationStageState.Approved, Plan, Digest, Maker, Checker), (s.State, s.FrozenPlanHash, s.FrozenEvidenceDigest, s.PreparedBy, s.ApprovedBy));
        var svc = rig.Service(new MigrationPolicy(true));
        s = (await svc.TransitionAsync(Company, s.Id, Applier, MigrationAction.Apply, s.Revision, ApplyEvidence())).Stage!;
        s = (await svc.TransitionAsync(Company, s.Id, Accepter, MigrationAction.Accept, s.Revision, new MigrationTransitionEvidence(PostApplyReconciliationPassed: true))).Stage!;
        Assert.Equal((MigrationStageState.Accepted, Applier, Accepter, 5L), (s.State, s.AppliedBy, s.AcceptedBy, s.Revision));
        Assert.Equal([MigrationAction.Edit, MigrationAction.Prepare, MigrationAction.Approve, MigrationAction.Apply, MigrationAction.Accept], rig.Store.Events.Select(e => e.Action));
        Assert.Equal([1L, 2L, 3L, 4L, 5L], rig.Store.Events.Select(e => e.NewRevision));
    }

    [Fact]
    public async Task Default_policy_never_applies_and_leaves_the_stage_unchanged()
    {
        var (rig, s) = await Approved();
        var r = await rig.Service().TransitionAsync(Company, s.Id, Applier, MigrationAction.Apply, s.Revision, ApplyEvidence());
        Assert.False(r.IsOk);
        Assert.Contains("apply_not_authorized", r.Refusals);
        Assert.Equal(s, rig.Store.Stages[s.Id]);
    }

    [Fact]
    public async Task Apply_needs_each_precondition_evidence_flag_and_the_frozen_hashes()
    {
        var (rig, s) = await Approved(new MigrationPolicy(true));
        var svc = rig.Service(new MigrationPolicy(true));
        var r = await svc.TransitionAsync(Company, s.Id, Applier, MigrationAction.Apply, s.Revision, new MigrationTransitionEvidence("other-plan", "other-digest", false, false, false, false));
        Assert.Equivalent(new[] { "plan_changed_since_approval", "reconciliation_failed", "evidence_changed_since_approval", "backup_not_verified", "recovery_not_rehearsed", "cutover_period_not_open" }, r.Refusals);
        Assert.Equal(MigrationStageState.Approved, rig.Store.Stages[s.Id].State);
    }

    [Fact]
    public async Task Stale_revision_and_a_lost_compare_and_set_write_nothing()
    {
        var (rig, s) = await Approved();
        var stale = await rig.Service().TransitionAsync(Company, s.Id, Checker, MigrationAction.Reject, s.Revision - 1);
        Assert.Equal(["stale_revision"], stale.Refusals);
        rig.Store.LoseNextCommit = true;
        var lost = await rig.Service().TransitionAsync(Company, s.Id, Maker, MigrationAction.Withdraw, s.Revision);
        Assert.Equal(["stale_revision"], lost.Refusals);
        Assert.Equal(s, rig.Store.Stages[s.Id]);
        Assert.Equal(3, rig.Store.Events.Count);        // creation, prepare, approve only
    }

    [Fact]
    public async Task Withdraw_clears_the_approval_and_both_frozen_values_and_needs_a_new_preparation()
    {
        var (rig, s) = await Approved();
        var w = (await rig.Service().TransitionAsync(Company, s.Id, Maker, MigrationAction.Withdraw, s.Revision)).Stage!;
        Assert.Equal((MigrationStageState.Draft, (Guid?)null, (string?)null, (string?)null), (w.State, w.ApprovedBy, w.FrozenPlanHash, w.FrozenEvidenceDigest));
        var approveDraft = await rig.Service().TransitionAsync(Company, s.Id, Checker, MigrationAction.Approve, w.Revision, Prepared());
        Assert.Equal(["invalid_transition"], approveDraft.Refusals);
    }

    [Fact]
    public async Task Preparer_never_approves_and_permissions_are_read_server_side()
    {
        var rig = new Rig();
        var svc = rig.Service();
        var s = (await svc.CreateDraftAsync(Company, Maker, new DateOnly(2027, 1, 1), "Asia/Damascus")).Stage!;
        s = (await svc.TransitionAsync(Company, s.Id, Maker, MigrationAction.Prepare, s.Revision, Prepared())).Stage!;
        rig.Perms.Grant(Maker, MigrationPermissions.Prepare, MigrationPermissions.Approve);
        Assert.Equal(["self_approval_forbidden"], (await svc.TransitionAsync(Company, s.Id, Maker, MigrationAction.Approve, s.Revision, Prepared())).Refusals);
        Assert.Equal(["permission_denied"], (await svc.TransitionAsync(Company, s.Id, Applier, MigrationAction.Approve, s.Revision, Prepared())).Refusals);
    }

    [Fact]
    public async Task A_changed_company_profile_and_another_companys_stage_are_refused()
    {
        var (rig, s) = await Approved();
        rig.Profile.Value = MigrationDutyProfile.TwoPerson;
        Assert.Equal(["duty_profile_changed"], (await rig.Service().TransitionAsync(Company, s.Id, Maker, MigrationAction.Withdraw, s.Revision)).Refusals);
        rig.Profile.Value = MigrationDutyProfile.FourPerson;
        Assert.Equal(["stage_not_found"], (await rig.Service().TransitionAsync(Other, s.Id, Maker, MigrationAction.Withdraw, s.Revision)).Refusals);
    }
}
