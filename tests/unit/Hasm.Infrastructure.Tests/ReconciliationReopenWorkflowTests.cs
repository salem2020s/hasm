using Hasm.Infrastructure.BankReconciliation;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>D-648 (PROPOSED-INERT): in-memory port only; no PostgreSQL, no route, no DI.</summary>
public class ReconciliationReopenWorkflowTests
{
    private static readonly Guid S = Guid.NewGuid(), A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();
    private static readonly ISet<string> Req = new HashSet<string> { ReconciliationReopenPermissions.RequestReopen };
    private static readonly ISet<string> Appr = new HashSet<string> { ReconciliationReopenPermissions.ApproveReopen };
    private static readonly string H1 = new('a', 64), H2 = new('b', 64);
    private const string Reason = "bank statement line matched to the wrong cheque";

    private sealed class Port : IReconciliationReopenPort, IReconciliationFiscalPeriodProbe
    {
        public DateTimeOffset Now = T0; public ReconciliationEvidence? Ev = Evidence(); public string? Seal; public bool Final; public bool Live;
        public Dictionary<Guid, ReopenRequest> Rs = new(); public List<ReconciliationAuditEntry> Log = new(); public int Successors;
        public Port() { Seal = ReconciliationEvidenceSeal.Compute(Ev!); }
        public ReconciliationEvidence? GetClosedEvidence(Guid id) => Ev;
        public string? GetStoredSeal(Guid id) => Seal;
        public ReopenRequest? Get(Guid id) => Rs.GetValueOrDefault(id);
        public bool HasExecutedRequest(Guid id) => Rs.Values.Any(r => r.SessionId == id && r.Status == ReopenRequestStatus.Executed);
        public bool HasLiveRequest(Guid id, DateTimeOffset now) => Rs.Values.Any(r => r.SessionId == id && r.Status is ReopenRequestStatus.Pending or ReopenRequestStatus.Approved && r.ExpiresAtUtc > now);
        public void ExpireStale(Guid id, DateTimeOffset now) { foreach (var r in Rs.Values.Where(r => r.SessionId == id && r.Status is ReopenRequestStatus.Pending or ReopenRequestStatus.Approved && r.ExpiresAtUtc <= now).ToList()) Rs[r.Id] = r with { Status = ReopenRequestStatus.Expired }; }
        public bool TryInsert(ReopenRequest r) { if (HasLiveRequest(r.SessionId, DateTimeOffset.MinValue)) return false; Rs[r.Id] = r; return true; }
        public bool TryTransition(Guid id, ReopenRequestStatus expected, ReopenRequest u) { if (!Rs.TryGetValue(id, out var c) || c.Status != expected) return false; Rs[id] = u; return true; }
        public bool FailNextExecute;
        public Guid? TryExecute(Guid requestId, Guid sessionId)
        {
            if (FailNextExecute) { FailNextExecute = false; return null; }
            if (!Rs.TryGetValue(requestId, out var c) || c.Status != ReopenRequestStatus.Approved) return null;
            if (HasExecutedRequest(sessionId)) return null;   // port contract (review L-3): per SESSION, a closed session is superseded once
            Successors++; var s = Guid.NewGuid(); Rs[requestId] = c with { Status = ReopenRequestStatus.Executed, SuccessorSessionId = s }; return s;
        }
        public void Append(ReconciliationAuditEntry e) => Log.Add(e);
        public bool TouchesFinalClosedPeriod(Guid id) => Final;
    }

    private static ReconciliationEvidence Evidence(decimal amount = 10.5m) => new(S, Guid.NewGuid(), 3, A, B, C, [H2, H1],
        [new(Guid.Parse("00000000-0000-0000-0000-000000000002"), Guid.Parse("00000000-0000-0000-0000-000000000003"), amount, false)], [new CurrencyDifference("SYP", 0m, 0m, 0, 0)], []);

    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
    private static ReconciliationReopenWorkflow Wf(Port p, bool gate = true) => new(p, p, () => p.Now, gate);

    [Fact] public void TryExecute_also_refuses_a_session_that_already_has_an_executed_request()
    {
        var p = new Port(); var session = Guid.NewGuid();
        var executed = new ReopenRequest(Guid.NewGuid(), session, "h", Guid.NewGuid(), "r", T0, T0.AddDays(1), ReopenRequestStatus.Executed, SuccessorSessionId: Guid.NewGuid());
        var approved = executed with { Id = Guid.NewGuid(), Status = ReopenRequestStatus.Approved, SuccessorSessionId = null };
        p.Rs[executed.Id] = executed; p.Rs[approved.Id] = approved;
        Assert.Null(p.TryExecute(approved.Id, session));
        Assert.Equal(0, p.Successors);
        Assert.Equal(ReopenRequestStatus.Approved, p.Rs[approved.Id].Status);
    }

    [Fact] public void Seal_is_deterministic_and_order_independent()
    {
        var e = Evidence();
        Assert.Equal(ReconciliationEvidenceSeal.Compute(e), ReconciliationEvidenceSeal.Compute(e with { SourceFileHashes = [H1, H2] }));
        Assert.Equal(64, ReconciliationEvidenceSeal.Compute(e).Length);
    }

    [Fact] public void Seal_changes_when_any_evidence_changes()
    {
        var s = ReconciliationEvidenceSeal.Compute(Evidence());
        Assert.NotEqual(s, ReconciliationEvidenceSeal.Compute(Evidence(10.51m)));
        Assert.NotEqual(s, ReconciliationEvidenceSeal.Compute(Evidence() with { Revision = 4 }));
        Assert.NotEqual(s, ReconciliationEvidenceSeal.Compute(Evidence() with { OpenFlagIds = [Guid.NewGuid()] }));
    }

    [Fact] public void Gate_off_refuses_everything()
    {
        var p = new Port(); var w = Wf(p, false);
        Assert.Equal("reopen_not_enabled", w.Request(A, Req, S, Reason).Error);
        Assert.Equal("reopen_not_enabled", w.Decide(B, Appr, Guid.NewGuid(), true, "ok").Error);
        Assert.Equal("reopen_not_enabled", w.Execute(A, Req, Guid.NewGuid()).Error);
        Assert.Empty(p.Rs);
    }

    [Fact] public void Default_gate_is_off() => Assert.Equal("reopen_not_enabled", new ReconciliationReopenWorkflow(new Port(), new Port(), () => T0).Request(A, Req, S, Reason).Error);

    [Fact] public void Request_needs_permission_reason_and_closed_session()
    {
        var p = new Port(); var w = Wf(p);
        Assert.Equal("permission_denied", w.Request(A, Appr, S, Reason).Error);
        Assert.Equal("reason_invalid", w.Request(A, Req, S, "short").Error);
        Assert.Equal("reason_invalid", w.Request(A, Req, S, new string('x', 501)).Error);
        p.Ev = null; Assert.Equal("session_not_closed", w.Request(A, Req, S, Reason).Error);
    }

    [Fact] public void Tampered_evidence_is_refused_and_audited()
    {
        var p = new Port(); p.Seal = "00"; var w = Wf(p);
        Assert.Equal("evidence_seal_mismatch", w.Request(A, Req, S, Reason).Error);
        Assert.Contains(p.Log, e => e.Event == "reopen_integrity_refused");
    }

    [Fact] public void Final_closed_period_blocks_request_and_execution()
    {
        var p = new Port { Final = true }; var w = Wf(p);
        Assert.Equal("period_final_closed", w.Request(A, Req, S, Reason).Error);
        p.Final = false; var r = w.Request(A, Req, S, Reason).Request!; w.Decide(B, Appr, r.Id, true, "approved");
        p.Final = true;
        Assert.Equal("period_final_closed", w.Execute(A, Req, r.Id).Error);
        Assert.Equal(0, p.Successors);
    }

    [Fact] public void Self_approval_is_refused_and_second_live_request_too()
    {
        var p = new Port(); var w = Wf(p); var r = w.Request(A, Req, S, Reason).Request!;
        Assert.Equal("reopen_already_requested", w.Request(C, Req, S, Reason).Error);
        Assert.Equal("approver_not_independent", w.Decide(A, Appr, r.Id, true, "me").Error);
        Assert.Equal("permission_denied", w.Decide(B, Req, r.Id, true, "x").Error);
    }

    [Fact] public void Happy_path_creates_successor_and_full_audit_trail()
    {
        var p = new Port(); var w = Wf(p); var r = w.Request(A, Req, S, Reason).Request!;
        Assert.Equal("request_not_approved", w.Execute(A, Req, r.Id).Error);
        Assert.True(w.Decide(B, Appr, r.Id, true, "reviewed the bank advice").Ok);
        var done = w.Execute(A, Req, r.Id);
        Assert.True(done.Ok); Assert.Equal(ReopenRequestStatus.Executed, done.Request!.Status); Assert.Equal(1, p.Successors);
        Assert.Equal(["reopen_requested", "reopen_approved", "reopen_executed"], p.Log.Select(e => e.Event).ToArray());
        Assert.Equal("request_not_approved", w.Execute(A, Req, r.Id).Error);   // not replayable
    }

    [Fact] public void Rejection_is_terminal_and_expiry_is_enforced()
    {
        var p = new Port(); var w = Wf(p); var r = w.Request(A, Req, S, Reason).Request!;
        Assert.True(w.Decide(B, Appr, r.Id, false, "no").Ok);
        Assert.Equal("request_not_pending", w.Decide(B, Appr, r.Id, true, "again").Error);
        var r2 = w.Request(A, Req, S, Reason).Request!;
        p.Now = T0.AddHours(73);
        Assert.Equal("request_expired", w.Decide(B, Appr, r2.Id, true, "late").Error); Assert.Equal(ReopenRequestStatus.Expired, p.Rs[r2.Id].Status);
    }

    [Fact] public void Seal_change_between_approval_and_execution_is_refused()
    {
        var p = new Port(); var w = Wf(p); var r = w.Request(A, Req, S, Reason).Request!; w.Decide(B, Appr, r.Id, true, "ok");
        p.Ev = Evidence(99m);
        Assert.Equal("evidence_seal_mismatch", w.Execute(A, Req, r.Id).Error);
        Assert.Equal(0, p.Successors);
    }

    [Fact] public void Expired_pending_request_does_not_block_a_new_one()
    {
        var p = new Port(); var w = Wf(p); var r = w.Request(A, Req, S, Reason).Request!;
        p.Now = T0.AddHours(73);
        var r2 = w.Request(A, Req, S, Reason);
        Assert.True(r2.Ok); Assert.Equal(ReopenRequestStatus.Expired, p.Rs[r.Id].Status);
    }

    [Fact] public void Cancel_ends_a_live_request_and_is_terminal()
    {
        var p = new Port(); var w = Wf(p); var r = w.Request(A, Req, S, Reason).Request!;
        Assert.Equal("permission_denied", w.Cancel(A, Appr, r.Id, "n").Error);
        Assert.Equal("note_invalid", w.Cancel(A, Req, r.Id, " ").Error);
        Assert.True(w.Cancel(A, Req, r.Id, "wrong session").Ok);
        Assert.Equal("request_not_cancellable", w.Cancel(A, Req, r.Id, "again").Error);
        Assert.Equal("request_not_pending", w.Decide(B, Appr, r.Id, true, "x").Error);
        Assert.Contains(p.Log, e => e.Event == "reopen_cancelled");
        Assert.True(w.Request(A, Req, S, Reason).Ok);   // a new request is possible again
    }

    [Fact] public void Approved_request_can_be_cancelled_and_then_not_executed()
    {
        var p = new Port(); var w = Wf(p); var r = w.Request(A, Req, S, Reason).Request!; w.Decide(B, Appr, r.Id, true, "ok");
        Assert.True(w.Cancel(A, Req, r.Id, "no longer needed").Ok);
        Assert.Equal("request_not_approved", w.Execute(A, Req, r.Id).Error);
    }

    [Fact] public void Lost_race_on_status_is_refused()
    {
        var p = new Port(); var w = Wf(p); var r = w.Request(A, Req, S, Reason).Request!;
        p.Rs[r.Id] = r with { Status = ReopenRequestStatus.Cancelled };   // another actor changed it after our read is simulated by the stale TryTransition path
        Assert.Equal("request_not_pending", w.Decide(B, Appr, r.Id, true, "x").Error);
    }

    [Fact] public void Seal_is_sensitive_to_user_ids_and_source_hashes()
    {
        var s = ReconciliationEvidenceSeal.Compute(Evidence());
        Assert.NotEqual(s, ReconciliationEvidenceSeal.Compute(Evidence() with { OpenedBy = Guid.NewGuid() }));
        Assert.NotEqual(s, ReconciliationEvidenceSeal.Compute(Evidence() with { ReviewedBy = Guid.NewGuid() }));
        Assert.NotEqual(s, ReconciliationEvidenceSeal.Compute(Evidence() with { ClosedBy = Guid.NewGuid() }));
        Assert.NotEqual(s, ReconciliationEvidenceSeal.Compute(Evidence() with { SourceFileHashes = [H1, new string('c', 64)] }));
    }

    [Fact] public void Seal_rejects_malformed_hashes_and_currencies()
    {
        Assert.Throws<ArgumentException>(() => ReconciliationEvidenceSeal.Compute(Evidence() with { SourceFileHashes = ["h1"] }));
        Assert.Throws<ArgumentException>(() => ReconciliationEvidenceSeal.Compute(Evidence() with { Differences = [new CurrencyDifference("sy", 0, 0, 0, 0)] }));
    }

    [Fact] public void Permissions_are_not_in_the_catalogue_or_any_preset()
    {
        var cat = Hasm.Infrastructure.Access.PermissionCatalog.Default.All.Select(x => x.Code).ToHashSet();
        Assert.DoesNotContain(ReconciliationReopenPermissions.RequestReopen, cat);
        Assert.DoesNotContain(ReconciliationReopenPermissions.ApproveReopen, cat);
    }

    [Fact] public void Fin14_superseded_session_cannot_be_reopened_a_second_time_and_creates_no_second_successor()
    {
        var p = new Port(); var w = Wf(p);
        var r = w.Request(A, Req, S, Reason).Request!;
        Assert.True(w.Decide(B, Appr, r.Id, true, "ok").Ok);
        Assert.True(w.Execute(A, Req, r.Id).Ok);
        var again = w.Request(A, Req, S, Reason);
        Assert.False(again.Ok); Assert.Equal("session_superseded", again.Error);
        Assert.Equal(1, p.Successors);
        Assert.Single(p.Rs);                                             // nothing inserted by the refused request
        Assert.Contains(p.Log, e => e.Event == "reopen_refused" && e.Detail == "session_superseded");
    }

    [Fact] public void Fin14_a_rejected_or_cancelled_request_does_not_supersede_the_session()
    {
        var p = new Port(); var w = Wf(p);
        var r = w.Request(A, Req, S, Reason).Request!;
        Assert.True(w.Decide(B, Appr, r.Id, false, "no").Ok);
        var c = w.Request(A, Req, S, Reason);                            // a later request is still allowed
        Assert.True(c.Ok);                                               // it is live: cancel it, then a further request is still allowed
        Assert.True(w.Cancel(A, Req, c.Request!.Id, "withdrawn").Ok);
        Assert.True(w.Request(A, Req, S, Reason).Ok);
    }

    [Fact] public void Fin14_execute_refuses_a_session_that_another_request_already_superseded_and_creates_nothing()
    {
        var p = new Port(); var w = Wf(p);
        var r = w.Request(A, Req, S, Reason).Request!;
        Assert.True(w.Decide(B, Appr, r.Id, true, "ok").Ok);
        // defence in depth: a second APPROVED request of the same session (impossible through Request, forced here) next to an Executed one
        var other = new ReopenRequest(Guid.NewGuid(), S, r.SealHash, A, Reason, T0, T0.AddHours(72), ReopenRequestStatus.Executed, B, "x", Guid.NewGuid());
        p.Rs[other.Id] = other;
        var res = w.Execute(A, Req, r.Id);
        Assert.False(res.Ok); Assert.Equal("session_superseded", res.Error);
        Assert.Equal(0, p.Successors);
        Assert.Equal(ReopenRequestStatus.Approved, p.Rs[r.Id].Status);
        Assert.Contains(p.Log, e => e.Event == "reopen_refused" && e.Detail == "session_superseded");
    }

    [Fact] public void Fin14_a_lost_race_at_execution_creates_no_orphan_successor_and_a_retry_creates_exactly_one()
    {
        var p = new Port(); var w = Wf(p);
        var r = w.Request(A, Req, S, Reason).Request!;
        Assert.True(w.Decide(B, Appr, r.Id, true, "ok").Ok);
        p.FailNextExecute = true;
        Assert.Equal("request_not_approved", w.Execute(A, Req, r.Id).Error);
        Assert.Equal(0, p.Successors);
        Assert.True(w.Execute(A, Req, r.Id).Ok);
        Assert.Equal(1, p.Successors);
        Assert.DoesNotContain(p.Log.Where(e => e.Event == "reopen_executed").Skip(1), _ => true);
    }
}
