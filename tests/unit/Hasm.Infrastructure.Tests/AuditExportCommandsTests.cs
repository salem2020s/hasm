using System.Text;
using Hasm.Infrastructure.Audit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.6 S3b/S4: audit-export, audit-export-verify, audit-copy (path safety, option parsing, exit codes, tamper and truncation detection, atomic copy).</summary>
public class AuditExportCommandsTests
{
    private static readonly Guid CompanyA = Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a");
    private static readonly Guid CompanyB = Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b");
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private static (StringWriter O, StringWriter E) Out() => (new StringWriter(), new StringWriter());
    private static bool Posix => !OperatingSystem.IsWindows();

    // ---- option parsing ----

    [Fact]
    public void Export_options_are_parsed_strictly()
    {
        var ok = AuditCliArgs.ParseExport(["audit-export", "system", "--out", "/x/y.hae", "--from-seq", "3", "--to-seq", "9"]);
        Assert.NotNull(ok); Assert.Equal("system", ok!.Stream.Key); Assert.Equal((3L, 9L), (ok.FromSeq, ok.ToSeq));
        Assert.NotNull(AuditCliArgs.ParseExport(["audit-export", "business:" + CompanyA, "--out", "/x/y"]));
        Assert.NotNull(AuditCliArgs.ParseExport(["audit-export", CompanyA.ToString(), "--out", "/x/y"]));
        string[][] bad =
        [
            ["audit-export"], ["audit-export", "system"], ["audit-export", "nonsense", "--out", "/x"], ["audit-export", "system", "--out"],
            ["audit-export", "system", "--out", "/a", "--out", "/b"], ["audit-export", "system", "--out", "/a", "--from-seq", "0"],
            ["audit-export", "system", "--out", "/a", "--from-seq", "-1"], ["audit-export", "system", "--out", "/a", "--from-seq", "9", "--to-seq", "3"],
            ["audit-export", "system", "--out", "/a", "--bogus", "1"], ["audit-export", "system", "--out", "/a", "--to-seq", "x"],
        ];
        Assert.All(bad, a => Assert.Null(AuditCliArgs.ParseExport(a)));
    }

    [Fact]
    public void Verify_copy_and_retention_options_are_parsed_strictly()
    {
        Assert.Equal("/e", AuditCliArgs.ParseVerify(["audit-export-verify", "/e"])!.File);
        Assert.Equal("/c", AuditCliArgs.ParseVerify(["audit-export-verify", "/e", "--checkpoint-dir", "/c"])!.CheckpointDir);
        Assert.Null(AuditCliArgs.ParseVerify(["audit-export-verify"]));
        Assert.Null(AuditCliArgs.ParseVerify(["audit-export-verify", "/e", "--checkpoint-dir"]));
        Assert.Null(AuditCliArgs.ParseVerify(["audit-export-verify", "/e", "--x", "y"]));

        var copy = AuditCliArgs.ParseCopy(["audit-copy", "/e", "--dest", "/d", "--allow-incomplete"]);
        Assert.True(copy!.AllowIncomplete); Assert.Equal("/d", copy.Destination);
        Assert.False(AuditCliArgs.ParseCopy(["audit-copy", "/e", "--dest", "/d"])!.AllowIncomplete);
        Assert.Null(AuditCliArgs.ParseCopy(["audit-copy", "/e"]));
        Assert.Null(AuditCliArgs.ParseCopy(["audit-copy", "/e", "--dest", "/d", "--dest", "/f"]));
        Assert.Null(AuditCliArgs.ParseCopy(["audit-copy", "/e", "--dest", "/d", "--overwrite"]));

        Assert.NotNull(AuditCliArgs.ParseRetentionReport(["audit-retention-report", "system"]));
        Assert.Null(AuditCliArgs.ParseRetentionReport(["audit-retention-report"]));
        Assert.Null(AuditCliArgs.ParseRetentionReport(["audit-retention-report", "system", "extra"]));
        Assert.Equal(30, AuditCliArgs.ParsePreview(["audit-retention-preview", "system", "--keep-days", "30"])!.KeepDays);
        Assert.Null(AuditCliArgs.ParsePreview(["audit-retention-preview", "system", "--keep-days", "0"]));
        Assert.Null(AuditCliArgs.ParsePreview(["audit-retention-preview", "system", "--keep-days", "100001"]));
        Assert.Null(AuditCliArgs.ParsePreview(["audit-retention-preview", "system"]));
        Assert.Null(AuditCliArgs.ParsePreview(["audit-retention-preview", "system", "--keep-days", "-3"]));
    }

    // ---- path safety ----

    [Fact]
    public void New_file_paths_are_refused_unless_absolute_free_of_traversal_and_in_a_safe_existing_directory()
    {
        using var t = new AuditTempDir();
        Assert.Equal("path_not_absolute", AuditFileSafety.CheckNewFile("relative/out.hae"));
        Assert.Equal("path_traversal", AuditFileSafety.CheckNewFile(t.Path + "/sub/../out.hae"));
        Assert.Equal("parent_missing", AuditFileSafety.CheckNewFile(t.File("missing/out.hae")));
        Assert.Equal("path_invalid", AuditFileSafety.CheckNewFile(t.Path + "/"));
        Assert.Null(AuditFileSafety.CheckNewFile(t.File("ok.hae")));
        File.WriteAllText(t.File("there.hae"), "x");
        Assert.Equal("already_exists", AuditFileSafety.CheckNewFile(t.File("there.hae")));
        Assert.Equal("already_exists", AuditFileSafety.CheckNewFile(t.SubDir("adir")));   // a directory at the name
    }

    [Fact]
    public void Symbolic_links_on_the_path_or_at_the_name_are_refused()
    {
        if (!Posix) return;
        using var t = new AuditTempDir();
        var real = t.SubDir("real");
        var link = t.File("linkdir");
        Directory.CreateSymbolicLink(link, real);
        Assert.Equal("symbolic_link_refused", AuditFileSafety.CheckNewFile(Path.Combine(link, "out.hae")));
        Assert.Equal("symbolic_link_refused", AuditFileSafety.CheckDirectory(link));
        File.CreateSymbolicLink(t.File("dangling.hae"), t.File("nowhere"));
        Assert.Equal("symbolic_link_refused", AuditFileSafety.CheckNewFile(t.File("dangling.hae")));
        Assert.Equal("symbolic_link_refused", AuditFileSafety.WriteNewAtomic(t.File("dangling.hae"), [1]));   // never writes through the link
        Assert.False(File.Exists(t.File("nowhere")));
    }

    [Fact]
    public void A_parent_directory_writable_by_group_or_others_is_refused()
    {
        if (!Posix) return;
        using var t = new AuditTempDir();
        var open = t.SubDir("open", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherWrite | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        Assert.Equal("parent_writable_by_others", AuditFileSafety.CheckNewFile(Path.Combine(open, "o.hae")));
        var group = t.SubDir("group", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupWrite);
        Assert.Equal("parent_writable_by_others", AuditFileSafety.CheckDirectory(group));
        Assert.Null(AuditFileSafety.CheckDirectory(t.SubDir("closed")));
    }

    [Fact]
    public void An_atomic_write_creates_an_owner_only_file_leaves_no_temp_file_and_never_overwrites()
    {
        using var t = new AuditTempDir();
        var p = t.File("a.hae");
        Assert.Null(AuditFileSafety.WriteNewAtomic(p, [1, 2, 3]));
        Assert.Equal<byte>([1, 2, 3], File.ReadAllBytes(p));
        if (Posix) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(p));
        Assert.Equal("already_exists", AuditFileSafety.WriteNewAtomic(p, [9]));
        Assert.Equal<byte>([1, 2, 3], File.ReadAllBytes(p));
        Assert.Equal([p], Directory.GetFileSystemEntries(t.Path));
    }

    // ---- audit-export ----

    [Fact]
    public async Task Export_writes_a_verifiable_file_and_never_changes_the_source()
    {
        using var t = new AuditTempDir();
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 5);
        var src = new FakeAuditSource([.. c.Records]);
        var (o, e) = Out();
        var path = t.File("export.hae");
        Assert.Equal(0, await AuditExportCommands.RunExportAsync(new(c.Stream, path, null, null), src, new FixedTime(Now), o, e));
        Assert.Equal(c.Export().Replace("2026-12-12T00:00:00Z", "2026-12-12T10:00:00Z"), File.ReadAllText(path));
        Assert.Equal(1, src.Reads);
        var anchored = await c.AnchorAsync(5);
        Assert.Equal(0, await AuditExportCommands.RunVerifyAsync(new(path, null), c.Keys, anchored, o, e));
        Assert.DoesNotContain("k1", o.ToString());   // no key material or key ids in the output
        Assert.Equal("", e.ToString());
    }

    [Fact]
    public async Task A_company_export_never_contains_another_companys_rows()
    {
        using var t = new AuditTempDir();
        var a = new TestChain(AuditStream.ForBusiness(CompanyA), 3);
        var b = new TestChain(AuditStream.ForBusiness(CompanyB), 4);
        var (o, e) = Out();
        var path = t.File("a.hae");
        Assert.Equal(0, await AuditExportCommands.RunExportAsync(new(a.Stream, path, null, null), new FakeAuditSource([.. a.Records, .. b.Records]), new FixedTime(Now), o, e));
        var text = File.ReadAllText(path);
        Assert.Contains(a.Stream.Key, text); Assert.DoesNotContain(b.Stream.Key, text); Assert.DoesNotContain(CompanyB.ToString("D"), text);
        Assert.Equal(4, text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);   // manifest + 3 records
    }

    [Fact]
    public async Task A_source_that_returns_foreign_rows_is_refused_and_nothing_is_written()
    {
        using var t = new AuditTempDir();
        var a = new TestChain(AuditStream.ForBusiness(CompanyA), 2);
        var b = new TestChain(AuditStream.ForBusiness(CompanyB), 2);
        var (o, e) = Out();
        var path = t.File("a.hae");
        var rc = await AuditExportCommands.RunExportAsync(new(a.Stream, path, null, null), new FakeAuditSource([.. a.Records, .. b.Records]) { IgnoreStreamFilter = true }, new FixedTime(Now), o, e);
        Assert.NotEqual(0, rc); Assert.False(File.Exists(path)); Assert.Contains("stream_isolation_violation", e.ToString());
    }

    [Fact]
    public async Task The_system_stream_is_exported_separately_from_company_streams()
    {
        using var t = new AuditTempDir();
        var sys = new TestChain(AuditStream.System, 3);
        var com = new TestChain(AuditStream.ForCompany(CompanyA), 3);
        var (o, e) = Out();
        Assert.Equal(0, await AuditExportCommands.RunExportAsync(new(AuditStream.System, t.File("s.hae"), null, null), new FakeAuditSource([.. sys.Records, .. com.Records]), new FixedTime(Now), o, e));
        Assert.DoesNotContain("company:", File.ReadAllText(t.File("s.hae")));
    }

    [Fact]
    public async Task A_range_export_is_a_linked_slice_and_verifies_with_its_own_checkpoint()
    {
        using var t = new AuditTempDir();
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 8);
        var (o, e) = Out();
        var path = t.File("r.hae");
        Assert.Equal(0, await AuditExportCommands.RunExportAsync(new(c.Stream, path, 3, 6), new FakeAuditSource([.. c.Records]), new FixedTime(Now), o, e));
        var anchored = await c.AnchorAsync(6);
        var report = await AuditExportCommands.VerifyBytesAsync(File.ReadAllBytes(path), c.Keys, anchored);
        Assert.Equal((3L, 6L, 4L), (report.FirstSeq, report.LastSeq, report.Count));
        Assert.Equal(AuditVerdict.Verified, report.Verdict);
    }

    [Fact]
    public async Task An_empty_range_an_unsafe_destination_and_an_existing_file_write_nothing()
    {
        using var t = new AuditTempDir();
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 3);
        var src = new FakeAuditSource([.. c.Records]);
        var (o, e) = Out();
        Assert.Equal(1, await AuditExportCommands.RunExportAsync(new(c.Stream, t.File("e.hae"), 50, 60), src, new FixedTime(Now), o, e));
        Assert.False(File.Exists(t.File("e.hae")));
        var reads = src.Reads;
        Assert.Equal(1, await AuditExportCommands.RunExportAsync(new(c.Stream, "relative.hae", null, null), src, new FixedTime(Now), o, e));
        Assert.Equal(reads, src.Reads);   // refused BEFORE reading the stream
        File.WriteAllText(t.File("x.hae"), "keep");
        Assert.Equal(1, await AuditExportCommands.RunExportAsync(new(c.Stream, t.File("x.hae"), null, null), src, new FixedTime(Now), o, e));
        Assert.Equal("keep", File.ReadAllText(t.File("x.hae")));
    }

    [Fact]
    public async Task A_stored_chain_with_a_gap_is_refused_with_the_failed_exit_code()
    {
        using var t = new AuditTempDir();
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 5);
        c.Records.RemoveAt(2);
        var (o, e) = Out();
        Assert.Equal(6, await AuditExportCommands.RunExportAsync(new(c.Stream, t.File("g.hae"), null, null), new FakeAuditSource([.. c.Records]), new FixedTime(Now), o, e));
        Assert.False(File.Exists(t.File("g.hae")));
    }

    // ---- audit-export-verify ----

    [Fact]
    public async Task Verify_exit_codes_are_0_verified_7_incomplete_6_failed()
    {
        using var t = new AuditTempDir();
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 4);
        var path = t.File("v.hae");
        File.WriteAllText(path, c.Export());
        var anchored = await c.AnchorAsync(4);
        var (o, e) = Out();
        Assert.Equal(0, await AuditExportCommands.RunVerifyAsync(new(path, null), c.Keys, anchored, o, e));
        Assert.Equal(7, await AuditExportCommands.RunVerifyAsync(new(path, null), c.Keys, null, o, e));        // no anchor
        Assert.Equal(7, await AuditExportCommands.RunVerifyAsync(new(path, null), null, anchored, o, e));     // no keys
        Assert.Equal(7, await AuditExportCommands.RunVerifyAsync(new(path, null), new InMemoryAuditKeyRing("other"), anchored, o, e));   // wrong key
        File.WriteAllText(t.File("bad.hae"), "not an export\n");
        Assert.Equal(6, await AuditExportCommands.RunVerifyAsync(new(t.File("bad.hae"), null), c.Keys, anchored, o, e));
        Assert.Equal(1, await AuditExportCommands.RunVerifyAsync(new(t.File("missing.hae"), null), c.Keys, anchored, o, e));
        Assert.Equal(1, await AuditExportCommands.RunVerifyAsync(new("relative.hae", null), c.Keys, anchored, o, e));
    }

    [Fact]
    public async Task Editing_any_single_byte_of_an_export_makes_verification_fail()
    {
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 4);
        var original = Encoding.UTF8.GetBytes(c.Export());
        var anchored = await c.AnchorAsync(4);
        Assert.Equal(AuditVerdict.Verified, (await AuditExportCommands.VerifyBytesAsync(original, c.Keys, anchored)).Verdict);
        var changed = 0;
        // the manifest's exportedAt timestamp is informational (it is not part of any hash or MAC); every other byte is covered
        var stamp = Encoding.UTF8.GetString(original).IndexOf("\"exportedAt\":\"", StringComparison.Ordinal) + 14;
        for (var i = 0; i < original.Length; i += 7)   // every 7th byte: covers manifest, hashes, MACs and details
        {
            if (i >= stamp && i < stamp + 20) continue;
            var copy = (byte[])original.Clone();
            copy[i] = (byte)(copy[i] == (byte)'1' ? '2' : '1');
            if (copy.AsSpan().SequenceEqual(original)) continue;
            var r = await AuditExportCommands.VerifyBytesAsync(copy, c.Keys, anchored);
            Assert.True(r.Verdict == AuditVerdict.Failed, $"byte {i} edit was not detected ({r.Verdict})");
            changed++;
        }
        Assert.True(changed > 20);
    }

    [Fact]
    public async Task Dropping_a_record_line_or_the_tail_is_detected()
    {
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 5);
        var anchored = await c.AnchorAsync(5);
        var lines = c.Export().Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
        lines.RemoveAt(3);   // a record in the middle
        Assert.Equal(AuditVerdict.Failed, (await AuditExportCommands.VerifyBytesAsync(Encoding.UTF8.GetBytes(string.Join('\n', lines) + "\n"), c.Keys, anchored)).Verdict);
        var tail = c.Export().Split('\n', StringSplitOptions.RemoveEmptyEntries).SkipLast(2).ToList();   // the newest two records
        Assert.Equal(AuditVerdict.Failed, (await AuditExportCommands.VerifyBytesAsync(Encoding.UTF8.GetBytes(string.Join('\n', tail) + "\n"), c.Keys, anchored)).Verdict);
    }

    [Fact]
    public async Task A_consistent_truncated_export_is_not_verified_when_a_newer_checkpoint_exists()
    {
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 6);
        var anchored = await c.AnchorAsync(3, 6);
        // a well-formed export of the first three records (as a range export or a careful truncation would produce): its head matches the checkpoint at 3, but the anchor store knows a newer head
        var report = await AuditExportCommands.VerifyBytesAsync(Encoding.UTF8.GetBytes(c.Export(3)), c.Keys, anchored);
        Assert.Equal(AuditVerdict.Incomplete, report.Verdict);
        Assert.Contains(report.Findings, f => f.Code == "export_ends_before_newest_checkpoint");
        // without any newer checkpoint the same prefix verifies
        Assert.Equal(AuditVerdict.Verified, (await AuditExportCommands.VerifyBytesAsync(Encoding.UTF8.GetBytes(c.Export(3)), c.Keys, await c.AnchorAsync(3))).Verdict);
    }

    [Fact]
    public async Task A_checkpoint_that_contradicts_the_export_head_or_that_is_forged_gives_failed_or_no_anchor()
    {
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 4);
        var bytes = Encoding.UTF8.GetBytes(c.Export());
        var fork = new InMemoryCheckpointStore();
        await fork.AppendAsync(c.Stream.Key, 4, new byte[32], 1, c.Keys.GetActive());   // right sequence, wrong hash, valid MAC
        Assert.Equal(AuditVerdict.Failed, (await AuditExportCommands.VerifyBytesAsync(bytes, c.Keys, fork)).Verdict);
        var foreignKey = new InMemoryAuditKeyRing("k1", Enumerable.Repeat((byte)1, 32).ToArray());   // same id, different secret: the checkpoint MAC does not verify, so it is not an anchor
        var forged = new InMemoryCheckpointStore();
        await forged.AppendAsync(c.Stream.Key, 4, c.Records[3].Hash, 1, foreignKey.GetActive());
        var r = await AuditExportCommands.VerifyBytesAsync(bytes, c.Keys, forged);
        Assert.NotEqual(AuditVerdict.Verified, r.Verdict);
        var down = new InMemoryCheckpointStore { Fail = true };
        Assert.Equal(AuditVerdict.Incomplete, (await AuditExportCommands.VerifyBytesAsync(bytes, c.Keys, down)).Verdict);
    }

    [Fact]
    public async Task Non_utf8_and_oversized_input_fail_closed()
    {
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 2);
        var bytes = Encoding.UTF8.GetBytes(c.Export());
        bytes[^3] = 0xFF;
        Assert.Equal(AuditVerdict.Failed, (await AuditExportCommands.VerifyBytesAsync(bytes, c.Keys, null)).Verdict);
        using var t = new AuditTempDir();
        File.WriteAllBytes(t.File("e.hae"), Encoding.UTF8.GetBytes(c.Export()));
        Assert.Equal("file_too_large", AuditFileSafety.ReadRegularFile(t.File("e.hae"), 10).Code);
    }

    // ---- audit-copy ----

    private static async Task<(AuditTempDir T, TestChain C, string Src, string Dest, InMemoryCheckpointStore Store)> CopySetupAsync()
    {
        var t = new AuditTempDir();
        var c = new TestChain(AuditStream.ForBusiness(CompanyA), 4);
        var src = t.File("export.hae");
        File.WriteAllText(src, c.Export());
        return (t, c, src, t.SubDir("dest"), await c.AnchorAsync(4));
    }

    [Fact]
    public async Task Copy_of_a_verified_export_is_exact_has_a_sidecar_and_leaves_the_source_alone()
    {
        var (t, c, src, dest, store) = await CopySetupAsync();
        using var _ = t;
        var before = File.ReadAllBytes(src);
        var (o, e) = Out();
        Assert.Equal(0, await AuditExportCommands.RunCopyAsync(new(src, dest, false), c.Keys, store, o, e));
        var copy = Path.Combine(dest, "export.hae");
        Assert.Equal(before, File.ReadAllBytes(copy));
        Assert.Equal(before, File.ReadAllBytes(src));
        var sidecar = File.ReadAllText(copy + ".sha256");
        Assert.Equal($"{AuditFileSafety.Sha256Hex(before)}  export.hae\n", sidecar);
        if (Posix) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(copy));
        Assert.Equal(2, Directory.GetFileSystemEntries(dest).Length);   // no temp leftovers
        Assert.Contains("sha256", o.ToString());
    }

    [Fact]
    public async Task Copy_never_overwrites_an_existing_copy_or_sidecar()
    {
        var (t, c, src, dest, store) = await CopySetupAsync();
        using var _ = t;
        var (o, e) = Out();
        File.WriteAllText(Path.Combine(dest, "export.hae"), "precious");
        Assert.Equal(1, await AuditExportCommands.RunCopyAsync(new(src, dest, false), c.Keys, store, o, e));
        Assert.Equal("precious", File.ReadAllText(Path.Combine(dest, "export.hae")));
        File.Delete(Path.Combine(dest, "export.hae"));
        File.WriteAllText(Path.Combine(dest, "export.hae.sha256"), "old");
        Assert.Equal(1, await AuditExportCommands.RunCopyAsync(new(src, dest, false), c.Keys, store, o, e));
        Assert.Equal("old", File.ReadAllText(Path.Combine(dest, "export.hae.sha256")));
        Assert.False(File.Exists(Path.Combine(dest, "export.hae")));
    }

    [Fact]
    public async Task Copy_refuses_a_failed_export_and_an_incomplete_one_without_the_flag()
    {
        var (t, c, src, dest, store) = await CopySetupAsync();
        using var _ = t;
        var (o, e) = Out();
        var bytes = File.ReadAllBytes(src); bytes[bytes.Length / 2] ^= 0x01;
        File.WriteAllBytes(t.File("tampered.hae"), bytes);
        Assert.Equal(6, await AuditExportCommands.RunCopyAsync(new(t.File("tampered.hae"), dest, true), c.Keys, store, o, e));   // even with the flag
        Assert.Equal(7, await AuditExportCommands.RunCopyAsync(new(src, dest, false), c.Keys, null, o, e));                    // no anchor, no flag
        Assert.Empty(Directory.GetFileSystemEntries(dest));
        Assert.Equal(0, await AuditExportCommands.RunCopyAsync(new(src, dest, true), c.Keys, null, o, e));
        Assert.Contains("INCOMPLETE", o.ToString());
        Assert.Equal(2, Directory.GetFileSystemEntries(dest).Length);
    }

    [Fact]
    public async Task Copy_refuses_unsafe_destinations()
    {
        var (t, c, src, dest, store) = await CopySetupAsync();
        using var _ = t;
        var (o, e) = Out();
        Assert.Equal(1, await AuditExportCommands.RunCopyAsync(new(src, "relative", false), c.Keys, store, o, e));
        Assert.Equal(1, await AuditExportCommands.RunCopyAsync(new(src, dest + "/../dest", false), c.Keys, store, o, e));
        Assert.Equal(1, await AuditExportCommands.RunCopyAsync(new(src, t.File("nodir"), false), c.Keys, store, o, e));
        Assert.Equal(1, await AuditExportCommands.RunCopyAsync(new(src, t.Path, false), c.Keys, store, o, e));   // same folder as the source: the name exists
        if (Posix)
        {
            var link = t.File("lnk"); Directory.CreateSymbolicLink(link, dest);
            Assert.Equal(1, await AuditExportCommands.RunCopyAsync(new(src, link, false), c.Keys, store, o, e));
            var open = t.SubDir("open", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherWrite);
            Assert.Equal(1, await AuditExportCommands.RunCopyAsync(new(src, open, false), c.Keys, store, o, e));
            File.CreateSymbolicLink(t.File("srclink.hae"), src);
            Assert.Equal(1, await AuditExportCommands.RunCopyAsync(new(t.File("srclink.hae"), dest, false), c.Keys, store, o, e));
        }
        Assert.Empty(Directory.GetFileSystemEntries(dest));
        Assert.True(File.Exists(src));
    }

    [Fact]
    public async Task A_copy_whose_read_back_hash_differs_is_removed_and_reported()
    {
        var (t, c, src, dest, _) = await CopySetupAsync();
        using var _ = t;
        var bytes = File.ReadAllBytes(src);
        var result = AuditCopier.CopyVerified(bytes, "export.hae", dest, afterCopyHook: p => File.AppendAllText(p, "x"));
        Assert.False(result.Ok); Assert.Equal("copy_hash_mismatch", result.Code);
        Assert.Empty(Directory.GetFileSystemEntries(dest));   // neither the damaged copy nor the sidecar stays
        Assert.Equal(bytes, File.ReadAllBytes(src));
    }

    [Fact]
    public void Copy_rejects_file_names_that_could_escape_or_collide()
    {
        using var t = new AuditTempDir();
        var dest = t.SubDir("d");
        foreach (var name in new[] { "", "../x", "a/b", ".hidden" })
            Assert.Equal("file_name_invalid", AuditCopier.CopyVerified([1], name, dest).Code);
    }
}
