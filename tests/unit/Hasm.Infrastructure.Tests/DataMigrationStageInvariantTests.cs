using Hasm.Infrastructure.DataMigration;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.27: exhaustive invariants of the stage machine over every state, action, profile, actor and permission set (pure). Complements the scenario tests of <see cref="DataMigrationStageTests"/>.</summary>
public sealed class DataMigrationStageInvariantTests
{
    private static readonly Guid[] Users = [Guid.Empty, .. Enumerable.Range(1, 5).Select(i => new Guid(i, 0, 0, [0, 0, 0, 0, 0, 0, 0, 0]))];
    private static readonly IReadOnlySet<string> AllPerms = new HashSet<string> { MigrationPermissions.Prepare, MigrationPermissions.Approve, MigrationPermissions.Apply, MigrationPermissions.Accept };
    private static readonly IReadOnlySet<string> NoPerms = new HashSet<string>();

    private static IEnumerable<(MigrationStageSnapshot Stage, MigrationTransitionRequest Req)> Space(long expectedRevision = 7)
    {
        foreach (var state in Enum.GetValues<MigrationStageState>())
        foreach (var profile in Enum.GetValues<MigrationDutyProfile>())
        foreach (var action in Enum.GetValues<MigrationAction>())
        foreach (var actor in Users)
        foreach (var prep in Users.Skip(1).Take(2))
        foreach (var appr in new Guid?[] { null, Users[1], Users[2], Users[3] })
        foreach (var applied in new Guid?[] { null, Users[4], Users[1] })        // also stages that hold an applier in ANY state (a Rejected or Cancelled stage with one is hostile data, never to be accepted)
        foreach (var perms in new[] { AllPerms, NoPerms })
        {
            var stage = new MigrationStageSnapshot(state, 7, "plan", prep, appr, applied, state == MigrationStageState.Accepted ? Users[5] : null, "ev", profile);
            yield return (stage, new MigrationTransitionRequest(action, actor, expectedRevision, "plan", true, true, true, true, true, EvidenceDigest: "ev", CompanyProfile: profile, Permissions: perms));
        }
    }

    [Fact]
    public void With_the_default_policy_nothing_can_ever_reach_applied()
    {
        var checkedCount = 0;
        foreach (var (s, r) in Space())
        {
            var res = MigrationStageMachine.Evaluate(s, r, MigrationPolicy.Current);
            Assert.False(res.Allowed && (r.Action == MigrationAction.Apply || res.NextState == MigrationStageState.Applied), $"{s.State}/{r.Action}/{s.Profile}");
            checkedCount++;
        }
        Assert.True(checkedCount > 30_000);
        Assert.False(MigrationPolicy.Current.ApplyAuthorized);
    }

    [Fact]
    public void A_stale_revision_never_allows_any_transition()
    {
        foreach (var (s, r) in Space(expectedRevision: 6))
            Assert.False(MigrationStageMachine.Evaluate(s, r, new MigrationPolicy(true)).Allowed, $"{s.State}/{r.Action}");
    }

    [Fact]
    public void Without_the_required_permission_nothing_is_allowed()
    {
        foreach (var (s, r) in Space())
        {
            if (r.Permissions!.Count > 0 || MigrationStageMachine.RequiredPermission(s, r) is null) continue;
            Assert.False(MigrationStageMachine.Evaluate(s, r, new MigrationPolicy(true)).Allowed, $"{s.State}/{r.Action}");
        }
    }

    [Fact]
    public void The_preparer_never_approves_and_the_empty_actor_never_acts_in_any_profile()
    {
        foreach (var (s, r) in Space())
        {
            var res = MigrationStageMachine.Evaluate(s, r, new MigrationPolicy(true));
            if (r.Action == MigrationAction.Approve && r.Actor == s.PreparedBy) Assert.False(res.Allowed, $"{s.State}/{s.Profile}");
            if (r.Actor == Guid.Empty) Assert.False(res.Allowed, $"{s.State}/{r.Action}");
        }
    }

    [Fact]
    public void Applied_accepted_rejected_and_cancelled_stages_are_immutable()
    {
        foreach (var (s, r) in Space())
        {
            if (s.State is not (MigrationStageState.Applied or MigrationStageState.Accepted or MigrationStageState.Rejected or MigrationStageState.Cancelled)) continue;
            var res = MigrationStageMachine.Evaluate(s, r, new MigrationPolicy(true));
            if (res.Allowed) Assert.True(s.State == MigrationStageState.Applied && r.Action == MigrationAction.Accept, $"{s.State}/{r.Action} was allowed");
        }
    }

    [Fact]
    public void Accept_is_allowed_only_from_applied_and_never_by_the_preparer_or_the_applier_and_the_space_is_not_vacuous()
    {
        var policy = new MigrationPolicy(true);
        int allowedAccepts = 0, refusedHostile = 0;
        foreach (var (s, r) in Space())
        {
            if (r.Action != MigrationAction.Accept) continue;
            var allowed = MigrationStageMachine.Evaluate(s, r, policy).Allowed;
            if (allowed)
            {
                allowedAccepts++;
                Assert.Equal(MigrationStageState.Applied, s.State);
                Assert.NotEqual(s.AppliedBy, r.Actor); Assert.NotEqual(s.PreparedBy, r.Actor);
            }
            else if (s.State is MigrationStageState.Rejected or MigrationStageState.Cancelled && s.AppliedBy is not null) refusedHostile++;
        }
        Assert.True(allowedAccepts > 0, "no accept was ever allowed: the invariant would pass vacuously");
        Assert.True(refusedHostile > 0, "no hostile rejected/cancelled stage with an applier was exercised");
    }

    [Fact]
    public void The_scenarios_the_invariants_rely_on_are_actually_reachable()
    {
        var policy = new MigrationPolicy(true);
        var all = Space().Select(x => (x.Stage, x.Req, Allowed: MigrationStageMachine.Evaluate(x.Stage, x.Req, policy).Allowed)).ToList();
        Assert.Contains(all, x => x.Allowed && x.Req.Action == MigrationAction.Apply);
        Assert.Contains(all, x => x.Allowed && x.Req.Action == MigrationAction.Approve);
        Assert.Contains(all, x => x.Allowed && x.Req.Action == MigrationAction.Prepare);
    }

    [Fact]
    public void Apply_when_allowed_never_has_the_same_user_as_approver_in_the_four_person_profile_and_is_never_the_preparer_approval()
    {
        var policy = new MigrationPolicy(true);
        foreach (var (s, r) in Space())
        {
            if (r.Action != MigrationAction.Apply || !MigrationStageMachine.Evaluate(s, r, policy).Allowed) continue;
            Assert.Equal(MigrationStageState.Approved, s.State);
            Assert.NotEqual(s.ApprovedBy, r.Actor);        // approver and applier differ in both profiles (TwoPerson: preparer/applier vs approver/accepter)
            if (s.Profile == MigrationDutyProfile.FourPerson) Assert.NotEqual(s.PreparedBy, r.Actor);
        }
    }
}
