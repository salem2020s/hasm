using Hasm.Infrastructure.BankReconciliation;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>D-648 (PROPOSED-INERT): in-memory port only; no PostgreSQL, no route, no DI.</summary>
public class ReconciliationReopenWorkflowTests
{
    private static readonly Guid S = Guid.NewGuid(), A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();
    private static readonly ISet<string> Req = new HashSet<string> { ReconciliationReopenPermissions.RequestReopen };
    private static readonly ISet<string> Appr = new HashSet<string> { ReconciliationReopenPermissions.ApproveReopen };
    private const string Reason = "bank statement line matched to the wrong cheque";

    private sealed class Port : IReconciliationReopenPort, IReconciliationFiscalPeriodProbe
    {
        public ReconciliationEvidence? Ev = Evidence(); public string? Seal; public bool Final; public bool Live;
        public Dictionary<Guid, ReopenRequest> Rs = new(); public List<ReconciliationAuditEntry> Log = new(); public int Successors;
        public Port() { Seal = ReconciliationEvidenceSeal.Compute(Ev!); }
        public ReconciliationEvidence? GetClosedEvidence(Guid id) => Ev;
        public string? GetStoredSeal(Guid id) => Seal;
        public ReopenRequest? Get(Guid id) => Rs.GetValueOrDefault(id);
        public bool HasLiveRequest(Guid id) => Rs.Values.Any(r => r.SessionId == id && r.Status is ReopenRequestStatus.Pending or ReopenRequestStatus.Approved);
        public void Save(ReopenRequest r) => Rs[r.Id] = r;
        public Guid CreateSuccessorSession(Guid id) { Successors++; return Guid.NewGuid(); }
        public void Append(ReconciliationAuditEntry e) => Log.Add(e);
        public bool TouchesFinalClosedPeriod(Guid id) => Final;
    }

    private static ReconciliationEvidence Evidence(decimal amount = 10.5m) => new(S, Guid.NewGuid(), 3, A, B, C, ["h2", "h1"],
        [new(Guid.Parse("00000000-0000-0000-0000-000000000002"), Guid.Parse("00000000-0000-0000-0000-000000000003"), amount, false)], [new CurrencyDifference("SYP", 0m, 0m, 0, 0)], []);

    private static DateTimeOffset Now = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
    private static ReconciliationReopenWorkflow Wf(Port p, bool gate = true) => new(p, p, () => Now, gate);

    [Fact] public void Seal_is_deterministic_and_order_independent()
    {
        var e = Evidence();
        Assert.Equal(ReconciliationEvidenceSeal.Compute(e), ReconciliationEvidenceSeal.Compute(e with { SourceFileHashes = ["h1", "h2"] }));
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

    [Fact] public void Default_gate_is_off() => Assert.Equal("reopen_not_enabled", new ReconciliationReopenWorkflow(new Port(), new Port(), () => Now).Request(A, Req, S, Reason).Error);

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
        Now = Now.AddHours(73);
        try { Assert.Equal("request_expired", w.Decide(B, Appr, r2.Id, true, "late").Error); Assert.Equal(ReopenRequestStatus.Expired, p.Rs[r2.Id].Status); }
        finally { Now = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero); }
    }

    [Fact] public void Seal_change_between_approval_and_execution_is_refused()
    {
        var p = new Port(); var w = Wf(p); var r = w.Request(A, Req, S, Reason).Request!; w.Decide(B, Appr, r.Id, true, "ok");
        p.Ev = Evidence(99m);
        Assert.Equal("evidence_seal_mismatch", w.Execute(A, Req, r.Id).Error);
        Assert.Equal(0, p.Successors);
    }

    [Fact] public void Permissions_are_not_in_the_catalogue_or_any_preset()
    {
        var cat = Hasm.Infrastructure.Access.PermissionCatalog.Default.All.Select(x => x.Code).ToHashSet();
        Assert.DoesNotContain(ReconciliationReopenPermissions.RequestReopen, cat);
        Assert.DoesNotContain(ReconciliationReopenPermissions.ApproveReopen, cat);
    }
}
