using System.Text.RegularExpressions;
using Hasm.Infrastructure.Licensing;
using Hasm.Infrastructure.Licensing.Gate;
using Hasm.Infrastructure.Licensing.State;
using Xunit;

namespace Hasm.Infrastructure.Tests;

// LW-M2 / Phase 4.2 L4b/L4c service layer: the call-site seam, the over-limit rules (D-595 option A), the startup reconciliation and the installation-wide Trial floors. Pure, inert, nothing is wired (pinned by a source scan).
internal static class GateFixtures
{
    public static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
    public static readonly Guid Actor = Guid.NewGuid();

    public static EntitlementPayload Payload(int companies, int seats = 2) =>
        new("HASM", "lic-aaaa-bbbb", "act-1", 5, "perpetual", "standalone", "inst-1", new string('a', 64), "standard", "", companies, "named", seats, "none", 1, Now.AddDays(-30), Now.AddDays(300), null, null, null, null, null, Now.AddDays(-400), Now.AddDays(-400));

    public static LicenceSnapshot Licensed(int companies, int seats = 2) =>
        new(LicenceStateKind.PerpetualActive, Capability.Full, "license_valid", EntitlementBasis.Perpetual, null, LicenceStateDerivation.LimitsOf(Payload(companies, seats)), Payload(companies, seats), true, Now);

    public static LicenceSnapshot ReadOnly() =>
        new(LicenceStateKind.PerpetualVersionNotEntitled, Capability.ReadOnly, "license_version_not_entitled", EntitlementBasis.Perpetual, null, LicenceStateDerivation.LimitsOf(Payload(1)), Payload(1), false, Now);

    public static UsageSnapshot Usage(long counted = 0, bool consistent = true) => new(1, 1, 1, 1, counted, consistent);

    public sealed class PolicyGate(LicenceSnapshot? state, UsageSnapshot? usage) : ILicenceEnforcementGate
    {
        public EnforcementDecision Check(EnforcementRequest request) => LicenceEnforcementPolicy.Decide(state, usage, request);
    }

    public sealed class Selection(IReadOnlyCollection<Guid> companies, IReadOnlyCollection<Guid> writable, IReadOnlyCollection<Guid> users, IReadOnlyCollection<Guid> seated) : IOverLimitSelectionSource
    {
        public IReadOnlyCollection<Guid> ExistingCompanies() => companies;
        public IReadOnlyCollection<Guid> WritableCompanies() => writable;
        public IReadOnlyCollection<Guid> EnabledUsers() => users;
        public IReadOnlyCollection<Guid> SeatedUsers() => seated;
    }

    public static CountedActionRequest Req(CountedAction a, Guid? company = null, Guid? actor = null, Guid? corrects = null, int occ = 1, int cocc = 1, Guid? doc = null) =>
        new(a, company ?? Guid.NewGuid(), doc ?? Guid.NewGuid(), occ, actor ?? Actor, PostingChannel.UserInterface, corrects, cocc);
}

public class CountedActionGateTests
{
    private static readonly CountedAction[] Reversals = [CountedAction.JournalReverse, CountedAction.StockReverse, CountedAction.StockAdjustmentReverse, CountedAction.CashVoucherReverse, CountedAction.CashTransferReverse, CountedAction.CommercialReverse];

    [Fact]
    public void Every_counted_action_is_catalogued_and_yields_a_coherent_server_derived_fact()
    {
        foreach (var a in Enum.GetValues<CountedAction>())
        {
            Assert.NotNull(CountedActionCatalogue.SpecOf(a));
            var (fact, code) = CountedActionFacts.Build(GateFixtures.Req(a, corrects: Reversals.Contains(a) ? Guid.NewGuid() : null));
            Assert.True(fact is not null, $"{a}: {code}");
            Assert.True(TrialEventKeys.IsServerDerived(fact!.Key));
            Assert.True(TrialEventKeys.IsCoherent(fact));
            Assert.Equal(Reversals.Contains(a) ? PostingNature.Correction : PostingNature.BusinessTransaction, fact.Nature);
        }
    }

    [Fact]
    public void The_catalogue_covers_every_business_and_reversal_kind_of_the_design_table_and_no_system_kind()
    {
        var covered = Enum.GetValues<CountedAction>().Select(a => CountedActionCatalogue.SpecOf(a)!.Kind).ToHashSet();
        var expected = Enum.GetValues<TrialEventKind>().Where(k => k is not (TrialEventKind.OpeningBalance or TrialEventKind.SystemEntry or TrialEventKind.MasterDataImport)).ToHashSet();
        Assert.Equal(expected.OrderBy(k => k), covered.OrderBy(k => k));
    }

    [Fact]
    public void The_stocktake_counts_as_a_stock_adjustment_event_keyed_by_its_adjustment_source()
    {
        var doc = Guid.NewGuid();
        var (st, _) = CountedActionFacts.Build(GateFixtures.Req(CountedAction.StocktakeApprove, doc: doc));
        var (adj, _) = CountedActionFacts.Build(GateFixtures.Req(CountedAction.StockAdjustmentPost, doc: doc));
        Assert.Equal(adj!.Key, st!.Key);   // the same adjustment source cannot count twice through the two paths
    }

    [Fact]
    public void A_reversal_derives_its_target_key_from_the_persisted_original_with_the_base_kind()
    {
        var original = Guid.NewGuid();
        var (fact, _) = CountedActionFacts.Build(GateFixtures.Req(CountedAction.CashVoucherReverse, corrects: original, cocc: 3));
        Assert.Equal(TrialEventKeys.ForPostedDocument(TrialEventKind.CashVoucher, original, 3), fact!.Corrects);
    }

    [Fact]
    public void Malformed_requests_are_refused_fail_closed()
    {
        Assert.Equal("license_operation_unknown", CountedActionFacts.Build(null).Code);
        Assert.Equal("license_operation_unknown", CountedActionFacts.Build(GateFixtures.Req((CountedAction)999)).Code);
        Assert.Equal("trial_event_invalid", CountedActionFacts.Build(GateFixtures.Req(CountedAction.StockDocumentPost, doc: Guid.Empty)).Code);
        Assert.Equal("trial_event_invalid", CountedActionFacts.Build(GateFixtures.Req(CountedAction.StockDocumentPost, company: Guid.Empty)).Code);
        Assert.Equal("trial_event_invalid", CountedActionFacts.Build(GateFixtures.Req(CountedAction.StockDocumentPost, actor: Guid.Empty)).Code);
        Assert.Equal("trial_event_invalid", CountedActionFacts.Build(GateFixtures.Req(CountedAction.StockDocumentPost, occ: 0)).Code);
        Assert.Equal("trial_event_invalid", CountedActionFacts.Build(GateFixtures.Req(CountedAction.StockDocumentPost, occ: TrialEventKeys.MaxOccurrence + 1)).Code);
        Assert.Equal("trial_event_invalid", CountedActionFacts.Build(GateFixtures.Req(CountedAction.CashVoucherReverse)).Code);                        // a "reversal" naming no original is not a correction
        Assert.Equal("trial_event_invalid", CountedActionFacts.Build(GateFixtures.Req(CountedAction.CashVoucherReverse, corrects: Guid.Empty)).Code);
        Assert.Equal("trial_event_invalid", CountedActionFacts.Build(GateFixtures.Req(CountedAction.CashVoucherReverse, corrects: Guid.NewGuid(), cocc: 0)).Code);
        Assert.Equal("trial_event_nature_mismatch", CountedActionFacts.Build(GateFixtures.Req(CountedAction.CashVoucherApprove, corrects: Guid.NewGuid())).Code);   // a counted action cannot smuggle a link
        Assert.Equal("trial_event_invalid", CountedActionFacts.Build(GateFixtures.Req(CountedAction.StockDocumentPost) with { Channel = (PostingChannel)99 }).Code);
    }

    [Fact]
    public void The_default_gate_allows_and_produces_no_fact_so_nothing_is_counted()
    {
        var d = NoOpCountedActionGate.Instance.Admit(GateFixtures.Req(CountedAction.StockDocumentPost));
        Assert.True(d.Allowed); Assert.Null(d.Fact); Assert.Equal("not_enforced", d.Code);
    }

    private static ICountedActionGate Gate(LicenceSnapshot s, UsageSnapshot u, IOverLimitSelectionSource? sel = null) =>
        new LicenceCountedActionGate(new GateFixtures.PolicyGate(s, u), () => s, sel ?? new GateFixtures.Selection([], [], [], []));

    [Fact]
    public void Trial_active_admits_a_counted_posting_with_the_fact_for_the_counter()
    {
        var u = GateFixtures.Usage(10);
        var d = Gate(LicenceStateDerivation.Trial("license_absent", u, GateFixtures.Now), u).Admit(GateFixtures.Req(CountedAction.JournalManualPost));
        Assert.True(d.Allowed); Assert.NotNull(d.Fact);
    }

    [Fact]
    public void At_the_Trial_limit_a_counted_posting_is_refused_but_a_linked_reversal_is_still_admitted()
    {
        var u = GateFixtures.Usage(100);
        var s = LicenceStateDerivation.Trial("license_absent", u, GateFixtures.Now);
        var gate = Gate(s, u);
        Assert.Equal("trial_limit_reached", gate.Admit(GateFixtures.Req(CountedAction.CommercialDocumentApprove)).Code);
        Assert.True(gate.Admit(GateFixtures.Req(CountedAction.CommercialReverse, corrects: Guid.NewGuid())).Allowed);
    }

    [Fact]
    public void Inconsistent_trial_evidence_refuses_counted_postings()
    {
        var u = GateFixtures.Usage(5, consistent: false);
        var d = Gate(LicenceStateDerivation.Trial("license_absent", u, GateFixtures.Now), u).Admit(GateFixtures.Req(CountedAction.StockDocumentPost));
        Assert.False(d.Allowed); Assert.Equal("trial_limit_reached", d.Code);
    }

    [Fact]
    public void A_read_only_licence_refuses_every_counted_action_including_reversals()
    {
        var gate = Gate(GateFixtures.ReadOnly(), GateFixtures.Usage());
        foreach (var a in Enum.GetValues<CountedAction>())
            Assert.Equal("license_read_only", gate.Admit(GateFixtures.Req(a, corrects: Reversals.Contains(a) ? Guid.NewGuid() : null)).Code);
    }

    [Fact]
    public void A_licensed_state_within_its_limits_admits_every_action()
    {
        var c = Guid.NewGuid();
        var gate = Gate(GateFixtures.Licensed(2), GateFixtures.Usage(), new GateFixtures.Selection([c], [], [GateFixtures.Actor], []));
        foreach (var a in Enum.GetValues<CountedAction>())
            Assert.True(gate.Admit(GateFixtures.Req(a, company: c, corrects: Reversals.Contains(a) ? Guid.NewGuid() : null)).Allowed);
    }

    [Fact]
    public void Option_A_over_the_company_limit_only_the_customers_selected_company_is_writable()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
        var gate = Gate(GateFixtures.Licensed(1), GateFixtures.Usage(), new GateFixtures.Selection([a, b, c], [b], [GateFixtures.Actor], [GateFixtures.Actor]));
        Assert.True(gate.Admit(GateFixtures.Req(CountedAction.StockDocumentPost, company: b)).Allowed);
        Assert.Equal(OverLimitSelection.CompanyNotWritable, gate.Admit(GateFixtures.Req(CountedAction.StockDocumentPost, company: a)).Code);
        Assert.Equal(OverLimitSelection.CompanyNotWritable, gate.Admit(GateFixtures.Req(CountedAction.StockReverse, company: c, corrects: Guid.NewGuid())).Code);   // reversals too: licence read-only for that company
    }

    [Fact]
    public void Option_A_with_nothing_selected_yet_or_an_oversized_selection_makes_no_company_writable_fail_closed()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var none = Gate(GateFixtures.Licensed(1), GateFixtures.Usage(), new GateFixtures.Selection([a, b], [], [GateFixtures.Actor], []));
        Assert.Equal(OverLimitSelection.CompanyNotWritable, none.Admit(GateFixtures.Req(CountedAction.StockDocumentPost, company: a)).Code);
        var tooMany = Gate(GateFixtures.Licensed(1), GateFixtures.Usage(), new GateFixtures.Selection([a, b], [a, b], [GateFixtures.Actor], []));
        Assert.Equal(OverLimitSelection.SelectionInvalid, tooMany.Admit(GateFixtures.Req(CountedAction.StockDocumentPost, company: a)).Code);
    }

    [Fact]
    public void Option_A_named_seats_over_the_limit_only_seated_users_write()
    {
        var c = Guid.NewGuid(); var seated = Guid.NewGuid(); var other = Guid.NewGuid();
        var gate = Gate(GateFixtures.Licensed(5, seats: 1), GateFixtures.Usage(), new GateFixtures.Selection([c], [], [seated, other], [seated]));
        Assert.True(gate.Admit(GateFixtures.Req(CountedAction.CashVoucherApprove, company: c, actor: seated)).Allowed);
        Assert.Equal(OverLimitSelection.SeatNotAssigned, gate.Admit(GateFixtures.Req(CountedAction.CashVoucherApprove, company: c, actor: other)).Code);
    }

    [Fact]
    public void A_selection_that_names_a_nonexistent_company_does_not_grant_it_and_cannot_displace_the_limit()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var ghost = Guid.NewGuid();
        // [ghost, a] with limit 1: the ghost is ignored, so a is the only valid selection and stays writable; b does not
        var gate = Gate(GateFixtures.Licensed(1), GateFixtures.Usage(), new GateFixtures.Selection([a, b], [ghost, a], [GateFixtures.Actor], []));
        Assert.True(gate.Admit(GateFixtures.Req(CountedAction.StockDocumentPost, company: a)).Allowed);
        Assert.False(gate.Admit(GateFixtures.Req(CountedAction.StockDocumentPost, company: b)).Allowed);
        Assert.False(gate.Admit(GateFixtures.Req(CountedAction.StockDocumentPost, company: ghost)).Allowed);
    }

    // ---- review round (exact-head review of main 8a7f5373): L1, L3, N2 ----
    [Fact]
    public void A_null_snapshot_refuses_every_counted_action_and_the_gate_never_allows_without_a_snapshot()   // L1 (mutation M7)
    {
        var s = GateFixtures.Licensed(1);
        var gate = new LicenceCountedActionGate(new GateFixtures.PolicyGate(s, GateFixtures.Usage()), () => null, new GateFixtures.Selection([], [], [], []));
        foreach (var a in Enum.GetValues<CountedAction>())
        {
            var d = gate.Admit(GateFixtures.Req(a, corrects: Reversals.Contains(a) ? Guid.NewGuid() : null));
            Assert.False(d.Allowed, a.ToString()); Assert.Null(d.Fact); Assert.Equal("license_read_only", d.Code);
        }
    }

    [Fact]
    public void The_trial_limit_comes_from_the_same_snapshot_as_the_decision_and_a_state_change_between_the_reads_never_admits()   // L3
    {
        var u = GateFixtures.Usage(10);
        var trial = LicenceStateDerivation.Trial("license_absent", u, GateFixtures.Now);
        var d = Gate(trial, u).Admit(GateFixtures.Req(CountedAction.JournalManualPost));
        Assert.True(d.Allowed); Assert.Equal(trial.Limits.TrialTransactions, d.TrialLimit); Assert.NotNull(d.TrialLimit);
        var lic = GateFixtures.Licensed(1, 1);
        var dl = Gate(lic, GateFixtures.Usage(), new GateFixtures.Selection([], [], [], [])).Admit(GateFixtures.Req(CountedAction.JournalManualPost));
        Assert.True(dl.Allowed); Assert.Null(dl.TrialLimit);                  // a licence lifts the Trial limit
        // the enforcement read sees a licensed state, the snapshot read sees the licence gone (read-only): refused, never admitted with limit null
        var racing = new LicenceCountedActionGate(new GateFixtures.PolicyGate(lic, GateFixtures.Usage()), () => GateFixtures.ReadOnly(), new GateFixtures.Selection([], [], [], []));
        Assert.False(racing.Admit(GateFixtures.Req(CountedAction.JournalManualPost)).Allowed);
    }

    private static IWriteScopeGate WGate(LicenceSnapshot s, IOverLimitSelectionSource sel, UsageSnapshot? u = null) =>
        new LicenceWriteScopeGate(() => (s, u ?? GateFixtures.Usage()), sel);

    private static readonly LicensedOperation[] ScopedWrites = [LicensedOperation.DraftCreateOrEdit, LicensedOperation.CountedPosting, LicensedOperation.CorrectionPosting, LicensedOperation.DocumentApproval,
        LicensedOperation.MasterDataWrite, LicensedOperation.BusinessDataWrite, LicensedOperation.SettingsWrite, LicensedOperation.MasterDataImport, LicensedOperation.TransactionImport,
        LicensedOperation.CreateBranch, LicensedOperation.CreateWarehouse];   // D5: the creation classes are company-scoped too (wiring question W-2 in the audit); CreateOrEnableUser has its own test (its policy limit is the seat count)

    [Fact]
    public void N2_every_write_class_is_limited_to_the_selected_companies_and_seated_users_over_the_limit()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var seated = Guid.NewGuid(); var other = Guid.NewGuid();
        var gate = WGate(GateFixtures.Licensed(1, 1), new GateFixtures.Selection([a, b], [b], [seated, other], [seated]), new UsageSnapshot(2, 2, 1, 1, 0, true));
        foreach (var op in ScopedWrites)
        {
            Assert.True(gate.Admit(new(op, b, seated)).Allowed, op.ToString());
            Assert.Equal(OverLimitSelection.CompanyNotWritable, gate.Admit(new(op, a, seated)).Code);                 // unselected company
            Assert.Equal(OverLimitSelection.SeatNotAssigned, gate.Admit(new(op, b, other)).Code);                     // seatless user
            Assert.Equal(WriteScope.ScopeInvalid, gate.Admit(new(op, Guid.Empty, seated)).Code);                      // no company named
            Assert.Equal(WriteScope.ScopeInvalid, gate.Admit(new(op, b, Guid.Empty)).Code);                          // no actor named
        }
        // reads and licence recovery are never scoped; module use is not a write
        foreach (var op in new[] { LicensedOperation.Read, LicensedOperation.Report, LicensedOperation.Export, LicensedOperation.Backup, LicensedOperation.LicenceManagement, LicensedOperation.DraftRetain })
            Assert.True(gate.Admit(new(op, a, other)).Allowed, op.ToString());
        Assert.True(gate.Admit(new(LicensedOperation.UseFeature, a, other, "sales")).Allowed);
    }

    [Fact]
    public void D4_the_write_gate_decides_policy_trial_limit_and_scope_on_ONE_snapshot()
    {
        var a = Guid.NewGuid(); var reads = 0;
        var u = GateFixtures.Usage(100);
        var trial = LicenceStateDerivation.Trial("license_absent", u, GateFixtures.Now);
        var gate = new LicenceWriteScopeGate(() => { reads++; return (trial, u); }, new GateFixtures.Selection([], [], [], []));
        Assert.Equal("trial_limit_reached", gate.Admit(new(LicensedOperation.DocumentApproval, a, GateFixtures.Actor)).Code);
        Assert.Equal(1, reads);                                                                                      // exactly one read per decision
        Assert.True(gate.Admit(new(LicensedOperation.MasterDataWrite, a, GateFixtures.Actor)).Allowed);
        // E1 of the delta-2 review: the ADMITTED path (policy, then scope) is where a second read would be the real D4 race; every scoped write must also cost exactly one read.
        var licensed = GateFixtures.Licensed(5, 5); var lu = GateFixtures.Usage(); var lreads = 0;
        var admitted = new LicenceWriteScopeGate(() => { lreads++; return (licensed, lu); }, new GateFixtures.Selection([a], [a], [GateFixtures.Actor], [GateFixtures.Actor]));
        foreach (var op in ScopedWrites)
        {
            lreads = 0;
            Assert.True(admitted.Admit(new(op, a, GateFixtures.Actor)).Allowed, op.ToString());
            Assert.Equal(1, lreads);
        }
        var ro = new LicenceWriteScopeGate(() => (GateFixtures.ReadOnly(), GateFixtures.Usage()), new GateFixtures.Selection([a], [a], [GateFixtures.Actor], [GateFixtures.Actor]));
        foreach (var op in ScopedWrites) Assert.Equal("license_read_only", ro.Admit(new(op, a, GateFixtures.Actor)).Code);
    }

    [Fact]
    public void D5_creating_or_enabling_a_user_is_company_scoped_and_seat_scoped_over_the_limit_wiring_question_W3()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var seated = Guid.NewGuid(); var other = Guid.NewGuid();
        var gate = WGate(GateFixtures.Licensed(1, 5), new GateFixtures.Selection([a, b], [b], [seated, other], [seated]), new UsageSnapshot(2, 2, 1, 1, 0, true));
        Assert.True(gate.Admit(new(LicensedOperation.CreateOrEnableUser, b, seated)).Allowed);
        Assert.Equal(OverLimitSelection.CompanyNotWritable, gate.Admit(new(LicensedOperation.CreateOrEnableUser, a, seated)).Code);
        Assert.Equal(WriteScope.ScopeInvalid, gate.Admit(new(LicensedOperation.CreateOrEnableUser, Guid.Empty, seated)).Code);   // a system-level user needs the call site to decide its scope (W-3)
        var full = WGate(GateFixtures.Licensed(5, 1), new GateFixtures.Selection([a], [], [seated, other], [seated]), new UsageSnapshot(1, 1, 1, 1, 0, true));
        Assert.Equal("user_limit_reached", full.Admit(new(LicensedOperation.CreateOrEnableUser, a, seated)).Code);                // the policy limit comes first
    }

    [Fact]
    public void N2_with_nothing_selected_no_company_is_writable_and_an_oversized_selection_fails_closed_while_reads_stay_allowed()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var none = WGate(GateFixtures.Licensed(1, 5), new GateFixtures.Selection([a, b], [], [GateFixtures.Actor], []), new UsageSnapshot(2, 1, 1, 1, 0, true));
        foreach (var op in ScopedWrites) Assert.False(none.Admit(new(op, a, GateFixtures.Actor)).Allowed, op.ToString());
        var many = WGate(GateFixtures.Licensed(1, 5), new GateFixtures.Selection([a, b], [a, b], [GateFixtures.Actor], []), new UsageSnapshot(2, 1, 1, 1, 0, true));
        Assert.Equal(OverLimitSelection.SelectionInvalid, many.Admit(new(LicensedOperation.MasterDataWrite, a, GateFixtures.Actor)).Code);
        Assert.True(none.Admit(new(LicensedOperation.Read, a, GateFixtures.Actor)).Allowed);
        Assert.True(none.Admit(new(LicensedOperation.Export, a, GateFixtures.Actor)).Allowed);
    }

    [Fact]
    public void N2_within_the_limits_nothing_is_restricted_trial_and_read_only_are_decided_by_the_policy_and_creating_a_company_needs_only_a_seat()
    {
        var a = Guid.NewGuid();
        var within = WGate(GateFixtures.Licensed(5, 5), new GateFixtures.Selection([a], [], [GateFixtures.Actor], []));
        foreach (var op in ScopedWrites) Assert.True(within.Admit(new(op, a, GateFixtures.Actor)).Allowed, op.ToString());
        var ro = WGate(GateFixtures.ReadOnly(), new GateFixtures.Selection([a], [a], [GateFixtures.Actor], [GateFixtures.Actor]));
        foreach (var op in ScopedWrites) Assert.Equal("license_read_only", ro.Admit(new(op, a, GateFixtures.Actor)).Code);
        var seatless = WGate(GateFixtures.Licensed(5, 1), new GateFixtures.Selection([a], [], [GateFixtures.Actor, Guid.NewGuid()], []), new UsageSnapshot(0, 2, 1, 1, 0, true));
        Assert.Equal(OverLimitSelection.SeatNotAssigned, seatless.Admit(new(LicensedOperation.CreateCompany, Guid.Empty, GateFixtures.Actor)).Code);
        var trial = LicenceStateDerivation.Trial("license_absent", GateFixtures.Usage(), GateFixtures.Now);
        Assert.True(WGate(trial, new GateFixtures.Selection([], [], [], []), GateFixtures.Usage()).Admit(new(LicensedOperation.MasterDataWrite, a, GateFixtures.Actor)).Allowed);
        Assert.True(new LicenceWriteScopeGate(() => null, new GateFixtures.Selection([], [], [], [])).Admit(new(LicensedOperation.Read, a, GateFixtures.Actor)).Allowed);   // reads never need the state
        Assert.Equal("license_read_only", new LicenceWriteScopeGate(() => null, new GateFixtures.Selection([], [], [], [])).Admit(new(LicensedOperation.MasterDataWrite, a, GateFixtures.Actor)).Code);   // D4: no state, no write
        Assert.Equal("license_operation_unknown", within.Admit(null!).Code);
        Assert.Equal("license_operation_unknown", within.Admit(new((LicensedOperation)999, a, GateFixtures.Actor)).Code);
        var throwing = new LicenceWriteScopeGate(() => throw new InvalidOperationException(), new GateFixtures.Selection([], [], [], []));
        Assert.False(throwing.Admit(new(LicensedOperation.MasterDataWrite, a, GateFixtures.Actor)).Allowed);
    }

    [Fact]
    public void The_gate_never_throws_a_failing_collaborator_is_a_refusal()
    {
        var s = GateFixtures.Licensed(1);
        var throwing = new LicenceCountedActionGate(new GateFixtures.PolicyGate(s, GateFixtures.Usage()), () => throw new InvalidOperationException(), new GateFixtures.Selection([], [], [], []));
        Assert.Equal("license_read_only", throwing.Admit(GateFixtures.Req(CountedAction.StockDocumentPost)).Code);
        var nullState = new LicenceCountedActionGate(new GateFixtures.PolicyGate(s, GateFixtures.Usage()), () => null, new GateFixtures.Selection([], [], [], []));
        Assert.Equal("license_read_only", nullState.Admit(GateFixtures.Req(CountedAction.StockDocumentPost)).Code);
        Assert.Equal("license_operation_unknown", Gate(s, GateFixtures.Usage()).Admit(null!).Code);
    }

    [Fact]
    public void Option_A_selection_rules_are_exact()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        Assert.True(OverLimitSelection.EvaluateCompany(null, [a, b], [], a).Writable);                       // not limited
        Assert.True(OverLimitSelection.EvaluateCompany(2, [a, b], [], a).Writable);                          // at the limit: nothing is over
        Assert.Equal(OverLimitVerdict.SelectionInvalid, OverLimitSelection.EvaluateCompany(-1, [a], [], a).Verdict);
        Assert.Equal(OverLimitVerdict.SelectionInvalid, OverLimitSelection.EvaluateCompany(1, null, [], a).Verdict);
        Assert.Equal(OverLimitSelection.SubjectUnknown, OverLimitSelection.EvaluateCompany(0, [a], [], Guid.NewGuid()).Code);
        Assert.False(OverLimitSelection.EvaluateCompany(0, [a], [a], a).Writable);                           // a limit of zero: the selection cannot exceed it
        Assert.True(OverLimitSelection.IsAcceptableSelection(1, [a, b], [a]));
        Assert.False(OverLimitSelection.IsAcceptableSelection(1, [a, b], [a, b]));
        Assert.False(OverLimitSelection.IsAcceptableSelection(2, [a, b], [a, a]));
        Assert.False(OverLimitSelection.IsAcceptableSelection(2, [a], [a, Guid.NewGuid()]));
        Assert.False(OverLimitSelection.IsAcceptableSelection(1, [a], null));
    }

    [Fact]
    public void Nothing_in_the_product_references_the_gate_namespace_and_the_gate_folder_is_free_of_hosting_and_io_code()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "src", "backend", "Hasm.slnx"))) d = d.Parent;
        Assert.NotNull(d);
        var sep = Path.DirectorySeparatorChar;
        var licensing = Path.Combine(d!.FullName, "src", "backend", "Hasm.Infrastructure", "Licensing");
        var re = new Regex(@"Licensing\.Gate|ICountedActionGate|LicenceCountedActionGate|TrialStartupReconciler|TrialFloorReconciler|OverLimitSelection|LicenceStatusProjection");
        foreach (var f in Directory.EnumerateFiles(Path.Combine(d.FullName, "src", "backend"), "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains($"{sep}obj{sep}") && !p.Contains($"{sep}bin{sep}") && !p.StartsWith(licensing, StringComparison.Ordinal)))
            Assert.False(re.IsMatch(File.ReadAllText(f)), $"{Path.GetFileName(f)} references the licence gate layer");
        foreach (var f in Directory.EnumerateFiles(Path.Combine(licensing, "Gate"), "*.cs"))
        {
            var code = Regex.Replace(File.ReadAllText(f), @"//[^\n]*", "");
            foreach (var banned in new[] { "Microsoft.Extensions", "IServiceCollection", "AddSingleton", "AddScoped", "AddTransient", "IHostedService", "WebApplication", "MapGet", "MapPost", "Npgsql", "File.", "Directory.", "HttpClient", "Process.", "DateTime.UtcNow", "DateTimeOffset.UtcNow" })
                Assert.DoesNotContain(banned, code);
        }
    }
}
