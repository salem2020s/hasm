using Hasm.Infrastructure.BankReconciliation;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw25;

/// <summary>
/// LW-V3 T-CASH-006 (D-648 PROPOSED-INERT, in-memory port only): residual request-validation and sealed-evidence facts the original workflow tests do not pin: empty principal, missing permission and note on every step,
/// execution after expiry, a rejected request never executing, exactly-once execution under a lost compare-and-set, no mutation of the closed evidence, and seal sensitivity to match voiding and differences.
/// No storage, no route, no DI, gate still OFF in production.
/// </summary>
public sealed class V3BankReopenWorkflowResidualTests
{
    private static readonly Guid S = Guid.NewGuid(), A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();
    private static readonly ISet<string> Req = new HashSet<string> { ReconciliationReopenPermissions.RequestReopen };
    private static readonly ISet<string> Appr = new HashSet<string> { ReconciliationReopenPermissions.ApproveReopen };
    private static readonly string H1 = new('a', 64);
    private const string Reason = "bank statement line matched to the wrong cheque";
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);

    private sealed class Port : IReconciliationReopenPort, IReconciliationFiscalPeriodProbe
    {
        public DateTimeOffset Now = T0;
        public ReconciliationEvidence Ev = Evidence();
        public string Seal;
        public readonly Dictionary<Guid, ReopenRequest> Rs = new();
        public readonly List<ReconciliationAuditEntry> Log = new();
        public int Successors;
        public bool FailNextTransition;
        public Port() { Seal = ReconciliationEvidenceSeal.Compute(Ev); }
        public ReconciliationEvidence? GetClosedEvidence(Guid id) => Ev;
        public string? GetStoredSeal(Guid id) => Seal;
        public ReopenRequest? Get(Guid id) => Rs.GetValueOrDefault(id);
        public bool HasExecutedRequest(Guid id) => Rs.Values.Any(r => r.SessionId == id && r.Status == ReopenRequestStatus.Executed);
        public bool HasLiveRequest(Guid id, DateTimeOffset now) => Rs.Values.Any(r => r.SessionId == id && r.Status is ReopenRequestStatus.Pending or ReopenRequestStatus.Approved && r.ExpiresAtUtc > now);
        public void ExpireStale(Guid id, DateTimeOffset now) { foreach (var r in Rs.Values.Where(r => r.SessionId == id && r.Status is ReopenRequestStatus.Pending or ReopenRequestStatus.Approved && r.ExpiresAtUtc <= now).ToList()) Rs[r.Id] = r with { Status = ReopenRequestStatus.Expired }; }
        public bool TryInsert(ReopenRequest r) { if (HasLiveRequest(r.SessionId, DateTimeOffset.MinValue)) return false; Rs[r.Id] = r; return true; }
        public bool TryTransition(Guid id, ReopenRequestStatus expected, ReopenRequest u)
        {
            if (FailNextTransition && u.Status == ReopenRequestStatus.Executed) { FailNextTransition = false; return false; }
            if (!Rs.TryGetValue(id, out var c) || c.Status != expected) return false;
            Rs[id] = u; return true;
        }
        public bool FailNextExecute;
        public Guid? TryExecute(Guid requestId, Guid sessionId)
        {
            if (FailNextExecute) { FailNextExecute = false; return null; }
            if (!Rs.TryGetValue(requestId, out var c) || c.Status != ReopenRequestStatus.Approved) return null;
            Successors++; var s = Guid.NewGuid(); Rs[requestId] = c with { Status = ReopenRequestStatus.Executed, SuccessorSessionId = s }; return s;
        }
        public void Append(ReconciliationAuditEntry e) => Log.Add(e);
        public bool TouchesFinalClosedPeriod(Guid id) => false;
    }

    private static readonly Guid Bank = Guid.Parse("00000000-0000-0000-0000-000000000001");   // fixed: a random bank account id would make every seal differ and hide which variable moved it

    private static ReconciliationEvidence Evidence(bool voided = false, decimal diff = 0m) => new(S, Bank, 3, A, B, C, [H1],
        [new(Guid.Parse("00000000-0000-0000-0000-000000000002"), Guid.Parse("00000000-0000-0000-0000-000000000003"), 10.5m, voided)], [new CurrencyDifference("SYP", diff, 0m, 0, 0)], []);

    private static ReconciliationReopenWorkflow Wf(Port p) => new(p, p, () => p.Now, true);

    [Fact]
    public void An_empty_principal_is_refused_on_every_step_before_any_read()
    {
        var p = new Port(); var w = Wf(p);
        Assert.Equal("principal_required", w.Request(Guid.Empty, Req, S, Reason).Error);
        Assert.Equal("principal_required", w.Decide(Guid.Empty, Appr, Guid.NewGuid(), true, "n").Error);
        Assert.Equal("principal_required", w.Cancel(Guid.Empty, Req, Guid.NewGuid(), "n").Error);
        Assert.Equal("principal_required", w.Execute(Guid.Empty, Req, Guid.NewGuid()).Error);
        Assert.Empty(p.Rs);
        Assert.Empty(p.Log);
    }

    [Fact]
    public void Execution_needs_the_request_permission_and_an_approval_note_is_mandatory()
    {
        var p = new Port(); var w = Wf(p);
        var r = w.Request(A, Req, S, Reason).Request!;
        Assert.Equal("note_invalid", w.Decide(B, Appr, r.Id, true, "  ").Error);
        Assert.Equal("note_invalid", w.Decide(B, Appr, r.Id, true, new string('x', 501)).Error);
        Assert.Equal(ReopenRequestStatus.Pending, p.Rs[r.Id].Status);   // a refused decision changes nothing
        Assert.True(w.Decide(B, Appr, r.Id, true, "checked").Ok);
        Assert.Equal("permission_denied", w.Execute(B, Appr, r.Id).Error);
        Assert.Equal(0, p.Successors);
    }

    [Fact]
    public void A_rejected_request_can_never_be_executed_and_an_unknown_request_is_not_found()
    {
        var p = new Port(); var w = Wf(p);
        var r = w.Request(A, Req, S, Reason).Request!;
        Assert.True(w.Decide(B, Appr, r.Id, false, "evidence insufficient").Ok);
        Assert.Equal("request_not_approved", w.Execute(A, Req, r.Id).Error);
        Assert.Equal("request_not_found", w.Execute(A, Req, Guid.NewGuid()).Error);
        Assert.Equal("request_not_found", w.Decide(B, Appr, Guid.NewGuid(), true, "n").Error);
        Assert.Equal("request_not_found", w.Cancel(A, Req, Guid.NewGuid(), "n").Error);
        Assert.Equal(0, p.Successors);
    }

    [Fact]
    public void An_approved_request_that_expires_before_execution_is_expired_not_executed()
    {
        var p = new Port(); var w = Wf(p);
        var r = w.Request(A, Req, S, Reason).Request!;
        w.Decide(B, Appr, r.Id, true, "ok");
        p.Now = T0 + ReconciliationReopenWorkflow.Lifetime;   // expiry instant itself is already expired
        Assert.Equal("request_expired", w.Execute(A, Req, r.Id).Error);
        Assert.Equal(ReopenRequestStatus.Expired, p.Rs[r.Id].Status);
        Assert.Equal(0, p.Successors);
        Assert.Contains(p.Log, e => e.Event == "reopen_expired");
    }

    [Fact]
    public void A_lost_compare_and_set_at_execution_is_refused_and_leaves_the_request_approved_for_a_single_retry()
    {
        var p = new Port(); var w = Wf(p);
        var r = w.Request(A, Req, S, Reason).Request!;
        w.Decide(B, Appr, r.Id, true, "ok");
        p.FailNextExecute = true;
        Assert.Equal("request_not_approved", w.Execute(A, Req, r.Id).Error);
        Assert.Equal(0, p.Successors);   // FIN-14: a lost race creates NO orphan successor
        Assert.Equal(ReopenRequestStatus.Approved, p.Rs[r.Id].Status);
        Assert.DoesNotContain(p.Log, e => e.Event == "reopen_executed");   // no success audit for a lost race
        Assert.True(w.Execute(A, Req, r.Id).Ok);
        Assert.Equal(1, p.Successors);
        Assert.Equal("request_not_approved", w.Execute(A, Req, r.Id).Error);
        Assert.Equal(1, p.Successors);   // the second execution creates nothing
    }

    [Fact]
    public void Execution_never_alters_the_closed_evidence_or_its_stored_seal_and_binds_the_successor()
    {
        var p = new Port(); var w = Wf(p);
        var evidenceBefore = p.Ev; var sealBefore = p.Seal;
        var r = w.Request(A, Req, S, Reason).Request!;
        Assert.Equal(sealBefore, r.SealHash);
        w.Decide(B, Appr, r.Id, true, "ok");
        var done = w.Execute(A, Req, r.Id).Request!;
        Assert.Same(evidenceBefore, p.Ev);
        Assert.Equal(sealBefore, p.Seal);
        Assert.Equal(sealBefore, ReconciliationEvidenceSeal.Compute(p.Ev));
        Assert.NotNull(done.SuccessorSessionId);
        Assert.Equal(1, p.Successors);
    }

    [Fact]
    public void The_seal_is_sensitive_to_a_voided_match_and_to_a_currency_difference_and_stable_for_equal_evidence()
    {
        var baseline = ReconciliationEvidenceSeal.Compute(Evidence());
        Assert.Equal(baseline, ReconciliationEvidenceSeal.Compute(Evidence()));   // control: identical inputs give the identical seal, so any change below is caused by the one variable changed
        var voidedOnly = ReconciliationEvidenceSeal.Compute(Evidence(voided: true));
        var diffOnly = ReconciliationEvidenceSeal.Compute(Evidence(diff: 0.01m));
        Assert.NotEqual(baseline, voidedOnly);   // Voided alone (difference unchanged)
        Assert.NotEqual(baseline, diffOnly);     // currency difference alone (Voided unchanged)
        Assert.NotEqual(voidedOnly, diffOnly);   // the two variables are distinguishable from each other
        Assert.NotEqual(diffOnly, ReconciliationEvidenceSeal.Compute(Evidence(diff: 0.02m)));   // the difference value, not merely its presence, is sealed
        var e = Evidence();
        Assert.Equal(ReconciliationEvidenceSeal.Compute(e), ReconciliationEvidenceSeal.Compute(e with { SourceFileHashes = [H1.ToUpperInvariant()] }));   // hash text case is normalised
        Assert.Matches("^[0-9a-f]{64}$", baseline);
    }
}
