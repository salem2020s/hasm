using Hasm.Infrastructure.Licensing;
using Hasm.Infrastructure.Licensing.Gate;
using Hasm.Infrastructure.Licensing.State;
using Xunit;

namespace Hasm.Infrastructure.Tests;

// LW-M2 / Phase 4.2 L4b/L4c: startup reconciliation and installation-wide Trial floors, adversarially (clock rollback, lineage mismatch, floor bypass attempts). Pure, no database.
public class TrialFloorReconcilerTests
{
    private static readonly DateTimeOffset Now = GateFixtures.Now;
    private static CompanyTrialEvidence Co(Guid company, Guid? lineage, long counter, long events = 0, bool chain = true) => new(company, lineage, counter, events, chain);
    private static ReconcileInput In(IReadOnlyList<CompanyTrialEvidence> c, IReadOnlyList<SystemLineageRecord> r, long? local = null, DateTimeOffset? timeHw = null, DateTimeOffset? now = null) => new(c, r, local, timeHw, now ?? Now);
    private static bool Has(TrialReconciliation r, string code) => r.Findings.Any(f => f.Code == code);

    [Fact]
    public void A_clean_installation_reconciles_consistently_with_its_own_counter_as_the_floor()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(c, l, 30, 30)], [new(l, c, 30)], 30));
        Assert.True(r.Consistent); Assert.Equal(30, r.InstallationFloor); Assert.Empty(r.CompanyCounterFloors); Assert.Empty(r.RegistryRaises); Assert.Null(r.LocalFloorRaise);
    }

    [Fact]
    public void Restoring_an_older_company_database_cannot_lower_the_count_the_floor_raises_its_counter()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(c, l, 40, 40)], [new(l, c, 90)], 85));
        Assert.True(r.Consistent);
        Assert.Equal(90, r.InstallationFloor);
        Assert.Equal(90, r.CompanyCounterFloors[c]);   // the company counter continues from 90 (L4a floor arithmetic)
    }

    [Fact]
    public void Dropping_a_company_database_and_registering_a_new_company_does_not_yield_a_fresh_hundred()
    {
        var oldLineage = Guid.NewGuid(); var oldCompany = Guid.NewGuid(); var newLineage = Guid.NewGuid(); var newCompany = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(newCompany, newLineage, 0)], [new(oldLineage, oldCompany, 80), new(newLineage, newCompany, 0)], 80));
        Assert.True(r.Consistent);                                         // the dropped company is only an informational finding
        Assert.Contains(r.Findings, f => f.Code == TrialFindings.LineageWithoutCompany && !f.Blocking);
        Assert.Equal(80, r.InstallationFloor);
        Assert.Equal(80, r.CompanyCounterFloors[newCompany]);
        Assert.Equal(2, r.CompaniesEverCreated);
        var usage = TrialUsageFactory.Build(r, currentCompanies: 1, 1, 1, 1);
        Assert.Equal(2, usage.Companies);                                  // Trial companies count as EVER created
        Assert.Equal(LicenceStateKind.UnlicensedOverLimit, LicenceStateDerivation.Trial("license_absent", usage, Now).Kind);   // a second company ever created: read-only, never a fresh Trial
    }

    [Fact]
    public void A_deleted_local_state_file_does_not_lower_the_floor_the_registry_still_holds_it()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(c, l, 10)], [new(l, c, 70)], local: null));
        Assert.Equal(70, r.InstallationFloor);
        Assert.Equal(70, r.LocalFloorRaise);   // and the local file is raised back
    }

    [Fact]
    public void A_lowered_system_registry_does_not_lower_the_floor_the_local_file_and_the_company_still_hold_it()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(c, l, 55, 55)], [new(l, c, 0)], 60));
        Assert.Equal(60, r.InstallationFloor);
        Assert.Equal(60, r.RegistryRaises[l]);   // the registry is raised back to the company's effective count (max of its counter, events and the local floor)
    }

    [Fact]
    public void Wiping_the_registry_and_the_local_file_is_detected_as_an_unregistered_lineage_not_trusted()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(c, l, 90, 90)], [], null));
        Assert.False(r.Consistent);
        Assert.True(Has(r, TrialFindings.LineageUnregistered));
        Assert.Equal(90, r.InstallationFloor);   // the evidence still counts upward
    }

    [Fact]
    public void A_fresh_attacker_database_with_an_unregistered_lineage_is_a_blocking_finding_and_stays_at_the_floor()
    {
        var oldC = Guid.NewGuid(); var oldL = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(Guid.NewGuid(), Guid.NewGuid(), 0)], [new(oldL, oldC, 95)], 95));
        Assert.False(r.Consistent);
        Assert.Equal(95, r.InstallationFloor);
        var usage = TrialUsageFactory.Build(r, 1, 1, 1, 1);
        Assert.False(usage.TrialEvidenceConsistent);
        Assert.Equal("trial_counter_inconsistent", LicenceStateDerivation.Trial("license_absent", usage, Now).Code);
    }

    [Fact]
    public void Lineage_mismatch_between_registry_and_company_is_blocking()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var l = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(b, l, 5)], [new(l, a, 5)]));
        Assert.False(r.Consistent); Assert.True(Has(r, TrialFindings.LineageCompanyMismatch));
    }

    [Fact]
    public void One_lineage_reported_by_two_companies_is_a_duplicate_and_blocking()
    {
        var l = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(Guid.NewGuid(), l, 5), Co(Guid.NewGuid(), l, 5)], [new(l, null, 5)]));
        Assert.False(r.Consistent); Assert.True(Has(r, TrialFindings.LineageDuplicate));
    }

    [Fact]
    public void A_duplicated_registry_record_is_blocking_and_keeps_the_higher_floor()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(c, l, 1)], [new(l, c, 10), new(l, c, 20)]));
        Assert.False(r.Consistent); Assert.Equal(20, r.InstallationFloor);
    }

    [Fact]
    public void A_deleted_counter_row_missing_lineage_is_blocking()
    {
        var r = TrialFloorReconciler.Reconcile(In([Co(Guid.NewGuid(), null, 0)], [new(Guid.NewGuid(), null, 10)], 10));
        Assert.False(r.Consistent); Assert.True(Has(r, TrialFindings.LineageMissing));
        Assert.False(TrialFloorReconciler.Reconcile(In([Co(Guid.NewGuid(), Guid.Empty, 0)], [])).Consistent);
    }

    [Fact]
    public void A_broken_tamper_chain_is_blocking_but_the_recounted_events_still_raise_the_floor()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(c, l, 3, events: 40, chain: false)], [new(l, c, 3)]));
        Assert.False(r.Consistent); Assert.True(Has(r, TrialFindings.ChainInvalid));
        Assert.Equal(40, r.InstallationFloor);   // 40 stored events beat a counter edited down to 3
    }

    [Fact]
    public void Negative_values_are_blocking_findings_and_never_lower_anything()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var r = TrialFloorReconciler.Reconcile(In([Co(c, l, -5)], [new(l, c, -1)], 7));
        Assert.False(r.Consistent); Assert.Equal(7, r.InstallationFloor);
        Assert.Empty(r.CompanyCounterFloors);
    }

    [Fact]
    public void A_negative_local_floor_is_a_blocking_finding_not_a_silent_clamp()
    {
        var r = TrialFloorReconciler.Reconcile(In([], [], -3));
        Assert.False(r.Consistent);
        Assert.Contains(r.Findings, f => f.Code == TrialFindings.CounterNegative && f.Blocking);
        Assert.Equal(0, r.InstallationFloor);   // never lowered below zero, never raised from the bad value
        Assert.True(TrialFloorReconciler.Reconcile(In([], [], 0)).Consistent);
    }

    [Fact]
    public void An_empty_registry_lineage_is_reported_as_a_missing_lineage_not_a_negative_counter()
    {
        var r = TrialFloorReconciler.Reconcile(In([], [new(Guid.Empty, Guid.NewGuid(), 5)]));
        Assert.False(r.Consistent);
        Assert.Contains(r.Findings, f => f.Code == TrialFindings.LineageMissing && f.Blocking);
        Assert.DoesNotContain(r.Findings, f => f.Code == TrialFindings.CounterNegative);
    }

    [Fact]
    public void Status_notice_codes_carry_the_trial_prefix_exactly_once()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var rec = TrialFloorReconciler.Reconcile(In([Co(c, l, 3, events: 40, chain: false), Co(Guid.NewGuid(), Guid.NewGuid(), -1)], [new(l, c, 3)]));
        var usage = TrialUsageFactory.Build(rec, 2, 1, 1, 1);
        var view = LicenceStatusProjection.Build(LicenceStateDerivation.Trial("license_absent", usage, Now), usage, rec);
        Assert.Contains(view.Notices, n => n.Code == "trial_chain_invalid");
        Assert.Contains(view.Notices, n => n.Code == "trial_counter_negative");
        Assert.DoesNotContain(view.Notices, n => n.Code.StartsWith("trial_trial_", StringComparison.Ordinal));
    }

    [Fact]
    public void Clock_rollback_beyond_the_tolerance_is_reported_and_the_effective_time_never_goes_back()
    {
        var hw = Now.AddDays(10);
        var r = TrialFloorReconciler.Reconcile(In([], [], null, hw, Now));
        Assert.Equal(hw, r.EffectiveNow);
        Assert.Contains(r.Findings, f => f.Code == TrialFindings.ClockRollback && !f.Blocking);
        Assert.Null(r.LocalTimeRaise);
        var small = TrialFloorReconciler.Reconcile(In([], [], null, Now.AddMinutes(4), Now));   // within the 5 minute tolerance
        Assert.False(Has(small, TrialFindings.ClockRollback)); Assert.Equal(Now.AddMinutes(4), small.EffectiveNow);
    }

    [Fact]
    public void A_clock_moving_forward_raises_the_stored_time_and_a_first_run_stores_it()
    {
        Assert.Equal(Now, TrialFloorReconciler.Reconcile(In([], [], null, null, Now)).LocalTimeRaise);
        Assert.Equal(Now, TrialFloorReconciler.Reconcile(In([], [], null, Now.AddDays(-1), Now)).LocalTimeRaise);
    }

    [Fact]
    public void The_result_is_independent_of_the_order_of_the_inputs()
    {
        var cs = Enumerable.Range(0, 4).Select(i => (C: Guid.NewGuid(), L: Guid.NewGuid(), N: i * 10L)).ToList();
        var ev = cs.Select(x => Co(x.C, x.L, x.N, x.N)).ToList(); var reg = cs.Select(x => new SystemLineageRecord(x.L, x.C, x.N + 5)).ToList();
        var one = TrialFloorReconciler.Reconcile(In(ev, reg, 3)); var two = TrialFloorReconciler.Reconcile(In([.. ev.AsEnumerable().Reverse()], [.. reg.AsEnumerable().Reverse()], 3));
        Assert.Equal(one.InstallationFloor, two.InstallationFloor);
        Assert.Equal(one.Consistent, two.Consistent);
        Assert.Equal(one.CompanyCounterFloors.OrderBy(k => k.Key), two.CompanyCounterFloors.OrderBy(k => k.Key));
        Assert.Equal(one.RegistryRaises.OrderBy(k => k.Key), two.RegistryRaises.OrderBy(k => k.Key));
    }

    // ---- the injectable runner ----
    private sealed class Registry(params SystemLineageRecord[] records) : ITrialLineageRegistry
    {
        public List<(Guid, long)> Raises { get; } = [];
        public bool Throw; public bool Fail;
        public IReadOnlyList<SystemLineageRecord> Lineages() => Throw ? throw new InvalidOperationException() : records;
        public bool TryRaise(Guid lineageId, long highWater) { Raises.Add((lineageId, highWater)); return !Fail; }
    }
    private sealed class Local(long? floor, DateTimeOffset? time) : ILocalTrialFloorStore
    {
        public (long, DateTimeOffset?)? Raised; public bool Fail;
        public long? Floor() => floor; public DateTimeOffset? HighWaterTime() => time;
        public bool TryRaise(long f, DateTimeOffset? t) { Raised = (f, t); return !Fail; }
    }
    private sealed class EvidenceSource(params CompanyTrialEvidence[] e) : ICompanyTrialEvidenceSource { public IReadOnlyList<CompanyTrialEvidence> Evidence() => e; }
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    [Fact]
    public void The_runner_writes_only_monotone_raises_and_never_touches_a_company_counter()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var reg = new Registry(new SystemLineageRecord(l, c, 10)); var loc = new Local(5, Now.AddDays(-1));
        var r = new TrialStartupReconciler(reg, loc, new EvidenceSource(Co(c, l, 50, 50)), new FixedClock(Now)).Run();
        Assert.True(r.Consistent);
        Assert.Equal([(l, 50L)], reg.Raises);
        Assert.Equal((50L, (DateTimeOffset?)Now), loc.Raised);
        Assert.All(reg.Raises, x => Assert.True(x.Item2 > 10));   // never a lower value than stored
    }

    [Fact]
    public void A_negative_local_floor_stays_a_blocking_finding_and_the_runner_does_not_overwrite_the_local_file()
    {
        var loc = new Local(-3, Now.AddDays(-1));
        var r = new TrialStartupReconciler(new Registry(), loc, new EvidenceSource(), new FixedClock(Now)).Run();
        Assert.False(r.Consistent);
        Assert.Contains(r.Findings, f => f.Code == TrialFindings.CounterNegative && f.Blocking);
        Assert.Null(loc.Raised);   // the evidence is not erased: the next start sees the same negative floor and blocks again
        // a non-negative local file is still raised as before
        var ok = new Local(5, Now.AddDays(-1));
        new TrialStartupReconciler(new Registry(), ok, new EvidenceSource(), new FixedClock(Now)).Run();
        Assert.NotNull(ok.Raised);
    }

    [Fact]
    public void A_raise_that_could_not_be_persisted_is_a_blocking_finding_and_the_evidence_is_not_consistent()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var reg = new Registry(new SystemLineageRecord(l, c, 10)) { Fail = true };
        var r = new TrialStartupReconciler(reg, new Local(5, Now.AddDays(-1)), new EvidenceSource(Co(c, l, 50, 50)), new FixedClock(Now)).Run();
        Assert.False(r.Consistent); Assert.True(Has(r, TrialFindings.ReconciliationUnavailable));
        var loc = new Local(5, Now.AddDays(-1)) { Fail = true };
        var r2 = new TrialStartupReconciler(new Registry(new SystemLineageRecord(l, c, 10)), loc, new EvidenceSource(Co(c, l, 50, 50)), new FixedClock(Now)).Run();
        Assert.False(r2.Consistent); Assert.True(Has(r2, TrialFindings.ReconciliationUnavailable));
    }

    [Fact]
    public void A_clean_installation_makes_the_runner_write_nothing()
    {
        var c = Guid.NewGuid(); var l = Guid.NewGuid();
        var reg = new Registry(new SystemLineageRecord(l, c, 10)); var loc = new Local(10, Now);
        new TrialStartupReconciler(reg, loc, new EvidenceSource(Co(c, l, 10, 10)), new FixedClock(Now)).Run();
        Assert.Empty(reg.Raises); Assert.Null(loc.Raised);
    }

    [Fact]
    public void A_failing_port_is_a_blocking_finding_never_an_exception_and_never_a_guessed_count()
    {
        var reg = new Registry { Throw = true };
        var r = new TrialStartupReconciler(reg, new Local(null, null), new EvidenceSource(), new FixedClock(Now)).Run();
        Assert.False(r.Consistent); Assert.True(Has(r, TrialFindings.ReconciliationUnavailable));
        Assert.Equal(0, r.InstallationFloor); Assert.Empty(reg.Raises);
        Assert.False(TrialUsageFactory.Build(r, 0, 0, 0, 0).TrialEvidenceConsistent);
    }

    [Fact]
    public void Reconciliation_findings_surface_in_the_status_and_make_the_Trial_refuse_counted_postings()
    {
        var oldC = Guid.NewGuid(); var oldL = Guid.NewGuid();
        var rec = TrialFloorReconciler.Reconcile(In([Co(Guid.NewGuid(), Guid.NewGuid(), 0)], [new(oldL, oldC, 20)], 20));
        var usage = TrialUsageFactory.Build(rec, 1, 1, 1, 1);
        var state = LicenceStateDerivation.Trial("license_absent", usage, Now);
        var view = LicenceStatusProjection.Build(state, usage, rec);
        Assert.False(view.PostingAllowed); Assert.False(view.ReadOnly);
        Assert.Contains(view.Notices, n => n.Code == "trial_" + TrialFindings.LineageUnregistered);
        Assert.Contains(view.Notices, n => n.Code == "trial_evidence_inconsistent");
        var gate = new LicenceCountedActionGate(new GateFixtures.PolicyGate(state, usage), () => state, new GateFixtures.Selection([], [], [], []));
        Assert.Equal("trial_limit_reached", gate.Admit(GateFixtures.Req(CountedAction.StockDocumentPost)).Code);
    }
}

public class LicenceStatusProjectionTests
{
    [Fact]
    public void Missing_state_or_usage_is_read_only_posting_refused_and_says_so()
    {
        var v = LicenceStatusProjection.Build(null, null);
        Assert.True(v.ReadOnly); Assert.False(v.PostingAllowed); Assert.Equal("license_state_unavailable", v.StateReason);
        Assert.True(LicenceStatusProjection.Build(GateFixtures.Licensed(1), null).ReadOnly);
    }

    [Fact]
    public void Trial_active_allows_posting_and_the_limit_reached_does_not()
    {
        var u = GateFixtures.Usage(10);
        Assert.True(LicenceStatusProjection.Build(LicenceStateDerivation.Trial("license_absent", u, GateFixtures.Now), u).PostingAllowed);
        var full = GateFixtures.Usage(100);
        var v = LicenceStatusProjection.Build(LicenceStateDerivation.Trial("license_absent", full, GateFixtures.Now), full);
        Assert.False(v.PostingAllowed); Assert.False(v.ReadOnly);
        Assert.Contains(v.Notices, n => n.Code == "trial_limit_reached");
    }

    [Fact]
    public void A_read_only_licence_is_reported_read_only()
    {
        var v = LicenceStatusProjection.Build(GateFixtures.ReadOnly(), GateFixtures.Usage());
        Assert.True(v.ReadOnly); Assert.False(v.PostingAllowed);
    }

    [Fact]
    public void Over_limit_licences_carry_notices_with_the_exact_numbers_option_A()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
        var sel = new GateFixtures.Selection([a, b, c], [a], [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()], []);
        var v = LicenceStatusProjection.Build(GateFixtures.Licensed(1, seats: 2), GateFixtures.Usage(), null, sel);
        Assert.False(v.ReadOnly);   // the licence is not read-only: the customer selects
        var n = Assert.Single(v.Notices, x => x.Code == "companies_over_limit");
        Assert.Equal("1", n.Params["limit"]); Assert.Equal("3", n.Params["existing"]);
        Assert.Equal("3", Assert.Single(v.Notices, x => x.Code == "seats_over_limit").Params["enabled"]);
    }

    [Fact]
    public void The_view_carries_no_identifier_key_or_token_property()
    {
        foreach (var t in new[] { typeof(LicenceStatusView), typeof(StatusLimits), typeof(StatusUsage), typeof(StatusNotice) })
            foreach (var p in t.GetProperties())
                Assert.DoesNotMatch(@"(^|(?<=[a-z]))(Id|Key|Token|Thumbprint|Signature|Licence|Activation)(?=[A-Z]|$)", p.Name);   // camel-case WORDS, so "Evidence" is not an "Id"
    }
}
