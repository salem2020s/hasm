using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Hasm.Infrastructure.Audit;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 4.6 S3b/S4 independent-review fixes. H1: the offline export verification applies the protected checkpoint evidence exactly as <see cref="AuditVerifier"/> does (shared
/// <c>AuditVerifier.VerifyCheckpointChain</c>): an authentic checkpoint that contradicts an exported record, a checkpoint with an invalid MAC, a broken or reordered checkpoint chain all FAIL; a missing
/// checkpoint key or unreadable checkpoint lines give INCOMPLETE. L1/L2: the verification output states that exportedAt and the sidecar are not evidence and gives the anchoring procedure. L3: only regular
/// files are read. L5: the export file is owner-only from creation (Unix mode here; the Windows ACL test runs on Windows only).
/// </summary>
public class AuditExportCheckpointEvidenceTests
{
    private static readonly Guid CompanyA = Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a");

    /// <summary>A checkpoint file as read from disk: any list of checkpoints in any order, plus a number of unreadable lines.</summary>
    private sealed class ListCheckpointStore(IReadOnlyList<AuditCheckpoint> checkpoints, int unreadableLines = 0) : ICheckpointStore
    {
        public Task<AuditCheckpoint?> ReadLastAsync(string streamKey, CancellationToken ct = default) => Task.FromResult(checkpoints.Count > 0 ? checkpoints[^1] : null);
        public Task<AuditCheckpoint> AppendAsync(string streamKey, long seq, byte[] hash, long atMicros, AuditKeyHandle key, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<CheckpointRead> ReadAllAsync(string streamKey, CancellationToken ct = default) => Task.FromResult(new CheckpointRead(checkpoints, unreadableLines, true));
        public Task EnsureWritableAsync(string streamKey, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);
    private static string Codes(AuditExportReport r) => string.Join(",", r.Findings.Select(f => f.Code));
    private static async Task<IReadOnlyList<AuditCheckpoint>> All(ICheckpointStore s, AuditStream stream) => (await s.ReadAllAsync(stream.Key)).Checkpoints;

    [Fact]
    public async Task A_key_holder_who_rewrites_the_stream_and_re_anchors_the_new_head_is_caught_by_the_older_checkpoint()
    {
        var original = new TestChain(AuditStream.ForBusiness(CompanyA), 6);
        var store = await original.AnchorAsync(3);                       // the authentic checkpoint taken while the history was intact
        var rewritten = new TestChain(original.Stream, 6);                 // same key (the attacker holds it), different history
        await store.AppendAsync(original.Stream.Key, 6, rewritten.Records[5].Hash, 1, rewritten.Keys.GetActive());   // re-anchors the forged head with a VALID MAC
        var report = await AuditExportCommands.VerifyBytesAsync(Bytes(rewritten.Export()), rewritten.Keys, store);
        Assert.Equal(AuditVerdict.Failed, report.Verdict);
        Assert.Contains(report.Findings, f => f.Code == "checkpoint_mismatch" && f.Seq == 3 && f.Severity == FindingSeverity.Failure);
        Assert.Equal(6, await AuditExportCommands.RunVerifyAsync(new(WriteTemp(rewritten.Export(), out var t), null), rewritten.Keys, store, new StringWriter(), new StringWriter()));
        t.Dispose();
        // the untouched history against the same store: the checkpoint at 3 agrees, but the authentic checkpoint at 6 contradicts its head
        Assert.Equal(AuditVerdict.Failed, (await AuditExportCommands.VerifyBytesAsync(Bytes(original.Export()), original.Keys, store)).Verdict);
        // control: the honest store verifies the honest export
        Assert.Equal(AuditVerdict.Verified, (await AuditExportCommands.VerifyBytesAsync(Bytes(original.Export()), original.Keys, await original.AnchorAsync(3, 6))).Verdict);
    }

    [Fact]
    public async Task A_rewritten_history_is_caught_by_every_contradicting_checkpoint()
    {
        var original = new TestChain(AuditStream.ForBusiness(CompanyA), 6);
        var rewritten = new TestChain(original.Stream, 6);
        var store = await original.AnchorAsync(2, 4);
        await store.AppendAsync(original.Stream.Key, 6, rewritten.Records[5].Hash, 1, rewritten.Keys.GetActive());
        // a full rewritten export contradicts the checkpoints at 2 and 4
        var r = await AuditExportCommands.VerifyBytesAsync(Bytes(rewritten.Export()), rewritten.Keys, store);
        Assert.Equal(AuditVerdict.Failed, r.Verdict);
        Assert.Equal([2L, 4L], r.Findings.Where(f => f.Code == "checkpoint_mismatch").Select(f => f.Seq!.Value).Order());
    }

    [Fact]
    public async Task A_forged_newer_checkpoint_with_an_invalid_mac_fails_and_is_never_silently_dropped()
    {
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 4);
        var store = await c.AnchorAsync(4);
        var foreign = new InMemoryAuditKeyRing("k1", Enumerable.Repeat((byte)1, 32).ToArray());   // same key id, other secret
        await store.AppendAsync(c.Stream.Key, 9, new byte[32], 1, foreign.GetActive());
        var r = await AuditExportCommands.VerifyBytesAsync(Bytes(c.Export()), c.Keys, store);
        Assert.Equal(AuditVerdict.Failed, r.Verdict);
        Assert.Contains(r.Findings, f => f.Code == "checkpoint_mac_invalid" && f.Seq == 9);
        Assert.Equal(6, await AuditExportCommands.RunVerifyAsync(new(WriteTemp(c.Export(), out var t), null), c.Keys, store, new StringWriter(), new StringWriter()));
        t.Dispose();
    }

    [Fact]
    public async Task An_invalid_mac_checkpoint_inside_the_range_fails_even_when_the_head_is_anchored()
    {
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 4);
        var store = new InMemoryCheckpointStore();
        var foreign = new InMemoryAuditKeyRing("k1", Enumerable.Repeat((byte)1, 32).ToArray());
        await store.AppendAsync(c.Stream.Key, 2, c.Records[1].Hash, 1, foreign.GetActive());   // right hash, wrong MAC
        await store.AppendAsync(c.Stream.Key, 4, c.Records[3].Hash, 1, c.Keys.GetActive());     // a valid anchor of the head
        var r = await AuditExportCommands.VerifyBytesAsync(Bytes(c.Export()), c.Keys, store);
        Assert.Equal(AuditVerdict.Failed, r.Verdict);
        Assert.Contains(r.Findings, f => f.Code == "checkpoint_mac_invalid" && f.Seq == 2);
    }

    [Fact]
    public async Task Reordered_or_removed_checkpoints_break_the_chain_and_fail()
    {
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 4);
        var cps = await All(await c.AnchorAsync(2, 3, 4), c.Stream);
        var reordered = await AuditExportCommands.VerifyBytesAsync(Bytes(c.Export()), c.Keys, new ListCheckpointStore([cps[0], cps[2], cps[1]]));
        Assert.Equal(AuditVerdict.Failed, reordered.Verdict);
        Assert.Contains(reordered.Findings, f => f.Code == "checkpoint_order");
        Assert.Contains(reordered.Findings, f => f.Code == "checkpoint_chain_broken");
        var removed = await AuditExportCommands.VerifyBytesAsync(Bytes(c.Export()), c.Keys, new ListCheckpointStore([cps[0], cps[2]]));   // the checkpoint at 3 was deleted from the file
        Assert.Equal(AuditVerdict.Failed, removed.Verdict);
        Assert.Contains(removed.Findings, f => f.Code == "checkpoint_chain_broken" && f.Seq == 4);
        Assert.Equal(AuditVerdict.Verified, (await AuditExportCommands.VerifyBytesAsync(Bytes(c.Export()), c.Keys, new ListCheckpointStore(cps))).Verdict);   // control
    }

    [Fact]
    public async Task A_missing_checkpoint_key_or_unreadable_checkpoint_lines_give_incomplete_as_audit_verify_does()
    {
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 4);
        var other = new InMemoryAuditKeyRing("k2", Enumerable.Repeat((byte)7, 32).ToArray());
        var store = new InMemoryCheckpointStore();
        await store.AppendAsync(c.Stream.Key, 4, c.Records[3].Hash, 1, other.GetActive());   // anchored under a key the verifier does not hold
        var missing = await AuditExportCommands.VerifyBytesAsync(Bytes(c.Export()), c.Keys, store);
        Assert.Equal(AuditVerdict.Incomplete, missing.Verdict);
        Assert.Contains(missing.Findings, f => f.Code == "checkpoint_key_missing" && f.Severity == FindingSeverity.Incomplete);
        Assert.Contains(missing.Findings, f => f.Code == "head_not_anchored");   // an unverifiable checkpoint is never used as the anchor

        var cps = await All(await c.AnchorAsync(4), c.Stream);
        var unreadable = await AuditExportCommands.VerifyBytesAsync(Bytes(c.Export()), c.Keys, new ListCheckpointStore(cps, unreadableLines: 1));
        Assert.Equal(AuditVerdict.Incomplete, unreadable.Verdict);
        Assert.Contains(unreadable.Findings, f => f.Code == "checkpoint_unreadable" && f.Severity == FindingSeverity.Incomplete);
    }

    [Fact]
    public async Task The_export_verdict_agrees_with_audit_verify_on_the_same_checkpoint_evidence()
    {
        // the checkpoint codes and severities come from the one shared routine: compare it directly with what the export verification reports
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 4);
        var foreign = new InMemoryAuditKeyRing("k1", Enumerable.Repeat((byte)1, 32).ToArray());
        var store = await c.AnchorAsync(2);
        await store.AppendAsync(c.Stream.Key, 3, c.Records[2].Hash, 1, foreign.GetActive());
        var cps = await All(store, c.Stream);
        var shared = new List<(string, FindingSeverity, long?)>();
        long? last = null;
        AuditVerifier.VerifyCheckpointChain(c.Stream.Key, cps, c.Keys, new Dictionary<long, AuditCheckpoint>(), (code, sev, seq, _) => shared.Add((code, sev, seq)), ref last);
        var r = await AuditExportCommands.VerifyBytesAsync(Bytes(c.Export()), c.Keys, store);
        foreach (var f in shared) Assert.Contains(r.Findings, x => (x.Code, x.Severity, x.Seq) == f);
        Assert.Equal(AuditVerdict.Failed, r.Verdict);
    }

    [Fact]
    public async Task The_verification_output_says_exportedAt_and_the_sidecar_are_not_evidence_and_gives_the_anchoring_procedure()
    {
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 6);
        var path = WriteTemp(c.Export(), out var t);
        using (t)
        {
            var o = new StringWriter();
            Assert.Equal(7, await AuditExportCommands.RunVerifyAsync(new(path, null), c.Keys, await c.AnchorAsync(4), o, new StringWriter()));   // full export, head not anchored
            Assert.Contains(AuditExportCommands.NotEvidenceNote, o.ToString());
            Assert.Contains("run audit-anchor", o.ToString());
            Assert.Contains("--to-seq", o.ToString());
            var ok = new StringWriter();
            Assert.Equal(0, await AuditExportCommands.RunVerifyAsync(new(path, null), c.Keys, await c.AnchorAsync(6), ok, new StringWriter()));
            Assert.Contains(AuditExportCommands.NotEvidenceNote, ok.ToString());
            Assert.DoesNotContain("run audit-anchor", ok.ToString());
        }
    }

    // ---- L3: regular files only ----

    [DllImport("libc", SetLastError = true)]
    private static extern int mkfifo(string path, uint mode);

    [Fact]
    public void Only_regular_files_are_read_devices_directories_and_empty_entries_are_refused()
    {
        using var t = new AuditTempDir();
        Assert.Equal("not_a_regular_file", AuditFileSafety.ReadRegularFile(t.SubDir("dir"), 1024).Code);
        File.WriteAllBytes(t.File("empty.hae"), []);
        Assert.Equal("not_a_regular_file", AuditFileSafety.ReadRegularFile(t.File("empty.hae"), 1024).Code);
        File.WriteAllBytes(t.File("ok.hae"), [1, 2, 3]);
        Assert.Equal<byte>([1, 2, 3], AuditFileSafety.ReadRegularFile(t.File("ok.hae"), 1024).Bytes!);
        if (OperatingSystem.IsLinux())
        {
            foreach (var dev in new[] { "/dev/zero", "/dev/null", "/dev/urandom" })   // a character device reports size 0 and would read without bound
                Assert.Equal("not_a_regular_file", AuditFileSafety.ReadRegularFile(dev, 1024).Code);
            Assert.Equal("not_a_regular_file", AuditFileSafety.ReadRegularFile("/proc/version", 1024 * 1024).Code);   // procfs reports size 0
        }
    }

    [Fact]
    public async Task A_fifo_is_refused_without_blocking()
    {
        if (!OperatingSystem.IsLinux()) return;
        using var t = new AuditTempDir();
        var fifo = t.File("pipe.hae");
        Assert.Equal(0, mkfifo(fifo, Convert.ToUInt32("600", 8)));
        var read = Task.Run(() => AuditFileSafety.ReadRegularFile(fifo, 1024));
        var finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(10))) == read;
        if (!finished) { using (var w = new FileStream(fifo, FileMode.Open, FileAccess.Write)) { } await read; }   // release the blocked reader, then fail
        Assert.True(finished, "reading a FIFO blocked");
        Assert.Equal("not_a_regular_file", read.Result.Code);
        var verify = new StringWriter();
        Assert.Equal(1, await AuditExportCommands.RunVerifyAsync(new(fifo, null), null, null, new StringWriter(), verify));
        Assert.Contains("not_a_regular_file", verify.ToString());
    }

    [Fact]
    public async Task A_fifo_planted_between_the_type_check_and_the_open_does_not_block_LW46_D1()
    {
        if (!OperatingSystem.IsLinux()) return;
        using var t = new AuditTempDir();
        var path = t.File("race.hae");
        File.WriteAllBytes(path, [1, 2, 3]);
        var read = Task.Run(() =>
        {
            AuditFileSafety.AfterTypeCheckHook = p => { File.Delete(p); Assert.Equal(0, mkfifo(p, Convert.ToUInt32("600", 8))); };
            try { return AuditFileSafety.ReadRegularFile(path, 1024); } finally { AuditFileSafety.AfterTypeCheckHook = null; }
        });
        var finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(10))) == read;
        if (!finished) { using (var w = new FileStream(path, FileMode.Open, FileAccess.ReadWrite)) { } await read; }
        Assert.True(finished, "open(2) of a FIFO planted after the check blocked");
        Assert.Null(read.Result.Bytes);
        Assert.Equal("not_a_regular_file", read.Result.Code);
    }

    [Fact]
    public void A_symlink_swapped_in_after_the_type_check_is_refused_LW46_L2()
    {
        if (!OperatingSystem.IsLinux()) return;
        using var t = new AuditTempDir();
        var path = t.File("swap.hae");
        File.WriteAllBytes(t.File("target.hae"), [9, 9, 9]);
        File.WriteAllBytes(path, [1, 2, 3]);
        AuditFileSafety.AfterTypeCheckHook = p => { File.Delete(p); File.CreateSymbolicLink(p, t.File("target.hae")); };
        try
        {
            var r = AuditFileSafety.ReadRegularFile(path, 1024);
            Assert.Null(r.Bytes);
            Assert.Equal("not_a_regular_file", r.Code);
        }
        finally { AuditFileSafety.AfterTypeCheckHook = null; }
    }

    [Fact]
    public async Task Reading_still_works_and_refuses_special_files_when_statx_is_unavailable_LW46_D2()
    {
        if (!OperatingSystem.IsLinux()) return;
        using var t = new AuditTempDir();
        File.WriteAllBytes(t.File("ok.hae"), [1, 2, 3]);
        var fifo = t.File("pipe.hae");
        Assert.Equal(0, mkfifo(fifo, Convert.ToUInt32("600", 8)));
        var r = await Task.Run(() =>
        {
            AuditFileSafety.ForceStatxUnavailable = true;
            try { return (AuditFileSafety.ReadRegularFile(t.File("ok.hae"), 1024), AuditFileSafety.ReadRegularFile(fifo, 1024), AuditFileSafety.ReadRegularFile("/dev/zero", 1024)); }
            finally { AuditFileSafety.ForceStatxUnavailable = false; }
        }).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal<byte>([1, 2, 3], r.Item1.Bytes!);
        Assert.Equal("not_a_regular_file", r.Item2.Code);
        Assert.Equal("not_a_regular_file", r.Item3.Code);
    }

    // ---- L5: owner-only from creation ----

    [Fact]
    public void The_export_file_is_owner_only_from_creation()
    {
        using var t = new AuditTempDir();
        var p = t.File("acl.hae");
        Assert.Null(AuditFileSafety.WriteNewAtomic(p, [1, 2, 3]));
        if (OperatingSystem.IsWindows())
        {
            var security = new FileInfo(p).GetAccessControl();
            Assert.True(security.AreAccessRulesProtected);   // no inherited directory ACL
            var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
            using var me = WindowsIdentity.GetCurrent();
            Assert.All(rules, r => Assert.Equal(me.User, r.IdentityReference));
            Assert.All(rules, r => Assert.False(r.IsInherited));
        }
        else Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(p));
    }

    private static string WriteTemp(string content, out AuditTempDir t)
    {
        t = new AuditTempDir();
        var p = t.File("e.hae");
        File.WriteAllText(p, content);
        return p;
    }
}
