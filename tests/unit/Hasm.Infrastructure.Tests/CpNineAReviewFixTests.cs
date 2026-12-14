using Microsoft.Extensions.Configuration;
using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Backup.Cutover;

namespace Hasm.Infrastructure.Tests;

/// <summary>Fixes of the independent review of CP-9a: L-FG3 in the audit reader (M1), the tombstone allow-list (M2), anchored patterns (L1), ambiguous inputs and exceptions in the inert cutover code (L5), mountinfo edge cases (L7).</summary>
public sealed class CpNineAReviewFixTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "hasm-cp9a-" + Guid.NewGuid().ToString("N"));
    public CpNineAReviewFixTests() => Directory.CreateDirectory(root);
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private const string Run = "20260303T020000Z-0a0b0c0d";
    private static readonly string Hash = new('a', 64);
    private static readonly DateTimeOffset At = new(2026, 3, 3, 2, 0, 0, TimeSpan.Zero);

    private static ReplicaAuditState State(params (short Type, string Detail)[] rows) =>
        ReplicaAuditReader.Build(rows.Select(r => (r.Type, r.Detail, At)));

    private static string Started(string dest = "nas") => $"backup deletion started operator=os:x run={Run} status={Hash} reasons=none destination={dest}";
    private static string NotStarted(string dest = "nas", string? hash = null) => $"backup deletion refused operator=os:x run={Run} reason=deletion_not_started status={hash ?? Hash} destination={dest}";
    private static string Deleted(string dest = "nas") => $"backup deleted operator=os:x run={Run} status={Hash} files=1 bytes=1 tombstone=yes resumed=no destination={dest}";

    // ---- M1: the reader consumes the closure ----
    [Fact]
    public void An_orphan_2015_closed_by_2017_is_neither_open_nor_started_nor_a_completed_pair()
    {
        var open = State((BackupAuditEvents.DeletionStarted, Started()));
        Assert.True(open.HasStart("nas", Run, Hash));
        Assert.NotNull(open.OpenStartSeq("nas", Run, Hash));
        var closed = State((BackupAuditEvents.DeletionStarted, Started()), (BackupAuditEvents.DeletionRefused, NotStarted()));
        Assert.False(closed.HasStart("nas", Run, Hash));
        Assert.Null(closed.OpenStartSeq("nas", Run, Hash));
        Assert.Null(closed.CompletedPairSeq("nas", Run, Hash));
    }

    [Fact]
    public void Only_a_2017_for_the_same_status_and_destination_closes_and_a_later_genuine_deletion_still_pairs()
    {
        Assert.NotNull(State((BackupAuditEvents.DeletionStarted, Started()), (BackupAuditEvents.DeletionRefused, NotStarted(hash: new string('b', 64)))).OpenStartSeq("nas", Run, Hash));
        Assert.NotNull(State((BackupAuditEvents.DeletionStarted, Started()), (BackupAuditEvents.DeletionRefused, NotStarted("other"))).OpenStartSeq("nas", Run, Hash));
        // another refusal reason is not a deletion fact
        Assert.NotNull(State((BackupAuditEvents.DeletionStarted, Started()), (BackupAuditEvents.DeletionRefused, $"backup deletion refused operator=os:x run={Run} reason=run_not_clean destination=nas")).OpenStartSeq("nas", Run, Hash));
        var again = State((BackupAuditEvents.DeletionStarted, Started()), (BackupAuditEvents.DeletionRefused, NotStarted()), (BackupAuditEvents.DeletionStarted, Started()), (BackupAuditEvents.Deleted, Deleted()));
        Assert.Equal(3, again.CompletedPairSeq("nas", Run, Hash));
        Assert.True(again.HasStart("nas", Run, Hash));
        // a 2017 without a status token (the generic refusal shape) is ignored
        Assert.NotNull(State((BackupAuditEvents.DeletionStarted, Started()), (BackupAuditEvents.DeletionRefused, $"backup deletion refused operator=os:x run={Run} reason=deletion_not_started destination=nas")).OpenStartSeq("nas", Run, Hash));
    }

    [Fact]
    public void A_2017_with_another_reason_even_with_a_status_token_is_not_a_closure()
    {
        // N1 of the backup delta review: pins the reason=deletion_not_started check of ReplicaAuditReader.Build (a 2017 with another reason and a valid status token must not close the 2015)
        var other = $"backup deletion refused operator=os:x run={Run} reason=run_not_clean status={Hash} destination=nas";
        var s = State((BackupAuditEvents.DeletionStarted, Started()), (BackupAuditEvents.DeletionRefused, other));
        Assert.NotNull(s.OpenStartSeq("nas", Run, Hash));
        Assert.True(s.HasStart("nas", Run, Hash));
    }

    [Fact]
    public void The_not_started_idempotency_pattern_escapes_every_like_wildcard()
    {
        // N2 of the backup delta review (escaping part; the after-the-newest-2015 scoping is deferred to the wiring slice and documented)
        Assert.Equal($"% run={Run} reason=deletion\\_not\\_started status={Hash} destination=nas", RetentionService.NotStartedLikePattern(Run, Hash, "nas"));
        var evil = RetentionService.NotStartedLikePattern(Run, Hash, "a%b_c\\d");
        Assert.EndsWith("destination=a\\%b\\_c\\\\d", evil);
    }

    // ---- M2: the allow-list ----
    [Fact]
    public void The_not_started_marker_and_its_crash_leftover_are_recognised_in_a_tombstone_and_anything_else_is_not()
    {
        var tomb = Path.Combine(root, RetentionInventory.RetentionFolder, RetentionInventory.TombstonesFolder, Run);
        Directory.CreateDirectory(tomb);
        File.WriteAllText(Path.Combine(tomb, RetentionInventory.DeletedMarker), "{}");
        File.WriteAllText(Path.Combine(tomb, RetentionInventory.NotStartedMarker), "{}");
        File.WriteAllText(Path.Combine(tomb, RetentionInventory.NotStartedMarker + ".tmp-" + new string('0', 32)), "{}");
        Assert.Empty(EncryptionKeyRetirementService.UnrecognisedEntries(root));
        File.WriteAllText(Path.Combine(tomb, "not-started.json.tmp-xyz"), "{}");
        File.WriteAllText(Path.Combine(tomb, "other.json"), "{}");
        Assert.Equal(2, EncryptionKeyRetirementService.UnrecognisedEntries(root).Count);
    }

    // ---- L1 ----
    [Fact]
    public void A_trailing_line_break_is_never_part_of_an_id_or_an_operator_token()
    {
        Assert.Null(ClosedBackupCommands.Parse(["backup-destination-attest-revoke", "--destination", "nas\n"], "os:admin"));
        Assert.NotNull(ClosedBackupCommands.Parse(["backup-destination-attest-revoke", "--destination", "nas"], "os:admin"));
        Assert.Contains("operator=unknown", ClosedBackupCommands.Parse(["backup-destination-attest-revoke", "--destination", "nas"], "os:admin\n")!.AuditDetail);
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Hasm:Backup:Destinations:0:Id"] = "nas\n", ["Hasm:Backup:Destinations:0:Path"] = Path.GetTempPath(), ["Hasm:Backup:Destinations:0:Kind"] = "local" }).Build();
        Assert.Equal("destination_config_invalid", Assert.Throws<BackupException>(() => BackupDestinations.FromConfiguration(cfg)).Code);
    }

    // ---- L5 ----
    private static CutoverPayload.Facts F(string runId = "r", string inventory = "1:1") =>
        new(Guid.NewGuid(), "m", runId, "tag", 1, 1, "h", "Verified", 1, "h", inventory, "a");

    [Fact]
    public void A_payload_field_with_a_line_break_is_refused_not_hashed()
    {
        Assert.Null(CutoverPayload.CheckFacts(F()));
        Assert.Equal("payload_field_invalid", CutoverPayload.CheckFacts(F(runId: "r\nx"))!.Code);
        Assert.Equal("payload_field_invalid", CutoverPayload.CheckFacts(F(inventory: "1:1\r"))!.Code);
        Assert.Throws<ArgumentException>(() => CutoverPayload.Hash(F(runId: "r\nx")));
        Assert.Throws<ArgumentException>(() => CutoverPayload.AcknowledgementHash("c", "r\nx", "p"));
    }

    [Fact]
    public void Duplicate_keys_refuse_with_a_code_and_never_throw()
    {
        var s = new NumberSeries("k", 1, new Dictionary<long, bool>());
        Assert.Equal("numbers_issued_after_restore_point", NumberingComparison.Compare([s, s], [s])!.Code);
        var f = new FiscalFact("period", "p", "Open", 1);
        Assert.Equal("fiscal_state_differs", FiscalComparison.Compare([f, f], [f])!.Code);
        var id = Guid.NewGuid();
        var e = new ScopeEntity(ScopeKind.Branch, id, 1, true);
        Assert.Equal("live_epoch_unreadable", ScopedAssignmentRevocation.Plan([], [e, e]).Refusal!.Code);
        var a = new ScopedAssignment(Guid.NewGuid(), ScopeKind.Branch, id, 1, false);
        Assert.Empty(ScopedAssignmentRevocation.Effective([a], [e, e]));                                              // an ambiguous entity is never effective
        Assert.Equal("cost_center_scope_widened", ScopedAssignmentRevocation.CostCenterWidening([a], [e, e], [e])!.Code);
        Assert.NotNull(ScopedAssignmentRevocation.NoRevival([a], [e, e], [e]));                                       // revival cannot be ruled out: refuse
    }

    private sealed class Throwing : ICutoverOperations, ICutoverJournal
    {
        public string? ThrowAt; public List<string> Calls = [];
        Task<string?> T(string n) { Calls.Add(n); if (ThrowAt == n) throw new IOException("boom"); return Task.FromResult<string?>(null); }
        public Task<string?> ClaimApprovalAsync(CancellationToken ct) => T("claim");
        public Task<string?> BlockCompanyAsync(CancellationToken ct) => T("block");
        public Task<string?> VerifyLiveChainAsync(CancellationToken ct) => T("chain");
        public Task<string?> SafetyBackupAsync(CancellationToken ct) => T("backup");
        public Task<string?> QuiescedChecksAsync(CancellationToken ct) => T("checks");
        public Task<string?> RevokeInertAssignmentsAsync(CancellationToken ct) => T("revoke");
        public Task<string?> SwitchAsync(CutoverStep step, CancellationToken ct) => T("switch:" + step);
        public Task<string?> GrantRuntimeAsync(CancellationToken ct) => T("grant");
        public Task<string?> PostChecksAsync(CancellationToken ct) => T("post");
        public Task<string?> StartEpochAsync(CancellationToken ct) => T("epoch");
        public Task ReverseSwitchAsync(IReadOnlyList<CutoverStep> done, CancellationToken ct) { Calls.Add("reverse:" + done.Count); return Task.CompletedTask; }
        public Task UnblockAsync(CancellationToken ct) { Calls.Add("unblock"); return Task.CompletedTask; }
        public Task MarkReadyAsync(CancellationToken ct) => T("ready");
        public Task RecordAsync(CutoverStep step, bool done, CancellationToken ct) { Calls.Add($"journal:{step}:{done}"); return Task.CompletedTask; }
    }

    [Theory]
    [InlineData("chain", 0)]
    [InlineData("switch:DbCopyToLive", 1)]
    [InlineData("post", 5)]
    public async Task An_exception_before_the_epoch_still_reverses_the_done_switch_steps_and_unblocks(string throwAt, int reversed)
    {
        var f = new Throwing { ThrowAt = throwAt };
        await Assert.ThrowsAsync<IOException>(() => CutoverEngine.ExecuteAsync(f, f, CutoverTestSeam.ForTests(), default));
        Assert.Equal("unblock", f.Calls[^1]);
        if (reversed > 0) Assert.Contains($"reverse:{reversed}", f.Calls);
        else Assert.DoesNotContain(f.Calls, c => c.StartsWith("reverse:"));
    }

    [Fact]
    public async Task An_exception_after_the_epoch_is_forward_only_and_reverses_nothing()
    {
        var f = new Throwing { ThrowAt = "ready" };
        await Assert.ThrowsAsync<IOException>(() => CutoverEngine.ExecuteAsync(f, f, CutoverTestSeam.ForTests(), default));
        Assert.DoesNotContain(f.Calls, c => c.StartsWith("reverse:") || c == "unblock");
    }

    // ---- L7 ----
    [Fact]
    public void Mountinfo_edge_cases_fail_closed_or_pick_the_visible_mount()
    {
        var dup = MountInfo.Parse("1 0 0:1 / /m rw - nfs4 s:/x rw,addr=192.0.2.10,addr=192.0.2.11\n");
        Assert.Equal("ambiguous_server_address", OffMachineRule.EvaluateLinux("/m/x", dup, []).Reason);
        // an over-mount (the later line at the same mount point is the visible one)
        var over = MountInfo.Parse("1 0 0:1 / /m rw - nfs4 s:/x rw,addr=192.0.2.10\n2 1 0:2 / /m rw - ext4 /dev/sdb rw\n");
        Assert.Equal("not_a_kernel_network_filesystem", OffMachineRule.EvaluateLinux("/m/x", over, []).Reason);
        var overRemote = MountInfo.Parse("2 1 0:2 / /m rw - ext4 /dev/sdb rw\n1 0 0:1 / /m rw - nfs4 s:/x rw,addr=192.0.2.10\n");
        Assert.True(OffMachineRule.EvaluateLinux("/m/x", overRemote, []).Qualifies);
        // a longer nested local mount beats a remote parent
        var nested = MountInfo.Parse("1 0 0:1 / /m rw - nfs4 s:/x rw,addr=192.0.2.10\n2 1 0:2 / /m/local rw - ext4 /dev/sdb rw\n");
        Assert.False(OffMachineRule.EvaluateLinux("/m/local/x", nested, []).Qualifies);
        // malformed lines are skipped; when the relevant line is malformed no mount is found
        Assert.Empty(MountInfo.Parse("garbage\n1 2 3\n- nfs4\n"));
        Assert.Equal("mount_not_found", OffMachineRule.EvaluateLinux("/m/x", MountInfo.Parse("1 0 0:1 / /m rw nfs4 s:/x addr=192.0.2.10\n"), []).Reason);
        // bracketed and zoned IPv6, mapped IPv4
        var v6 = MountInfo.Parse("1 0 0:1 / /m rw - nfs4 s:/x rw,addr=[2001:db8::1]\n");
        Assert.True(OffMachineRule.EvaluateLinux("/m/x", v6, ["2001:db8::2"]).Qualifies);
        Assert.Equal("server_is_this_machine", OffMachineRule.EvaluateLinux("/m/x", v6, ["[2001:db8::1]"]).Reason);
        var zoned = MountInfo.Parse("1 0 0:1 / /m rw - nfs4 s:/x rw,addr=fe80::1%eth0\n");
        Assert.Equal("server_is_this_machine", OffMachineRule.EvaluateLinux("/m/x", zoned, ["fe80::1"]).Reason);
        var mappedLocal = MountInfo.Parse("1 0 0:1 / /m rw - nfs4 s:/x rw,addr=::ffff:192.0.2.5\n");
        Assert.Equal("server_is_this_machine", OffMachineRule.EvaluateLinux("/m/x", mappedLocal, ["192.0.2.5"]).Reason);
        Assert.Equal("server_is_this_machine", OffMachineRule.EvaluateLinux("/m/x", MountInfo.Parse("1 0 0:1 / /m rw - nfs4 s:/x rw,addr=0.0.0.0\n"), []).Reason);
    }
}
