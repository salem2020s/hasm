using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Security;

namespace Hasm.Infrastructure.Tests;

/// <summary>T-IDN-004 (D-656): the approval gates of key retirement and restore execution: ordering, payload binding, fail-closed activation. The framework's own rules (expiry, replay, independent approver) are covered by the PostgreSQL tests of the framework.</summary>
public sealed class KeyRetireAndRestoreApprovalTests
{
    private sealed class FakePort(string? answer = null) : IApprovalClaimPort
    {
        public List<(ApprovalOperation Op, ApprovalPayload Payload)> Calls { get; } = [];
        public Task<string?> ClaimAsync(ApprovalOperation operation, ApprovalPayload payload, CancellationToken ct) { Calls.Add((operation, payload)); return Task.FromResult(answer); }
    }

    private static readonly string[] Roots = ["/b/one", "/b/two"];
    private static readonly DateTimeOffset At = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private static readonly TimeProvider Clock = new FixedClock(At.AddMinutes(1));
    private static KeyRetirementReport Report(bool complete = true, bool attested = true, bool k1Retirable = true, bool k1Present = true, IReadOnlyList<string>? roots = null) =>
        new([new KeyRetirementEntry("k1", k1Present, k1Retirable, []), new KeyRetirementEntry("k2", true, false, ["active_key"])], complete ? [] : ["x"], complete, EncryptionKeyRetirement.ScopeLimits, roots ?? Roots, attested, At);
    private static string D(char c) => new(c, 64);
    private static ApprovalPayload Restore(string? ack = null, int level = 7) =>
        RestoreExecuteApprovalPayload.For(Guid.Parse("11111111-1111-1111-1111-111111111111"), "20261215T090000Z-0a1b2c3d", D('a'), "co_copy1", level, 10, D('b'), "verified", 12, D('c'), ack ?? D('d'));

    [Fact]
    public async Task Service_claim_port_refuses_an_empty_executor_before_opening_any_connection()
    {
        // IDN-004 L-6: an unusable connection string and null collaborators would throw if the check ran after OpenAsync or used the framework.
        var port = new ApprovalServiceClaimPort(null!, null!, "Host=invalid.invalid;Timeout=1", Guid.NewGuid(), "exec", Guid.Empty);
        var code = await port.ClaimAsync(ApprovalOperation.RestoreExecute, Restore(), CancellationToken.None);
        Assert.Equal("executor_required", code);
    }

    [Fact]
    public void Both_operations_are_not_wired_in_production_so_the_default_gates_refuse_before_any_claim()
    {
        Assert.False(ApprovalOperationPolicy.For(ApprovalOperation.EncryptionKeyRetire).Wired);
        Assert.False(ApprovalOperationPolicy.For(ApprovalOperation.RestoreExecute).Wired);
        Assert.False(Hasm.Infrastructure.Backup.RestoreSafeguards.CutoverAvailable);
        var port = new FakePort();
        Assert.Equal("operation_not_wired", new KeyRetirementApprovalGate(port, Clock).AuthorizeAsync(Report(), "k1", Roots).Result.Code);
        Assert.Equal("restore_cutover_unavailable", new RestoreExecuteApprovalGate(port).AuthorizeAsync(Restore()).Result.Code);
        Assert.Empty(port.Calls);
    }

    [Fact]
    public async Task Key_retirement_refuses_without_consuming_anything_unless_the_fresh_report_calls_the_key_retirable()
    {
        foreach (var (report, expected) in new[]
        {
            (Report(complete: false), "report_incomplete"), (Report(attested: false), "report_incomplete"), (Report(k1Retirable: false), "key_not_retirable"),
            (Report(k1Present: false), "key_not_retirable"), (Report(roots: ["/b/one"]), "report_roots_mismatch"),
        })
        {
            var port = new FakePort();
            Assert.Equal(expected, (await new KeyRetirementApprovalGate(port, Clock, () => true).AuthorizeAsync(report, "k1", Roots)).Code);
            Assert.Empty(port.Calls);
        }
        var p2 = new FakePort();
        Assert.Equal("key_not_retirable", (await new KeyRetirementApprovalGate(p2, Clock, () => true).AuthorizeAsync(Report(), "k9", Roots)).Code);   // a key the report does not list
        Assert.Equal("key_id_invalid", (await new KeyRetirementApprovalGate(p2, Clock, () => true).AuthorizeAsync(Report(), "bad id\"", Roots)).Code);
        Assert.Empty(p2.Calls);
    }

    [Fact]
    public async Task Key_retirement_claims_exactly_once_with_a_payload_bound_to_the_key_and_the_roots_and_passes_the_framework_refusal_through()
    {
        var ok = new FakePort();
        Assert.True((await new KeyRetirementApprovalGate(ok, Clock, () => true).AuthorizeAsync(Report(), "k1", ["/b/two", "/b/one"])).Allowed);
        var call = Assert.Single(ok.Calls);
        Assert.Equal(ApprovalOperation.EncryptionKeyRetire, call.Op);
        Assert.Equal(KeyRetireApprovalPayload.For("k1", Roots).Hash, call.Payload.Hash);            // root order does not matter
        Assert.NotEqual(KeyRetireApprovalPayload.For("k2", Roots).Hash, call.Payload.Hash);          // another key: another approval
        Assert.NotEqual(KeyRetireApprovalPayload.For("k1", ["/b/one"]).Hash, call.Payload.Hash);     // other roots: another approval
        Assert.DoesNotContain("/b/", call.Payload.Json);                                             // digest only, no path

        foreach (var code in new[] { "already_executed", "expired", "executor_is_approver", "payload_mismatch", "not_approved" })
            Assert.Equal(code, (await new KeyRetirementApprovalGate(new FakePort(code), Clock, () => true).AuthorizeAsync(Report(), "k1", Roots)).Code);
    }

    [Fact]
    public async Task Restore_execute_checks_the_code_gate_first_then_the_wiring_then_claims_the_rebuilt_payload()
    {
        var port = new FakePort();
        Assert.Equal("restore_cutover_unavailable", (await new RestoreExecuteApprovalGate(port, () => false, () => true).AuthorizeAsync(Restore())).Code);
        Assert.Equal("operation_not_wired", (await new RestoreExecuteApprovalGate(port, () => true, () => false).AuthorizeAsync(Restore())).Code);
        Assert.Empty(port.Calls);
        Assert.True((await new RestoreExecuteApprovalGate(port, () => true, () => true).AuthorizeAsync(Restore())).Allowed);
        Assert.Equal(ApprovalOperation.RestoreExecute, Assert.Single(port.Calls).Op);
        Assert.Equal("already_executed", (await new RestoreExecuteApprovalGate(new FakePort("already_executed"), () => true, () => true).AuthorizeAsync(Restore())).Code);
        Assert.True(RestoreExecuteApprovalGate.ApprovalIsSingleUseEvenOnReversal);
    }

    [Fact]
    public void Restore_payload_binds_every_fact_and_rejects_malformed_input()
    {
        var baseline = Restore().Hash;
        Assert.Equal(baseline, Restore().Hash);
        Assert.NotEqual(baseline, Restore(ack: D('e')).Hash);
        Assert.NotEqual(baseline, Restore(level: 8).Hash);
        Assert.Throws<ArgumentException>(() => RestoreExecuteApprovalPayload.For(Guid.Empty, "20261215T090000Z-0a1b2c3d", D('a'), "c", 1, 1, D('b'), "v", 1, D('c'), D('d')));
        Assert.Throws<ArgumentException>(() => RestoreExecuteApprovalPayload.For(Guid.NewGuid(), "not-a-run", D('a'), "c", 1, 1, D('b'), "v", 1, D('c'), D('d')));
        Assert.Throws<ArgumentException>(() => RestoreExecuteApprovalPayload.For(Guid.NewGuid(), "20261215T090000Z-0a1b2c3d", D('A'), "c", 1, 1, D('b'), "v", 1, D('c'), D('d')));
        Assert.Throws<ArgumentException>(() => RestoreExecuteApprovalPayload.For(Guid.NewGuid(), "20261215T090000Z-0a1b2c3d", D('a'), "c\"x", 1, 1, D('b'), "v", 1, D('c'), D('d')));
        Assert.Throws<ArgumentException>(() => KeyRetireApprovalPayload.For("bad id\"", Roots));
        Assert.Throws<ArgumentException>(() => KeyRetireApprovalPayload.For("k1", []));
    }

    [Fact]
    public async Task A_refusing_port_fails_closed()
    {
        Assert.Equal("operator_proof_missing", await new RefusingApprovalClaimPort("operator_proof_missing").ClaimAsync(ApprovalOperation.RestoreExecute, Restore(), default));
    }

    [Fact]
    public async Task A_stale_or_future_report_is_refused_and_a_whitespace_root_is_a_refusal_not_an_exception()
    {
        var port = new FakePort();
        TimeProvider At_(TimeSpan d) => new FixedClock(At + d);
        Assert.Equal("report_stale", (await new KeyRetirementApprovalGate(port, At_(KeyRetirementApprovalGate.MaxReportAge + TimeSpan.FromSeconds(1)), () => true).AuthorizeAsync(Report(), "k1", Roots)).Code);
        Assert.Equal("report_stale", (await new KeyRetirementApprovalGate(port, At_(TimeSpan.FromMinutes(-5)), () => true).AuthorizeAsync(Report(), "k1", Roots)).Code);
        Assert.True((await new KeyRetirementApprovalGate(port, At_(KeyRetirementApprovalGate.MaxReportAge), () => true).AuthorizeAsync(Report(), "k1", Roots)).Allowed);
        var p2 = new FakePort();
        Assert.Equal("backup_root_invalid", (await new KeyRetirementApprovalGate(p2, Clock, () => true).AuthorizeAsync(Report(roots: [" "]), "k1", [" "])).Code);
        Assert.Empty(p2.Calls);
    }

    [Fact]
    public void Roots_with_separator_characters_cannot_collide_and_every_restore_fact_changes_the_hash()
    {
        Assert.NotEqual(KeyRetireApprovalPayload.RootsDigest(["/a\n/b"]), KeyRetireApprovalPayload.RootsDigest(["/a", "/b"]));
        Assert.NotEqual(KeyRetireApprovalPayload.RootsDigest(["/a;/b"]), KeyRetireApprovalPayload.RootsDigest(["/a", "/b"]));
        var c = Guid.Parse("11111111-1111-1111-1111-111111111111");
        const string run = "20261215T090000Z-0a1b2c3d";
        ApprovalPayload P(Guid? co = null, string? r = null, string? m = null, string? tag = null, int lvl = 7, long rs = 10, string? rh = null, string? v = null, long ls = 12, string? lh = null, string? ack = null) =>
            RestoreExecuteApprovalPayload.For(co ?? c, r ?? run, m ?? D('a'), tag ?? "co_copy1", lvl, rs, rh ?? D('b'), v ?? "verified", ls, lh ?? D('c'), ack ?? D('d'));
        var baseline = P().Hash;
        var variants = new[] { P(co: Guid.Parse("22222222-2222-2222-2222-222222222222")), P(r: "20261215T090000Z-0a1b2c3e"), P(m: D('e')), P(tag: "co_copy2"), P(lvl: 8), P(rs: 11), P(rh: D('e')), P(v: "failed"), P(ls: 13), P(lh: D('e')), P(ack: D('e')) };
        foreach (var x in variants) Assert.NotEqual(baseline, x.Hash);
        Assert.Equal(variants.Length, variants.Select(x => Convert.ToHexString(x.Hash)).Distinct().Count());
    }
}
