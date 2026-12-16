using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Analysis;
using Hasm.Infrastructure.DataMigration.Apply;
using static Hasm.Infrastructure.Tests.MigrationTestData;

namespace Hasm.Infrastructure.Tests;

/// <summary>DATA-14 (encrypted originals, evidence manifest, retention preserves) and DATA-15 (apply orchestration: counter gate, policy, rollback, resume, immutability). Fakes only.</summary>
public sealed class MigrationEvidenceAndApplyTests
{
    private static readonly Guid Company = Guid.NewGuid(), Maker = Guid.NewGuid(), Checker = Guid.NewGuid(), Applier = Guid.NewGuid();

    private sealed class Originals(bool sensitive = true, string? key = "k1", bool tamper = false, bool nothing = false) : IMigrationOriginalsStore
    {
        public readonly List<string> Stored = [];
        public Task<StoredOriginal?> StoreEncryptedAsync(Guid companyId, Guid stageId, Guid actor, string fileName, byte[] content, CancellationToken ct = default)
        {
            if (nothing) return Task.FromResult<StoredOriginal?>(null);
            Stored.Add(fileName);
            return Task.FromResult<StoredOriginal?>(new(Guid.NewGuid(), key, sensitive, tamper ? "00" : CanonicalMigrationReader.Sha256Hex(content)));
        }
    }

    private static IReadOnlyList<(string, string, byte[])> Files() =>
        [("opening_trial_balance", "tb.csv", B(TbOk)), ("opening_receivables", "ar.csv", B(ArOk)), ("opening_payables", "ap.csv", B(ApOk)), ("opening_stock", "st.csv", B(StOk))];

    // ---- DATA-14 ----
    [Fact]
    public async Task Originals_are_stored_sensitive_and_bound_into_a_verifiable_manifest()
    {
        var a = Passing(); var store = new Originals(); var stage = Guid.NewGuid();
        var r = await new MigrationOriginalsRetention(store).RetainAsync(Company, stage, Maker, a, Files());
        Assert.True(r.IsOk);
        Assert.Equal(4, r.Manifest!.Items.Count);
        Assert.Empty(MigrationOriginalsRetention.Verify(r.Manifest, a));
        var changed = r.Manifest with { Items = [.. r.Manifest.Items.Take(3), r.Manifest.Items[3] with { KeyId = "k2" }] };
        Assert.Contains(MigrationOriginalsRetention.Verify(changed, a), i => i.Code == "evidence_manifest_tampered");
        Assert.Contains(MigrationOriginalsRetention.Verify(r.Manifest with { AnalysisPlanHash = "x" }, a), i => i.Code == "plan_changed_since_approval");
    }

    [Fact]
    public async Task Nothing_is_stored_when_a_file_was_not_analysed_is_missing_or_duplicated()
    {
        var a = Passing(); var store = new Originals();
        var svc = new MigrationOriginalsRetention(store);
        var swapped = Files().Select(f => f.Item1 == "opening_stock" ? (f.Item1, f.Item2, B(StOk + " ")) : f).ToList();
        Assert.Contains((await svc.RetainAsync(Company, Guid.NewGuid(), Maker, a, swapped)).Issues, i => i.Code == "evidence_file_not_analysed");
        Assert.Contains((await svc.RetainAsync(Company, Guid.NewGuid(), Maker, a, Files().Take(3).ToList())).Issues, i => i.Code == "evidence_original_missing");
        Assert.Contains((await svc.RetainAsync(Company, Guid.NewGuid(), Maker, a, [.. Files(), Files()[0]])).Issues, i => i.Code == "duplicate_file_in_analysis");
        Assert.Empty(store.Stored);                              // validated BEFORE the first byte is stored
    }

    [Theory]
    [InlineData(false, "k1", false, false, "original_not_encrypted")]
    [InlineData(true, null, false, false, "original_not_encrypted")]
    [InlineData(true, "k1", true, false, "original_store_mismatch")]
    [InlineData(true, "k1", false, true, "original_not_stored")]
    public async Task A_store_answer_that_is_not_encrypted_matching_evidence_withholds_the_manifest(bool sensitive, string? key, bool tamper, bool nothing, string code)
    {
        var r = await new MigrationOriginalsRetention(new Originals(sensitive, key, tamper, nothing)).RetainAsync(Company, Guid.NewGuid(), Maker, Passing(), Files());
        Assert.Null(r.Manifest);
        Assert.Equal(code, r.Issues.Single().Code);
    }

    [Fact]
    public async Task A_failed_analysis_retains_nothing()
    {
        var bad = Analyze(Tb(TbOk.Replace("1100.50,1100.50", "1100.49,1100.49")), Ar(), Ap(), St());
        var store = new Originals();
        var r = await new MigrationOriginalsRetention(store).RetainAsync(Company, Guid.NewGuid(), Maker, bad, Files());
        Assert.Equal("analysis_not_passed", r.Issues.Single().Code);
        Assert.Empty(store.Stored);
    }

    private static RetentionPolicyVersionView Policy() => new(Guid.NewGuid(), 1, RetentionPolicyStatus.Approved, new DateOnly(2020, 1, 1), false, null, null, Maker, DateTimeOffset.Parse("2020-01-01T00:00:00Z"), Checker,
        DateTimeOffset.Parse("2020-01-02T00:00:00Z"), null, null, null, null, 1, [new RetentionRule("*", 0, 1, false)]);

    [Fact]
    public void Migration_evidence_is_never_eligible_while_basis_and_legal_boundary_are_open()
    {
        var now = DateTimeOffset.Parse("2030-01-01T00:00:00Z");
        // not removed: preserved
        Assert.Equal("not_removed", MigrationEvidenceRetention.Evaluate(Guid.NewGuid(), Guid.NewGuid(), "k1", false, null, [Policy()], [], now).Code);
        // removed long ago, finite 1-month policy, no hold: still preserved (legal basis unknown), with no eligibility date
        var r = MigrationEvidenceRetention.Evaluate(Guid.NewGuid(), Guid.NewGuid(), "k1", true, DateTimeOffset.Parse("2024-01-01T00:00:00Z"), [Policy()], [], now);
        Assert.False(r.IsEligible);
        Assert.Equal(("legal_basis_unknown", (DateTimeOffset?)null), (r.Code, r.EligibleAtUtc));
        // no policy at all: preserved
        Assert.False(MigrationEvidenceRetention.Evaluate(Guid.NewGuid(), Guid.NewGuid(), "k1", true, DateTimeOffset.Parse("2024-01-01T00:00:00Z"), [], [], now).IsEligible);
        Assert.False(RetentionBasis.OwnerConfirmed);
    }

    // ---- DATA-15 ----
    private sealed class Rig
    {
        public readonly FakeStageStore Store = new();
        public readonly FakePermissions Perms = new FakePermissions().Grant(Maker, MigrationPermissions.Prepare).Grant(Checker, MigrationPermissions.Approve).Grant(Applier, MigrationPermissions.Apply);
        public readonly FakeProfile Profile = new(MigrationDutyProfile.FourPerson);
        public readonly FakeApplyUnit Unit = new();
        public MigrationStageService Stages(bool apply) => new(Store, Perms, Profile, new FakeClock(), new MigrationPolicy(apply));
    }

    private static OpeningPlan Plan(ControlAnalysisResult a) =>
        OpeningPlanBuilder.Build(a, Config(), Ar(), Ap(), St(), new Dictionary<string, OpeningItemFacts> { ["IT1"] = new("PCS", false, false, false, 1) }).Plan!;

    private static async Task<(Rig rig, MigrationStageRecord stage, OpeningPlan plan)> ApprovedStage(bool applyAuthorized)
    {
        var rig = new Rig(); var a = Passing(); var svc = rig.Stages(applyAuthorized);
        var s = (await svc.CreateDraftAsync(Company, Maker, Cutover, Zone)).Stage!;
        var ev = new MigrationTransitionEvidence(a.PlanHash, a.EvidenceDigest, true);
        s = (await svc.TransitionAsync(Company, s.Id, Maker, MigrationAction.Prepare, s.Revision, ev)).Stage!;
        s = (await svc.TransitionAsync(Company, s.Id, Checker, MigrationAction.Approve, s.Revision, ev)).Stage!;
        return (rig, s, Plan(a));
    }

    private static MigrationTransitionEvidence ApplyEv(ControlAnalysisResult a) => new(a.PlanHash, a.EvidenceDigest, true, true, true, true);

    [Fact]
    public async Task Default_policy_refuses_the_apply_and_writes_nothing()
    {
        var (rig, s, plan) = await ApprovedStage(false);
        var counter = new FakeCounter(CounterDecision.Allowed);
        var r = await new MigrationApplyOrchestrator(rig.Stages(false), rig.Store, rig.Unit, counter).ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()));
        Assert.Contains("apply_not_authorized", r.Refusals);
        Assert.Equal((0, MigrationStageState.Approved), (rig.Unit.Executions, rig.Store.Stages[s.Id].State));
        Assert.Equal(0, counter.Calls);          // opening-only content never touches the counter
    }

    [Fact]
    public async Task Authorized_apply_writes_the_plan_and_advances_the_stage_in_one_unit_then_refuses_a_rerun()
    {
        var (rig, s, plan) = await ApprovedStage(true);
        var orch = new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit);
        var r = await orch.ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()));
        Assert.True(r.IsOk, string.Join(",", r.Refusals));
        Assert.Equal((1, MigrationStageState.Applied, Applier), (rig.Unit.Written.Count, rig.Store.Stages[s.Id].State, rig.Store.Stages[s.Id].AppliedBy));
        var again = await orch.ApplyAsync(Company, s.Id, Applier, r.Stage!.Revision, plan, ApplyEv(Passing()));
        Assert.Equal(["opening_data_immutable"], again.Refusals);
        Assert.Equal((1, 1), (rig.Unit.Executions, rig.Unit.Written.Count));
    }

    [Fact]
    public async Task A_failure_inside_the_unit_leaves_stage_approved_and_nothing_written_and_resume_succeeds()
    {
        var (rig, s, plan) = await ApprovedStage(true);
        var orch = new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit);
        rig.Unit.FailBeforeCommit = true;
        var failed = await orch.ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()));
        Assert.Equal(["apply_unit_failed"], failed.Refusals);
        Assert.Equal((MigrationStageState.Approved, s.Revision, 0), (rig.Store.Stages[s.Id].State, rig.Store.Stages[s.Id].Revision, rig.Unit.Written.Count));
        rig.Unit.FailBeforeCommit = false;
        var resumed = await orch.ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()));
        Assert.True(resumed.IsOk);
        Assert.Single(rig.Unit.Written);
    }

    [Fact]
    public async Task A_lost_stage_compare_and_set_rolls_the_unit_back()
    {
        var (rig, s, plan) = await ApprovedStage(true);
        rig.Store.LoseNextCommit = true;
        var r = await new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit).ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()));
        Assert.Equal(["stale_revision"], r.Refusals);
        Assert.Empty(rig.Unit.Written);
        Assert.Equal(MigrationStageState.Approved, rig.Store.Stages[s.Id].State);
    }

    [Fact]
    public async Task A_tampered_plan_or_a_plan_of_another_analysis_is_refused_before_anything_runs()
    {
        var (rig, s, plan) = await ApprovedStage(true);
        var orch = new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit);
        var tampered = plan with { OpenItems = [plan.OpenItems[0] with { AmountBase = 1m }, plan.OpenItems[1]] };
        Assert.Equal(["plan_changed_since_approval"], (await orch.ApplyAsync(Company, s.Id, Applier, s.Revision, tampered, ApplyEv(Passing()))).Refusals);
        var foreign = plan with { AnalysisPlanHash = "other" };
        Assert.Equal(["plan_changed_since_approval"], (await orch.ApplyAsync(Company, s.Id, Applier, s.Revision, foreign, ApplyEv(Passing()))).Refusals);
        Assert.Equal(0, rig.Unit.Executions);
    }

    [Fact]
    public async Task Counted_content_never_bypasses_the_counter_and_an_unwired_counter_refuses()
    {
        var (rig, s, plan) = await ApprovedStage(true);
        var ev = ApplyEv(Passing());
        var noCounter = new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit);
        Assert.Equal(["counter_authorization_missing"], (await noCounter.ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ev, [MigrationContentKind.EffectiveHistoryTransaction])).Refusals);
        Assert.Equal(["counter_authorization_missing"], (await noCounter.ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ev, [MigrationContentKind.Unknown])).Refusals);
        var limited = new FakeCounter(CounterDecision.LimitReached);
        Assert.Equal(["trial_limit_reached"], (await new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit, limited).ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ev, [MigrationContentKind.EffectiveHistoryTransaction])).Refusals);
        Assert.Equal(1, limited.LastCount);
        Assert.Equal(0, rig.Unit.Executions);
        var allowed = new FakeCounter(CounterDecision.Allowed);
        Assert.True((await new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit, allowed).ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ev, [MigrationContentKind.EffectiveHistoryTransaction])).IsOk);
        Assert.Equal(1, allowed.Calls);
    }

    [Fact]
    public async Task A_refused_apply_reserves_nothing_from_the_counter()
    {
        var kinds = new[] { MigrationContentKind.EffectiveHistoryTransaction };
        // default policy (apply not authorized): the stage machine refuses, the counter is never touched
        var (rig, s, plan) = await ApprovedStage(false);
        var c1 = new FakeCounter(CounterDecision.Allowed);
        Assert.Contains("apply_not_authorized", (await new MigrationApplyOrchestrator(rig.Stages(false), rig.Store, rig.Unit, c1).ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()), kinds)).Refusals);
        Assert.Equal((0, 0), (c1.Calls, c1.TotalConsumed));
        // duty separation: the approver never applies, nothing reserved
        var (rig2, s2, plan2) = await ApprovedStage(true);
        rig2.Perms.Grant(Checker, MigrationPermissions.Apply);
        var c2 = new FakeCounter(CounterDecision.Allowed);
        Assert.Contains("duty_separation_violation", (await new MigrationApplyOrchestrator(rig2.Stages(true), rig2.Store, rig2.Unit, c2).ApplyAsync(Company, s2.Id, Checker, s2.Revision, plan2, ApplyEv(Passing()), kinds)).Refusals);
        Assert.Equal((0, 0), (c2.Calls, c2.TotalConsumed));
        // plan hash mismatch: nothing reserved
        var c3 = new FakeCounter(CounterDecision.Allowed);
        Assert.Equal(["plan_changed_since_approval"], (await new MigrationApplyOrchestrator(rig2.Stages(true), rig2.Store, rig2.Unit, c3).ApplyAsync(Company, s2.Id, Applier, s2.Revision, plan2 with { ContentHash = "x" }, ApplyEv(Passing()), kinds)).Refusals);
        Assert.Equal((0, 0), (c3.Calls, c3.TotalConsumed));
    }

    [Fact]
    public async Task A_plan_of_another_analysis_with_a_valid_content_hash_is_refused_and_reserves_nothing()
    {
        // review L-1 (mutation D4): the plan is internally intact (its content hash is recomputed over the foreign analysis hash) but is NOT the plan the stage froze
        var (rig, s, plan) = await ApprovedStage(true);
        var foreign = plan with { AnalysisPlanHash = "another-analysis-plan-hash" };
        foreign = foreign with { ContentHash = OpeningPlanBuilder.Rehash(foreign) };
        Assert.Equal(foreign.ContentHash, OpeningPlanBuilder.Rehash(foreign));
        var counter = new FakeCounter(CounterDecision.Allowed);
        var r = await new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit, counter).ApplyAsync(Company, s.Id, Applier, s.Revision, foreign, ApplyEv(Passing()), [MigrationContentKind.EffectiveHistoryTransaction]);
        Assert.Equal(["plan_changed_since_approval"], r.Refusals);
        Assert.Equal((0, 0, 0), (rig.Unit.Executions, counter.Calls, counter.TotalConsumed));
    }

    [Fact]
    public async Task A_failed_unit_releases_the_reservation_and_a_resume_counts_the_transactions_exactly_once()
    {
        var (rig, s, plan) = await ApprovedStage(true);
        var counter = new FakeCounter(CounterDecision.Allowed);
        var orch = new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit, counter);
        var three = new[] { MigrationContentKind.EffectiveHistoryTransaction, MigrationContentKind.EffectiveHistoryTransaction, MigrationContentKind.EffectiveHistoryTransaction };
        rig.Unit.FailBeforeCommit = true;
        Assert.Equal(["apply_unit_failed"], (await orch.ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()), three)).Refusals);
        Assert.Equal((3, 1, 0), (counter.LastCount, counter.Releases, counter.TotalConsumed));   // the real transaction count was reserved, then given back
        Assert.Equal(MigrationStageState.Approved, rig.Store.Stages[s.Id].State);
        rig.Unit.FailBeforeCommit = false;                                                       // resume: the same call again
        Assert.True((await orch.ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()), three)).IsOk);
        Assert.Equal((2, 1, 3), (counter.Calls, counter.Releases, counter.TotalConsumed));      // exactly 3 consumed once, not 6
        // an applied stage is immutable: a rerun never reaches the counter
        Assert.Equal(["opening_data_immutable"], (await orch.ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()), three)).Refusals);
        Assert.Equal(2, counter.Calls);
    }

    /// <summary>Models a racing second apply of the same stage: it runs to completion (and commits) inside the first apply's unit, BEFORE the first apply commits.</summary>
    private sealed class RacingUnit(Func<Task> winner, FakeApplyUnit inner) : IOpeningApplyUnit
    {
        private bool raced;
        public async Task<bool> ExecuteAsync(Guid companyId, Guid stageId, OpeningPlan plan, Func<CancellationToken, Task<bool>> commitStage, CancellationToken ct = default)
        {
            if (!raced) { raced = true; await winner(); }
            return await inner.ExecuteAsync(companyId, stageId, plan, commitStage, ct);
        }
    }

    [Fact]
    public async Task Two_racing_applies_of_one_stage_count_once_and_the_loser_never_releases_the_winners_reservation()
    {
        var (rig, s, plan) = await ApprovedStage(true);
        var counter = new FakeCounter(CounterDecision.Allowed);
        var three = new[] { MigrationContentKind.EffectiveHistoryTransaction, MigrationContentKind.EffectiveHistoryTransaction, MigrationContentKind.EffectiveHistoryTransaction };
        var winnerOrch = new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit, counter);
        MigrationStageResult? winnerResult = null;
        var loserOrch = new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, new RacingUnit(async () => winnerResult = await winnerOrch.ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()), three), rig.Unit), counter);
        var loser = await loserOrch.ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()), three);
        Assert.True(winnerResult!.IsOk);
        Assert.False(loser.IsOk);                                                            // lost the stage compare-and-set
        Assert.Equal(MigrationStageState.Applied, rig.Store.Stages[s.Id].State);
        Assert.Equal((1, 3), (counter.Releases, counter.TotalConsumed));                     // exactly one set of 3 counted; the loser released only its own hold
    }

    [Fact]
    public async Task A_refused_counter_inside_the_unit_leaves_the_stage_approved_and_writes_nothing()
    {
        var (rig, s, plan) = await ApprovedStage(true);
        var limited = new FakeCounter(CounterDecision.LimitReached);
        var r = await new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit, limited).ApplyAsync(Company, s.Id, Applier, s.Revision, plan, ApplyEv(Passing()), [MigrationContentKind.EffectiveHistoryTransaction]);
        Assert.Equal(["trial_limit_reached"], r.Refusals);
        Assert.Equal((0, 0, MigrationStageState.Approved), (rig.Unit.Executions, limited.Releases, rig.Store.Stages[s.Id].State));
    }

    [Fact]
    public async Task Duty_separation_and_stage_scope_still_hold_through_the_orchestrator()
    {
        var (rig, s, plan) = await ApprovedStage(true);
        rig.Perms.Grant(Checker, MigrationPermissions.Apply);
        var orch = new MigrationApplyOrchestrator(rig.Stages(true), rig.Store, rig.Unit);
        Assert.Contains("duty_separation_violation", (await orch.ApplyAsync(Company, s.Id, Checker, s.Revision, plan, ApplyEv(Passing()))).Refusals);   // the approver never applies
        Assert.Equal(["stage_not_found"], (await orch.ApplyAsync(Guid.NewGuid(), s.Id, Applier, s.Revision, plan, ApplyEv(Passing()))).Refusals);
        Assert.Equal(0, rig.Unit.Executions);
        Assert.Equal([MigrationContentKind.OpeningOpenItems, MigrationContentKind.OpeningStock], MigrationApplyOrchestrator.KindsOf(plan));
    }
}
