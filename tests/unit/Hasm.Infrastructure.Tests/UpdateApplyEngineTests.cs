using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.Updates;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.4 apply and rollback engine (D-175/D-176), LW-M1/P3: journal, staging, steps, automatic rollback, resume after a power loss at EVERY journal record, rollback of a rollback, path safety. Pure file system, no database.</summary>
public sealed class UpdateApplyEngineTests : IDisposable
{
    private static readonly DateTimeOffset Created = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly (string Id, ECDsa Key, string Pem) publisher = UpdateSigningKeys.Generate();
    private readonly string root = Path.Combine(Path.GetTempPath(), "hasm-upd-" + Guid.NewGuid().ToString("N"));
    private int counter;

    public UpdateApplyEngineTests() => Directory.CreateDirectory(root);
    public void Dispose() { publisher.Key.Dispose(); try { Directory.Delete(root, true); } catch (IOException) { } }

    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("backend-binary-bytes");
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private UpdateTrust Trust() => new(1, [new TrustedUpdateKey(publisher.Id, publisher.Pem, UpdateKeyStatus.Active)]);

    private object Manifest(IEnumerable<(string Path, byte[] Bytes)> files) => new Dictionary<string, object>
    {
        ["formatVersion"] = 1, ["product"] = "hasm", ["version"] = "1.2.0", ["buildId"] = "b1", ["createdUtc"] = Created, ["signingKeyId"] = publisher.Id,
        ["upgradeFrom"] = new { min = "1.0.0", max = "1.1.9" }, ["platforms"] = new[] { "win-x64" },
        ["database"] = new { systemLevel = 1, companyLevel = 1, migrations = new[] { new { database = "system", name = "s1", checksum = "aa" }, new { database = "company", name = "c1", checksum = "bb" } } },
        ["postgresMajorVersions"] = new[] { 16 },
        ["apiCompatibility"] = new { level = 3, desktopClients = new { min = "1.0.0", max = "1.2.0" } },
        ["trust"] = new { version = 2, keys = new[] { new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status = "active" } } },
        ["entries"] = files.Select(f => new { path = f.Path, size = (long)f.Bytes.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(f.Bytes)), platform = f.Path.StartsWith("notes/") ? "any" : "win-x64" }).ToArray(),
    };

    /// <summary>Writes a signed package. <paramref name="shipped"/> overrides the bytes actually stored (tamper) while the manifest keeps the digests of <paramref name="files"/>.</summary>
    private string Package(IEnumerable<(string Path, byte[] Bytes)>? files = null, IEnumerable<(string Path, byte[] Bytes)>? shipped = null)
    {
        files ??= [("payload/win-x64/api.bin", Payload), ("payload/win-x64/web/index.html", Encoding.UTF8.GetBytes("<html/>")), ("notes/release-notes.en.md", Encoding.UTF8.GetBytes("# n"))];
        var list = files.ToList();
        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(Manifest(list), Json);
        var sig = UpdateSigningKeys.Sign(publisher.Key, publisher.Id, manifestBytes);
        var path = Path.Combine(root, $"pkg{++counter}.hup");
        using var fs = File.Create(path);
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            Add(zip, UpdatePackageVerifier.ManifestName, manifestBytes);
            Add(zip, UpdatePackageVerifier.SignatureName, sig.ToBytes());
            foreach (var f in shipped ?? list) Add(zip, f.Path, f.Bytes);
        }
        return path;
    }

    private static void Add(ZipArchive zip, string name, byte[] bytes) { using var s = zip.CreateEntry(name, CompressionLevel.Optimal).Open(); s.Write(bytes); }

    private sealed class Site(string root, string name)
    {
        public string State { get; } = Path.Combine(root, name, "state");
        public string Install { get; } = Path.Combine(root, name, "install");
        public string Id { get; } = Guid.NewGuid().ToString("N");
    }

    private Site NewSite(string? previous = "1.1.0")
    {
        var s = new Site(root, "s" + ++counter);
        Directory.CreateDirectory(s.State); Directory.CreateDirectory(s.Install);
        if (previous is not null) { Directory.CreateDirectory(Path.Combine(s.Install, "versions", previous)); File.WriteAllText(Path.Combine(s.Install, "versions", previous, "api.bin"), "old"); UpdateActivePointer.Switch(s.Install, previous, "seed"); }
        return s;
    }

    private UpdateRunContext Ctx(Site s, string package, string? previous = "1.1.0") =>
        new(s.Id, s.State, s.Install, package, Trust(), null, "win-x64", previous);

    private sealed class OkBackup(Action? onRun = null) : IUpdatePreUpdateBackup { public Task<string> RunAsync(CancellationToken ct) { onRun?.Invoke(); return Task.FromResult("run-1"); } }
    private sealed class FailBackup : IUpdatePreUpdateBackup { public Task<string> RunAsync(CancellationToken ct) => throw new InvalidOperationException("secret detail"); }
    private sealed class Health(bool ok) : IUpdateHealthCheck { public Task<bool> CheckAsync(UpdateRunContext c, CancellationToken ct) => Task.FromResult(ok); }
    private sealed class PowerLoss() : UpdateJournalException("power_loss");

    private static IReadOnlyList<IUpdateStep> Plan(IUpdatePreUpdateBackup? backup = null, bool healthy = true, Func<UpdateRunContext, CancellationToken, Task>? onApplied = null) =>
        new UpdateApplyPorts(backup ?? new OkBackup(), new Health(healthy), [], [], [], onApplied).Plan();

    private static UpdateApplyEngine Engine(Site s, IReadOnlyList<IUpdateStep> plan, Action<int, bool>? fault = null) => new(new UpdateApplyJournal(s.State) { Fault = fault }, plan);

    private void AssertPristine(Site s, string? pointer = "1.1.0")
    {
        Assert.False(File.Exists(Path.Combine(s.State, UpdateFileSteps.MarkerName)));
        Assert.False(Directory.Exists(Path.Combine(s.State, "staging", s.Id)));
        Assert.False(Directory.Exists(Path.Combine(s.Install, "versions", "1.2.0")));
        Assert.Equal(pointer, UpdateActivePointer.Read(s.Install));
        if (pointer is not null) Assert.Equal("old", File.ReadAllText(Path.Combine(s.Install, "versions", pointer, "api.bin")));   // the previous version is untouched
        Assert.Empty(Directory.GetFiles(s.Install, ".active-version.*"));
    }

    // ---------------------------------------------------------------- journal

    [Fact]
    public void The_journal_chains_records_and_a_clean_read_reports_the_state()
    {
        var s = NewSite();
        var j = new UpdateApplyJournal(s.State);
        j.Append("begin", UpdateJournalPhase.Begin, "id=x");
        j.Append("a", UpdateJournalPhase.Intent, "i"); j.Append("a", UpdateJournalPhase.Done);
        var st = j.Observe();
        Assert.Equal(3, st.Records);
        Assert.Equal(UpdateOutcome.InProgress, st.Outcome);
        Assert.Contains("a", st.DoneSteps);
        Assert.Null(st.InFlight);
        Assert.Equal("i", st.IntentDetails["a"]);
    }

    [Fact]
    public void An_edited_deleted_or_reordered_middle_record_is_journal_corrupt()
    {
        foreach (var mutate in new Func<string[], string[]>[]
        {
            l => [l[0], l[1].Replace("\"i\"", "\"X\""), l[2], l[3]],          // edited detail
            l => [l[0], l[2], l[3]],                                          // deleted record
            l => [l[0], l[2], l[1], l[3]],                                    // reordered
        })
        {
            var s = NewSite();
            var j = new UpdateApplyJournal(s.State);
            j.Append("begin", UpdateJournalPhase.Begin); j.Append("a", UpdateJournalPhase.Intent, "i"); j.Append("a", UpdateJournalPhase.Done); j.Append("b", UpdateJournalPhase.Intent, "j");
            var lines = File.ReadAllLines(j.FilePath);
            File.WriteAllText(j.FilePath, string.Join("\n", mutate(lines)) + "\n");
            Assert.Equal("journal_corrupt", Assert.Throws<UpdateJournalException>(() => j.Observe()).Code);
            Assert.Equal("journal_corrupt", Assert.Throws<UpdateJournalException>(() => j.Append("c", UpdateJournalPhase.Intent)).Code);   // nothing is appended to a corrupt journal
        }
    }

    [Fact]
    public void A_torn_final_line_is_ignored_and_the_next_append_replaces_it()
    {
        var s = NewSite();
        var j = new UpdateApplyJournal(s.State);
        j.Append("begin", UpdateJournalPhase.Begin); j.Append("a", UpdateJournalPhase.Intent, "i");
        File.AppendAllText(j.FilePath, "{\"n\":3,\"prev\":\"abc");            // power loss in the middle of an append
        var st = j.Observe();
        Assert.True(st.TornTail); Assert.Equal(2, st.Records);
        j.Append("a", UpdateJournalPhase.Done);
        var after = j.Observe();
        Assert.False(after.TornTail); Assert.Equal(3, after.Records);
        Assert.All(File.ReadAllLines(j.FilePath), l => Assert.StartsWith("{", l));   // no half record remains in the middle
    }

    [Fact]
    public void A_complete_but_damaged_final_line_is_also_only_ignored_and_a_bad_detail_is_refused()
    {
        var s = NewSite();
        var j = new UpdateApplyJournal(s.State);
        j.Append("begin", UpdateJournalPhase.Begin);
        File.AppendAllText(j.FilePath, "{\"n\":2,\"garbage\":true}\n");
        Assert.True(j.Observe().TornTail);
        Assert.Equal("journal_detail_invalid", Assert.Throws<UpdateJournalException>(() => j.Append("a", UpdateJournalPhase.Intent, "two\nlines")).Code);
    }

    [Fact]
    public void The_journal_file_is_owner_only_and_relative_state_directories_are_refused()
    {
        var s = NewSite();
        var j = new UpdateApplyJournal(s.State);
        j.Append("begin", UpdateJournalPhase.Begin);
        if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(j.FilePath));
        Assert.Equal("path_not_absolute", Assert.Throws<UpdateApplyException>(() => new UpdateApplyJournal("relative/state")).Code);
        Assert.Equal("path_invalid", Assert.Throws<UpdateApplyException>(() => new UpdateApplyJournal(Path.Combine(root, "x", "..", "y"))).Code);
    }

    // ---------------------------------------------------------------- staging and path safety

    [Fact]
    public void Staging_extracts_every_listed_entry_exactly_and_nothing_else()
    {
        var pkg = Package();
        var staging = Path.Combine(root, "stg1");
        var r = UpdateStaging.Extract(pkg, Trust(), null, staging, "a".PadRight(32, 'b'));
        Assert.Equal(3, r.Files.Count);
        Assert.Equal(Payload, File.ReadAllBytes(Path.Combine(r.StagingDirectory, "payload", "win-x64", "api.bin")));
        Assert.True(File.Exists(Path.Combine(r.StagingDirectory, "payload", "win-x64", "web", "index.html")));
        Assert.Equal(3, Directory.GetFiles(r.StagingDirectory, "*", SearchOption.AllDirectories).Length);
        if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(r.StagingDirectory, "payload", "win-x64", "api.bin")));
    }

    [Fact]
    public void A_tampered_package_is_refused_before_anything_is_staged()
    {
        var files = new (string, byte[])[] { ("payload/win-x64/api.bin", Payload), ("notes/release-notes.en.md", Encoding.UTF8.GetBytes("# n")) };
        var tampered = new (string, byte[])[] { ("payload/win-x64/api.bin", [.. Payload.Take(Payload.Length - 1), (byte)'X']), ("notes/release-notes.en.md", Encoding.UTF8.GetBytes("# n")) };
        var pkg = Package(files, tampered);
        var staging = Path.Combine(root, "stg2");
        var ex = Assert.Throws<UpdatePackageException>(() => UpdateStaging.Extract(pkg, Trust(), null, staging, new string('c', 32)));
        Assert.Equal("package_digest_mismatch", ex.Code);
        Assert.False(Directory.Exists(Path.Combine(staging, new string('c', 32))) && Directory.GetFileSystemEntries(Path.Combine(staging, new string('c', 32))).Length > 0);
    }

    [Theory]
    [InlineData("payload/../../evil.bin")]
    [InlineData("/etc/passwd")]
    [InlineData("payload\\win-x64\\a.bin")]
    [InlineData("C:/x.bin")]
    [InlineData("payload//a.bin")]
    [InlineData("payload/./a.bin")]
    [InlineData("payload/a.bin.")]
    public void A_traversal_or_absolute_entry_in_a_signed_package_is_refused_and_nothing_is_written_outside(string name)
    {
        var pkg = Package([(name, Payload)]);
        var staging = Path.Combine(root, "stg3");
        var before = Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories).Length;
        Assert.ThrowsAny<Exception>(() => UpdateStaging.Extract(pkg, Trust(), null, staging, new string('d', 32)));
        Assert.False(File.Exists(Path.Combine(root, "evil.bin")));
        Assert.False(File.Exists("/evil.bin"));
        Assert.True(Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories).Where(p => !p.Contains("stg3")).Count() <= before);
    }

    [Theory]
    [InlineData("../x")] [InlineData("a/../../x")] [InlineData("a\\b")] [InlineData("/abs")] [InlineData("c:/x")] [InlineData("a//b")] [InlineData("")] [InlineData("a/ ")]
    public void ResolveInside_refuses_every_escape(string relative) =>
        Assert.Equal("package_path_invalid", Assert.Throws<UpdatePackageException>(() => UpdateWorkspace.ResolveInside(root, relative)).Code);

    [Fact]
    public void ResolveInside_keeps_a_sibling_prefix_directory_out()
    {
        var sibling = root + "-sibling";
        Assert.StartsWith(root, UpdateWorkspace.ResolveInside(root, "a/b.bin"));
        Assert.Equal("package_path_invalid", Assert.Throws<UpdatePackageException>(() => UpdateWorkspace.ResolveInside(root, "../" + Path.GetFileName(sibling) + "/x")).Code);
    }

    [Fact]
    public void A_symbolic_link_directory_inside_staging_is_never_followed()
    {
        if (OperatingSystem.IsWindows()) return;
        var staging = Path.Combine(root, "stg4"); var outside = Path.Combine(root, "outside"); var dest = Path.Combine(staging, new string('e', 32));
        Directory.CreateDirectory(outside); Directory.CreateDirectory(dest);
        Directory.CreateSymbolicLink(Path.Combine(dest, "payload"), outside);
        // staging refuses a destination that already exists, so exercise the link rule directly
        var target = UpdateWorkspace.ResolveInside(dest, "payload/win-x64/api.bin");
        Assert.Equal("path_is_link", Assert.Throws<UpdateApplyException>(() => UpdateWorkspace.CreateParentsInside(dest, target)).Code);
        Assert.Empty(Directory.GetFileSystemEntries(outside));
    }

    [Fact]
    public void An_existing_staging_folder_and_a_bad_update_id_are_refused()
    {
        var pkg = Package();
        var staging = Path.Combine(root, "stg5");
        UpdateStaging.Extract(pkg, Trust(), null, staging, new string('f', 32));
        Assert.Equal("staging_exists", Assert.Throws<UpdateApplyException>(() => UpdateStaging.Extract(pkg, Trust(), null, staging, new string('f', 32))).Code);
        Assert.Equal("update_id_invalid", Assert.Throws<UpdateApplyException>(() => UpdateStaging.Extract(pkg, Trust(), null, staging, "../evil")).Code);
        Assert.Equal("path_not_absolute", Assert.Throws<UpdateApplyException>(() => UpdateStaging.Extract(pkg, Trust(), null, "rel", new string('1', 32))).Code);
    }

    [Fact]
    public void A_package_replaced_after_verification_is_still_caught_by_the_signed_digests()
    {
        // verification passes on the real package; the staged bytes are re-hashed against the signed manifest, so a wrong byte can never be staged
        var pkg = Package();
        var staging = Path.Combine(root, "stg6");
        var r = UpdateStaging.Extract(pkg, Trust(), null, staging, new string('2', 32));
        foreach (var e in r.Manifest.Entries)
            Assert.Equal(e.Sha256, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(r.StagingDirectory, e.Path)))));
    }

    // ---------------------------------------------------------------- engine: happy path and rollback

    [Fact]
    public async Task A_full_apply_installs_side_by_side_switches_the_pointer_and_journals_every_step()
    {
        var s = NewSite(); var pkg = Package();
        var result = await Engine(s, Plan()).RunAsync(Ctx(s, pkg));
        Assert.Equal(UpdateRunResult.Applied, result);
        Assert.Equal("1.2.0", UpdateActivePointer.Read(s.Install));
        Assert.Equal(Payload, File.ReadAllBytes(Path.Combine(s.Install, "versions", "1.2.0", "api.bin")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(s.Install, "versions", "1.1.0", "api.bin")));        // the previous version stays
        var st = new UpdateApplyJournal(s.State).Observe();
        Assert.Equal(UpdateOutcome.Applied, st.Outcome);
        Assert.True(st.PastPointOfNoReturn);
        Assert.Equal(["open-marker", "stage", "pre-update-backup", "install", "switch", "health-check", "applied-marker"], st.IntentSteps);
        Assert.Equal(st.IntentSteps.Count, st.DoneSteps.Count);
        Assert.Empty(Directory.GetFiles(s.Install, ".active-version.*"));
    }

    [Fact]
    public async Task A_failed_health_check_rolls_everything_back_and_leaves_the_previous_version_active()
    {
        var s = NewSite(); var pkg = Package();
        var result = await Engine(s, Plan(healthy: false)).RunAsync(Ctx(s, pkg));
        Assert.Equal(UpdateRunResult.RolledBack, result);
        AssertPristine(s);
        var st = new UpdateApplyJournal(s.State).Observe();
        Assert.Equal(UpdateOutcome.RolledBack, st.Outcome);
        Assert.Equal("health_check_failed", st.FailureCode);
        Assert.Equal("health-check", st.FailedStep);
    }

    [Fact]
    public async Task A_failed_pre_update_backup_refuses_before_anything_is_installed_and_never_echoes_the_exception()
    {
        var s = NewSite(); var pkg = Package();
        var result = await Engine(s, Plan(new FailBackup())).RunAsync(Ctx(s, pkg));
        Assert.Equal(UpdateRunResult.RolledBack, result);
        AssertPristine(s);
        var journalText = File.ReadAllText(Path.Combine(s.State, UpdateApplyJournal.FileName));
        Assert.DoesNotContain("secret detail", journalText);
        Assert.DoesNotContain(root, journalText);                        // no path in the journal either
    }

    [Fact]
    public async Task A_tampered_package_fails_in_the_stage_step_and_rolls_back_with_the_package_code()
    {
        var s = NewSite();
        var files = new (string, byte[])[] { ("payload/win-x64/api.bin", Payload) };
        var pkg = Package(files, [("payload/win-x64/api.bin", Encoding.UTF8.GetBytes("evil"))]);
        var result = await Engine(s, Plan()).RunAsync(Ctx(s, pkg));
        Assert.Equal(UpdateRunResult.RolledBack, result);
        Assert.Equal("package_digest_mismatch", new UpdateApplyJournal(s.State).Observe().FailureCode);
        AssertPristine(s);
    }

    [Fact]
    public async Task A_version_folder_that_already_exists_is_never_merged_overwritten_or_deleted_by_the_rollback()
    {
        var s = NewSite(); var pkg = Package();
        var existing = Path.Combine(s.Install, "versions", "1.2.0"); Directory.CreateDirectory(existing); File.WriteAllText(Path.Combine(existing, "keep.txt"), "mine");
        var result = await Engine(s, Plan()).RunAsync(Ctx(s, pkg));
        Assert.Equal(UpdateRunResult.RolledBack, result);
        Assert.Equal("version_dir_exists", new UpdateApplyJournal(s.State).Observe().FailureCode);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(existing, "keep.txt")));
        Assert.Equal("1.1.0", UpdateActivePointer.Read(s.Install));
    }

    [Fact]
    public async Task Another_updates_marker_refuses_the_run_and_is_never_removed()
    {
        var s = NewSite(); var pkg = Package();
        var marker = Path.Combine(s.State, UpdateFileSteps.MarkerName);
        File.WriteAllText(marker, new string('9', 32) + "\n");
        var result = await Engine(s, Plan()).RunAsync(Ctx(s, pkg));
        Assert.Equal(UpdateRunResult.RolledBack, result);
        Assert.Equal("update_in_progress", new UpdateApplyJournal(s.State).Observe().FailureCode);
        Assert.True(File.Exists(marker));
        Assert.Equal(new string('9', 32), File.ReadAllText(marker).Trim());
    }

    [Fact]
    public async Task A_first_installation_without_a_pointer_is_rolled_back_to_no_pointer()
    {
        var s = NewSite(previous: null); var pkg = Package();
        var result = await Engine(s, Plan(healthy: false)).RunAsync(Ctx(s, pkg, previous: null));
        Assert.Equal(UpdateRunResult.RolledBack, result);
        AssertPristine(s, pointer: null);
    }

    [Fact]
    public async Task A_failure_after_the_point_of_no_return_is_forward_only_and_compensates_nothing()
    {
        var s = NewSite(); var pkg = Package();
        var result = await Engine(s, Plan(onApplied: (_, _) => throw new InvalidOperationException())).RunAsync(Ctx(s, pkg));
        // the applied-marker step IS the point of no return: its own failure is still before it completes, so it rolls back
        Assert.Equal(UpdateRunResult.RolledBack, result);
        AssertPristine(s);

        var s2 = NewSite(); var pkg2 = Package();
        var extra = new UpdateDelegateStep("after", _ => "", (_, _) => throw new UpdateApplyException("reopen_failed"), (_, _, _) => throw new InvalidOperationException("must not compensate"));
        var plan = Plan().Append(extra).ToList();
        var result2 = await Engine(s2, plan).RunAsync(Ctx(s2, pkg2));
        Assert.Equal(UpdateRunResult.ForwardFailed, result2);
        Assert.Equal("1.2.0", UpdateActivePointer.Read(s2.Install));                      // still the new version: no business-losing automatic rollback
        Assert.Equal(UpdateOutcome.ForwardFailed, new UpdateApplyJournal(s2.State).Observe().Outcome);
        Assert.Equal("rollback_not_offered", (await Assert.ThrowsAsync<UpdateApplyException>(() => Engine(s2, plan).RollbackAsync(Ctx(s2, pkg2)))).Code);
        // a resume never rolls back either: it retries FORWARD (the step still fails, and the state stays forward-failed)
        Assert.Equal(UpdateRunResult.ForwardFailed, await Engine(s2, plan).ResumeAsync(Ctx(s2, pkg2)));
        Assert.Equal("1.2.0", UpdateActivePointer.Read(s2.Install));
    }

    [Fact]
    public async Task A_crash_inside_the_point_of_no_return_step_after_its_effect_is_not_rolled_back()
    {
        var s = NewSite(); var pkg = Package(); var effect = false;
        var plan = Plan(onApplied: (_, _) => { effect = true; return Task.CompletedTask; });
        var first = await Engine(s, plan, (rec, before) => { if (rec == 15 && before) throw new PowerLoss(); }).RunAsync(Ctx(s, pkg));
        Assert.Equal(UpdateRunResult.Stopped, first);
        Assert.True(effect);                                                                              // the UpdateApplied-like effect ran before the stop
        Assert.Equal("point_of_no_return_ambiguous", (await Assert.ThrowsAsync<UpdateApplyException>(() => Engine(s, plan).RollbackAsync(Ctx(s, pkg)))).Code);
        Assert.Equal("1.2.0", UpdateActivePointer.Read(s.Install));                                       // the pointer was NOT switched back
        var o = new StringWriter(); var e = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(["update-rollback", "--state-dir", s.State, "--install-dir", s.Install], o, e, new UpdateApplyPorts(new OkBackup(), new Health(true), [], [], [])));
        Assert.Contains("point_of_no_return_ambiguous", e.ToString());
    }

    [Fact]
    public void File_locking_disabled_by_the_environment_refuses_the_single_writer_lock()
    {
        var s = NewSite();
        var old = Environment.GetEnvironmentVariable("DOTNET_SYSTEM_IO_DISABLEFILELOCKING");
        try
        {
            Environment.SetEnvironmentVariable("DOTNET_SYSTEM_IO_DISABLEFILELOCKING", "1");
            Assert.Equal("file_locking_disabled", Assert.Throws<UpdateApplyException>(() => new UpdateApplyJournal(s.State).AcquireLock()).Code);
        }
        finally { Environment.SetEnvironmentVariable("DOTNET_SYSTEM_IO_DISABLEFILELOCKING", old); }
        new UpdateApplyJournal(s.State).AcquireLock().Dispose();
    }

    [Fact]
    public async Task Cancellation_rolls_back_and_a_second_run_on_the_same_journal_is_refused()
    {
        var s = NewSite(); var pkg = Package();
        using var cts = new CancellationTokenSource();
        var cancelAtBackup = new UpdateDelegateStep("pre-update-backup", _ => "", (_, _) => { cts.Cancel(); throw new OperationCanceledException(); }, (_, _, _) => Task.CompletedTask);
        var plan = new List<IUpdateStep> { UpdateFileSteps.OpenMarker(), UpdateFileSteps.Stage(), cancelAtBackup };
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(s, plan).RunAsync(Ctx(s, pkg), cts.Token));
        Assert.Equal("cancelled", new UpdateApplyJournal(s.State).Observe().FailureCode);
        AssertPristine(s);
        Assert.Equal("update_journal_exists", (await Assert.ThrowsAsync<UpdateApplyException>(() => Engine(s, Plan()).RunAsync(Ctx(s, pkg)))).Code);
    }

    [Fact]
    public async Task Commit_is_allowed_only_in_state_applied_and_a_rollback_after_applied_is_not_offered()
    {
        var s = NewSite(); var pkg = Package();
        var engine = Engine(s, Plan());
        Assert.Equal("update_not_applied", Assert.Throws<UpdateApplyException>(() => new UpdateApplyEngine(new UpdateApplyJournal(s.State), Plan()).Commit()).Code);
        Assert.Equal(UpdateRunResult.Applied, await engine.RunAsync(Ctx(s, pkg)));
        Assert.Equal("rollback_not_offered", (await Assert.ThrowsAsync<UpdateApplyException>(() => engine.RollbackAsync(Ctx(s, pkg)))).Code);
        engine.Commit();
        Assert.Equal(UpdateOutcome.Committed, engine.Journal.Observe().Outcome);
        Assert.Equal("rollback_not_offered", (await Assert.ThrowsAsync<UpdateApplyException>(() => engine.RollbackAsync(Ctx(s, pkg)))).Code);

        var s2 = NewSite(); var pkg2 = Package();
        var rolled = Engine(s2, Plan(healthy: false));
        Assert.Equal(UpdateRunResult.RolledBack, await rolled.RunAsync(Ctx(s2, pkg2)));
        Assert.Equal("update_not_applied", Assert.Throws<UpdateApplyException>(() => rolled.Commit()).Code);   // a rolled-back update can never be committed
    }

    [Fact]
    public async Task A_rollback_that_cannot_compensate_a_step_reports_it_and_a_retry_after_the_cause_is_fixed_completes()
    {
        var s = NewSite(); var pkg = Package();
        var broken = true;
        var order = new List<string>();
        var a = new UpdateDelegateStep("a", _ => "ia", (_, _) => Task.CompletedTask, (_, i, _) => { order.Add("a:" + i); return Task.CompletedTask; });
        var b = new UpdateDelegateStep("b", _ => "ib", (_, _) => Task.CompletedTask, (_, i, _) => { if (broken) throw new IOException("disk"); order.Add("b:" + i); return Task.CompletedTask; });
        var c = new UpdateDelegateStep("c", _ => "ic", (_, _) => throw new UpdateApplyException("boom"), (_, i, _) => { order.Add("c:" + i); return Task.CompletedTask; });
        var plan = new List<IUpdateStep> { a, b, c };
        Assert.Equal(UpdateRunResult.RollbackFailed, await Engine(s, plan).RunAsync(Ctx(s, pkg)));
        Assert.Equal(["c:ic"], order);                                                                   // reverse order; stopped at the failing compensation
        Assert.Equal(UpdateOutcome.RollbackFailed, new UpdateApplyJournal(s.State).Observe().Outcome);
        broken = false;
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(s, plan).ResumeAsync(Ctx(s, pkg)));
        Assert.Equal(["c:ic", "b:ib", "a:ia"], order);                                                   // c was NOT repeated: its compensation was journaled
        Assert.Equal(UpdateOutcome.RolledBack, new UpdateApplyJournal(s.State).Observe().Outcome);
    }

    [Fact]
    public void A_step_list_with_duplicate_names_or_two_points_of_no_return_is_refused()
    {
        var s = NewSite(); var pkg = Package();
        IUpdateStep N(string n, bool p = false) => new UpdateDelegateStep(n, _ => "", (_, _) => Task.CompletedTask, (_, _, _) => Task.CompletedTask, p);
        Assert.Equal("steps_invalid", Assert.ThrowsAsync<UpdateApplyException>(() => Engine(s, [N("a"), N("a")]).RunAsync(Ctx(s, pkg))).GetAwaiter().GetResult().Code);
        Assert.Equal("steps_invalid", Assert.ThrowsAsync<UpdateApplyException>(() => Engine(s, [N("a", true), N("b", true)]).RunAsync(Ctx(s, pkg))).GetAwaiter().GetResult().Code);
        Assert.Equal("steps_invalid", Assert.ThrowsAsync<UpdateApplyException>(() => Engine(s, []).RunAsync(Ctx(s, pkg))).GetAwaiter().GetResult().Code);
    }

    // ---------------------------------------------------------------- power loss at every journal record

    private async Task<int> CleanRunRecordCount()
    {
        var s = NewSite();
        Assert.Equal(UpdateRunResult.Applied, await Engine(s, Plan()).RunAsync(Ctx(s, Package())));
        return new UpdateApplyJournal(s.State).Observe().Records;
    }

    [Fact]
    public async Task A_power_loss_at_every_journal_record_before_or_after_it_is_durable_resumes_to_a_consistent_state()
    {
        var total = await CleanRunRecordCount();
        Assert.Equal(16, total);                                                                          // begin + 7 steps x (intent, done) + applied
        for (var n = 1; n <= total; n++)
            foreach (var beforeWrite in new[] { true, false })
            {
                var s = NewSite(); var pkg = Package();
                var first = await Engine(s, Plan(), (rec, before) => { if (rec == n && before == beforeWrite) throw new PowerLoss(); }).RunAsync(Ctx(s, pkg));
                Assert.Equal(UpdateRunResult.Stopped, first);
                var journal = new UpdateApplyJournal(s.State);
                if (!journal.Exists || journal.Observe().Records == 0)
                {
                    AssertPristine(s);                                                                    // nothing was recorded, so nothing was done
                    continue;
                }
                // a NEW process: fresh engine and context, no memory of the first run
                var inPnr = (n == 14 && !beforeWrite) || (n == 15 && beforeWrite);                          // intent of the point-of-no-return step durable, its done not: AMBIGUOUS (M-A), never compensated
                if (inPnr)
                {
                    var before = UpdateActivePointer.Read(s.Install);
                    Assert.Equal("point_of_no_return_ambiguous", (await Assert.ThrowsAsync<UpdateApplyException>(() => Engine(s, Plan()).ResumeAsync(Ctx(s, pkg)))).Code);
                    Assert.Equal("point_of_no_return_ambiguous", (await Assert.ThrowsAsync<UpdateApplyException>(() => Engine(s, Plan()).RollbackAsync(Ctx(s, pkg)))).Code);
                    Assert.Equal(before, UpdateActivePointer.Read(s.Install));                              // nothing was undone
                    Assert.Equal(UpdateOutcome.InProgress, journal.Observe().Outcome);
                    continue;
                }
                var resumed = await Engine(s, Plan()).ResumeAsync(Ctx(s, pkg));
                var pnrDurable = n > 15 || (n == 15 && !beforeWrite);                                       // the point-of-no-return step is done at record 15
                if (pnrDurable)
                {
                    Assert.Equal(UpdateRunResult.Applied, resumed);
                    Assert.Equal("1.2.0", UpdateActivePointer.Read(s.Install));
                    Assert.Equal(UpdateOutcome.Applied, journal.Observe().Outcome);
                }
                else
                {
                    Assert.True(resumed == UpdateRunResult.RolledBack, $"n={n} before={beforeWrite}: {resumed}");
                    AssertPristine(s);
                    Assert.Equal(UpdateOutcome.RolledBack, journal.Observe().Outcome);
                }
            }
    }

    [Fact]
    public async Task A_torn_record_at_every_point_is_ignored_on_resume_and_never_breaks_the_chain()
    {
        var total = await CleanRunRecordCount();
        for (var n = 2; n <= total; n++)
        {
            var s = NewSite(); var pkg = Package();
            var first = await Engine(s, Plan(), (rec, before) =>
            {
                if (rec != n || !before) return;
                File.AppendAllText(Path.Combine(s.State, UpdateApplyJournal.FileName), "{\"n\":" + n + ",\"prev\":\"00");      // half an append reaches the disk, then the power goes
                throw new PowerLoss();
            }).RunAsync(Ctx(s, pkg));
            Assert.Equal(UpdateRunResult.Stopped, first);
            Assert.True(new UpdateApplyJournal(s.State).Observe().TornTail);
            if (n == 15)                                                                                    // torn done of the point-of-no-return step: ambiguous (M-A), refused and never compensated
            {
                Assert.Equal("point_of_no_return_ambiguous", (await Assert.ThrowsAsync<UpdateApplyException>(() => Engine(s, Plan()).ResumeAsync(Ctx(s, pkg)))).Code);
                continue;
            }
            var resumed = await Engine(s, Plan()).ResumeAsync(Ctx(s, pkg));
            Assert.True(resumed is UpdateRunResult.RolledBack or UpdateRunResult.Applied, $"n={n}: {resumed}");
            var st = new UpdateApplyJournal(s.State).Observe();
            Assert.False(st.TornTail);
            if (resumed == UpdateRunResult.RolledBack) AssertPristine(s);
        }
    }

    [Fact]
    public async Task A_power_loss_inside_a_rollback_at_every_record_is_resumed_to_completion_and_a_rollback_of_a_rollback_repeats_until_done()
    {
        for (var n = 14; n <= 26; n++)
            foreach (var beforeWrite in new[] { true, false })
            {
                var s = NewSite(); var pkg = Package();
                var first = await Engine(s, Plan(healthy: false), (rec, before) => { if (rec == n && before == beforeWrite) throw new PowerLoss(); }).RunAsync(Ctx(s, pkg));
                Assert.Equal(UpdateRunResult.Stopped, first);
                var resumed = await Engine(s, Plan(healthy: false)).ResumeAsync(Ctx(s, pkg));
                Assert.Equal(UpdateRunResult.RolledBack, resumed);
                AssertPristine(s);
            }

        // repeated crashes: every resume dies at its k-th journal append, then the next resume tries again; it must terminate in RolledBack
        var s2 = NewSite(); var pkg2 = Package();
        Assert.Equal(UpdateRunResult.Stopped, await Engine(s2, Plan(healthy: false), (rec, before) => { if (rec == 14 && before) throw new PowerLoss(); }).RunAsync(Ctx(s2, pkg2)));
        UpdateRunResult last = UpdateRunResult.Stopped; var attempts = 0;
        for (var k = 1; last == UpdateRunResult.Stopped && attempts < 60; k++, attempts++)
        {
            var seen = 0; var kk = k;
            last = await Engine(s2, Plan(healthy: false), (_, before) => { if (before && ++seen == kk) throw new PowerLoss(); }).ResumeAsync(Ctx(s2, pkg2));
        }
        Assert.Equal(UpdateRunResult.RolledBack, last);
        AssertPristine(s2);
    }

    [Fact]
    public async Task Compensations_may_run_more_than_once_after_a_crash_and_stay_idempotent_on_the_real_file_steps()
    {
        var s = NewSite(); var pkg = Package();
        Assert.Equal(UpdateRunResult.Applied, await Engine(s, Plan()).RunAsync(Ctx(s, pkg)));
        // run every file compensation twice over a fully applied tree (simulates a crash between a compensation and its journal record)
        var ctx = Ctx(s, pkg);
        var plan = Plan();
        var details = new Dictionary<string, string> { ["open-marker"] = s.Id, ["stage"] = s.Id, ["install"] = "existed=0;version=1.2.0", ["switch"] = "prev=1.1.0" };
        for (var rep = 0; rep < 2; rep++)
            foreach (var step in plan.Reverse().Where(p => details.ContainsKey(p.Name)))
                await step.CompensateAsync(ctx, details[step.Name], CancellationToken.None);
        AssertPristine(s);
    }

    // ---------------------------------------------------------------- pointer

    [Fact]
    public void The_pointer_switch_replaces_atomically_leaves_no_temporary_file_and_refuses_odd_values()
    {
        var s = NewSite();
        UpdateActivePointer.Switch(s.Install, "2.0.0", s.Id);
        Assert.Equal("2.0.0", UpdateActivePointer.Read(s.Install));
        Assert.Empty(Directory.GetFiles(s.Install, ".active-version.*"));
        foreach (var bad in new[] { "", "../x", "1.2.0/../..", new string('1', 40) })
            Assert.Equal("pointer_invalid", Assert.Throws<UpdateApplyException>(() => UpdateActivePointer.Switch(s.Install, bad, s.Id)).Code);
        File.WriteAllText(Path.Combine(s.Install, UpdateActivePointer.FileName), "../../evil");
        Assert.Equal("pointer_invalid", Assert.Throws<UpdateApplyException>(() => UpdateActivePointer.Read(s.Install)).Code);
    }

    [Fact]
    public async Task A_compensation_with_a_tampered_install_intent_never_deletes_outside_the_versions_folder()
    {
        var s = NewSite(); var pkg = Package();
        var victim = Path.Combine(root, "victim"); Directory.CreateDirectory(victim); File.WriteAllText(Path.Combine(victim, "x"), "x");
        var step = UpdateFileSteps.InstallSideBySide();
        foreach (var evil in new[] { "existed=0;version=../../victim", "existed=0;version=1.2.0/../../../victim", "existed=0;version=" + victim })
            await step.CompensateAsync(Ctx(s, pkg), evil, CancellationToken.None);
        Assert.True(File.Exists(Path.Combine(victim, "x")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(s.Install, "versions", "1.1.0", "api.bin")));
    }

    // ---------------------------------------------------------------- commands (inert)

    [Fact]
    public void The_commands_validate_their_arguments_strictly()
    {
        var st = Path.Combine(root, "cs"); var inst = Path.Combine(root, "ci"); var pkg = Path.Combine(root, "p.hup"); var trust = Path.Combine(root, "t.json");
        Assert.True(UpdateApplyCommands.IsValid(["update-status", "--state-dir", st]));
        Assert.True(UpdateApplyCommands.IsValid(["update-apply", pkg, "--trust", trust, "--state-dir", st, "--install-dir", inst, "--platform", "win-x64"]));
        Assert.True(UpdateApplyCommands.IsValid(["update-rollback", "--state-dir", st, "--install-dir", inst]));
        Assert.False(UpdateApplyCommands.IsValid(["update-status"]));
        Assert.False(UpdateApplyCommands.IsValid(["update-status", "--state-dir", "relative"]));
        Assert.False(UpdateApplyCommands.IsValid(["update-status", "--state-dir", st, "--state-dir", st]));
        Assert.False(UpdateApplyCommands.IsValid(["update-status", "--state-dir", st, "--platform", "x"]));
        Assert.False(UpdateApplyCommands.IsValid(["update-apply", "rel.hup", "--trust", trust, "--state-dir", st, "--install-dir", inst, "--platform", "p"]));
        Assert.False(UpdateApplyCommands.IsValid(["update-apply", pkg, "--state-dir", st, "--install-dir", inst, "--platform", "p"]));
        Assert.False(UpdateApplyCommands.IsValid(["update-rollback", "--state-dir", st]));
        Assert.False(UpdateApplyCommands.IsValid(["update-release", "--state-dir", st]));
        Assert.False(UpdateApplyCommands.IsValid([]));
    }

    [Fact]
    public void Without_ports_apply_and_rollback_refuse_before_any_change_and_status_is_read_only()
    {
        var st = Path.Combine(root, "inert-state"); var inst = Path.Combine(root, "inert-install");
        foreach (var args in new[] { new[] { "update-apply", Path.Combine(root, "p.hup"), "--trust", Path.Combine(root, "t.json"), "--state-dir", st, "--install-dir", inst, "--platform", "win-x64" }, ["update-rollback", "--state-dir", st, "--install-dir", inst] })
        {
            using var o = new StringWriter(); using var e = new StringWriter();
            Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(args, o, e));
            Assert.Contains("update_apply_not_wired", e.ToString());
        }
        Assert.False(Directory.Exists(st)); Assert.False(Directory.Exists(inst));                          // nothing was created
        using var o2 = new StringWriter(); using var e2 = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Usage, UpdateApplyCommands.Run(["update-apply"], o2, e2));
    }

    [Fact]
    public async Task Status_prints_the_outcome_and_codes_only_and_a_corrupt_journal_is_refused_by_code()
    {
        var s = NewSite(); var pkg = Package();
        await Engine(s, Plan(healthy: false)).RunAsync(Ctx(s, pkg));
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Ok, UpdateApplyCommands.Run(["update-status", "--state-dir", s.State], o, e));
        Assert.Contains("RolledBack", o.ToString()); Assert.Contains("health_check_failed", o.ToString());
        Assert.DoesNotContain(root, o.ToString());
        var file = Path.Combine(s.State, UpdateApplyJournal.FileName);
        var lines = File.ReadAllLines(file); lines[1] = lines[1].Replace("open-marker", "open-markeX");
        File.WriteAllLines(file, lines);
        using var o2 = new StringWriter(); using var e2 = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Failed, UpdateApplyCommands.Run(["update-status", "--state-dir", s.State], o2, e2));
        Assert.Contains("journal_corrupt", e2.ToString());
    }

    [Fact]
    public async Task With_ports_the_apply_command_applies_and_the_rollback_command_resumes_an_interrupted_run()
    {
        var s = NewSite();
        var pkg = Package();
        var trustFile = Path.Combine(root, "trust.json");
        var t = Trust();
        File.WriteAllBytes(trustFile, JsonSerializer.SerializeToUtf8Bytes(new { version = 1, keys = new[] { new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status = "active" } } }, Json));
        var ports = new UpdateApplyPorts(new OkBackup(), new Health(true), [], [], []);
        using var o = new StringWriter(); using var e = new StringWriter();
        var code = UpdateApplyCommands.Run(["update-apply", pkg, "--trust", trustFile, "--state-dir", s.State, "--install-dir", s.Install, "--platform", "win-x64"], o, e, ports);
        Assert.True(code == UpdateApplyCommands.Ok, e.ToString());
        Assert.Equal("1.2.0", UpdateActivePointer.Read(s.Install));

        // an interrupted run on another site: the rollback command resumes from the journal alone
        var s2 = NewSite(); var pkg2 = Package();
        Assert.Equal(UpdateRunResult.Stopped, await Engine(s2, Plan(), (rec, before) => { if (rec == 11 && before) throw new PowerLoss(); }).RunAsync(Ctx(s2, pkg2)));
        using var o2 = new StringWriter(); using var e2 = new StringWriter();
        UpdateApplyCommands.Run(["update-rollback", "--state-dir", s2.State, "--install-dir", s2.Install], o2, e2, ports);
        Assert.Contains("rolled back", e2.ToString());
        Assert.Equal(UpdateOutcome.RolledBack, new UpdateApplyJournal(s2.State).Observe().Outcome);
        Assert.Equal("1.1.0", UpdateActivePointer.Read(s2.Install));
    }

    // ---------------------------------------------------------------- review LW-M1: M-2, M-3, M-4, L-1, L-2

    private static string CodeOfRun(string[] args, UpdateApplyPorts? ports, out int exit)
    {
        using var o = new StringWriter(); using var e = new StringWriter();
        exit = UpdateApplyCommands.Run(args, o, e, ports);
        return o + e.ToString();
    }

    [Fact]
    public void A_second_holder_of_the_state_lock_is_refused_and_the_lock_is_released_when_the_first_ends()
    {
        var s = NewSite();
        var first = new UpdateApplyJournal(s.State);
        var second = new UpdateApplyJournal(s.State);
        using (first.AcquireLock())
        {
            using (first.AcquireLock()) { }                                       // re-entrant for the same journal object
            Assert.Equal("update_in_progress", Assert.Throws<UpdateApplyException>(() => second.AcquireLock()).Code);
            Assert.Equal("update_in_progress", Assert.Throws<UpdateApplyException>(() => second.Append("x", UpdateJournalPhase.Begin)).Code);   // appends are single writer too
        }
        using (second.AcquireLock()) { }
        second.Append("begin", UpdateJournalPhase.Begin, "id=x");
    }

    [Fact]
    public async Task Two_concurrent_applies_on_one_state_directory_never_both_run_and_the_journal_stays_valid()
    {
        var s = NewSite(); var pkg = Package();
        var inside = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
        var slow = new OkBackup(() => { inside.Set(); Assert.True(release.Wait(TimeSpan.FromSeconds(30))); });
        var running = Task.Run(() => Engine(s, Plan(slow)).RunAsync(Ctx(s, pkg)));
        Assert.True(inside.Wait(TimeSpan.FromSeconds(30)));                       // the first run is inside its backup step, holding the lock
        var second = await Assert.ThrowsAsync<UpdateApplyException>(() => Engine(s, Plan()).RunAsync(new UpdateRunContext(Guid.NewGuid().ToString("N"), s.State, s.Install, pkg, Trust(), null, "win-x64", "1.1.0")));
        Assert.Equal("update_in_progress", second.Code);
        release.Set();
        Assert.Equal(UpdateRunResult.Applied, await running);
        Assert.Equal(UpdateOutcome.Applied, new UpdateApplyJournal(s.State).Observe().Outcome);   // the chain verifies end to end
        Assert.Equal("1.2.0", UpdateActivePointer.Read(s.Install));
    }

    [Fact]
    public async Task The_rollback_command_refuses_while_another_process_holds_the_lock_and_never_removes_that_runs_marker()
    {
        var s = NewSite(); var pkg = Package();
        Assert.Equal(UpdateRunResult.Stopped, await Engine(s, Plan(), (rec, before) => { if (rec == 11 && before) throw new PowerLoss(); }).RunAsync(Ctx(s, pkg)));
        var marker = Path.Combine(s.State, UpdateFileSteps.MarkerName);
        Assert.True(File.Exists(marker));
        var ports = new UpdateApplyPorts(new OkBackup(), new Health(true), [], [], []);
        var args = new[] { "update-rollback", "--state-dir", s.State, "--install-dir", s.Install };
        var holder = new UpdateApplyJournal(s.State);
        using (holder.AcquireLock())                                              // a live run holds the state directory
        {
            var text = CodeOfRun(args, ports, out var exit);
            Assert.Equal(UpdateApplyCommands.Failed, exit);
            Assert.Contains("update_in_progress", text);
            Assert.True(File.Exists(marker));                                      // the marker of the live run is untouched
            Assert.Equal(UpdateOutcome.InProgress, new UpdateApplyJournal(s.State, createDirectory: false).Observe().Outcome);
        }
        CodeOfRun(args, ports, out _);                                            // once the holder is gone the rollback proceeds
        Assert.Equal(UpdateOutcome.RolledBack, new UpdateApplyJournal(s.State).Observe().Outcome);
    }

    [Fact]
    public void The_mutating_commands_refuse_another_updates_marker()
    {
        var s = NewSite(); var pkg = Package();
        var trustFile = Path.Combine(root, "trust-m.json");
        File.WriteAllBytes(trustFile, JsonSerializer.SerializeToUtf8Bytes(new { version = 1, keys = new[] { new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status = "active" } } }, Json));
        var ports = new UpdateApplyPorts(new OkBackup(), new Health(true), [], [], []);
        var marker = Path.Combine(s.State, UpdateFileSteps.MarkerName);
        File.WriteAllText(marker, new string('9', 32) + "\n");
        var text = CodeOfRun(["update-apply", pkg, "--trust", trustFile, "--state-dir", s.State, "--install-dir", s.Install, "--platform", "win-x64"], ports, out var exit);
        Assert.Equal(UpdateApplyCommands.Failed, exit); Assert.Contains("update_in_progress", text);
        Assert.False(File.Exists(Path.Combine(s.State, UpdateApplyJournal.FileName)));                       // nothing was journaled
        Assert.Equal(new string('9', 32), File.ReadAllText(marker).Trim());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_rollback_command_refuses_an_applied_or_committed_update_and_never_moves_it_forward(bool commit)
    {
        var s = NewSite(); var pkg = Package();
        var engine = Engine(s, Plan());
        Assert.Equal(UpdateRunResult.Applied, await engine.RunAsync(Ctx(s, pkg)));
        if (commit) engine.Commit();
        var before = File.ReadAllText(Path.Combine(s.State, UpdateApplyJournal.FileName));
        var ports = new UpdateApplyPorts(new OkBackup(), new Health(true), [], [], []);
        var text = CodeOfRun(["update-rollback", "--state-dir", s.State, "--install-dir", s.Install], ports, out var exit);
        Assert.NotEqual(UpdateApplyCommands.Ok, exit);
        Assert.Contains("rollback_not_offered", text);
        Assert.DoesNotContain("Update applied", text);
        Assert.Equal(before, File.ReadAllText(Path.Combine(s.State, UpdateApplyJournal.FileName)));          // journal untouched
        Assert.Equal("1.2.0", UpdateActivePointer.Read(s.Install));                                         // active version untouched
    }

    [Fact]
    public void Status_is_read_only_and_never_creates_the_state_directory()
    {
        var st = Path.Combine(root, "never-created");
        using var o = new StringWriter(); using var e = new StringWriter();
        Assert.Equal(UpdateApplyCommands.Ok, UpdateApplyCommands.Run(["update-status", "--state-dir", st], o, e));
        Assert.Contains("None", o.ToString());
        Assert.False(Directory.Exists(st));
    }

    private static UpdateApplyJournal Seed(string state, string tag)
    {
        var j = new UpdateApplyJournal(state);
        j.Append("begin", UpdateJournalPhase.Begin, "id=" + tag);
        j.Append("a", UpdateJournalPhase.Intent, "i-" + tag);
        j.Append("a", UpdateJournalPhase.Done);
        return j;
    }

    [Fact]
    public void A_record_spliced_in_from_another_journal_is_refused_because_of_the_previous_hash_link()
    {
        var a = NewSite(); var b = NewSite();
        Seed(a.State, "aaaa"); Seed(b.State, "bbbb");
        var fa = Path.Combine(a.State, UpdateApplyJournal.FileName); var fb = Path.Combine(b.State, UpdateApplyJournal.FileName);
        var la = File.ReadAllLines(fa); var lb = File.ReadAllLines(fb);
        la[1] = lb[1];                                                            // same N, valid own hash, but chained to journal B's first record
        File.WriteAllLines(fa, la);
        Assert.Equal("journal_corrupt", Assert.Throws<UpdateJournalException>(() => new UpdateApplyJournal(a.State).Read()).Code);
    }

    [Fact]
    public void A_package_whose_bytes_change_between_verification_and_extraction_is_refused_by_digest_and_by_size()
    {
        var good = Package();
        var sameSize = Package(shipped: [("payload/win-x64/api.bin", Encoding.UTF8.GetBytes("backend-binary-BYTES")), ("payload/win-x64/web/index.html", Encoding.UTF8.GetBytes("<html/>")), ("notes/release-notes.en.md", Encoding.UTF8.GetBytes("# n"))]);
        var longer = Package(shipped: [("payload/win-x64/api.bin", [.. Payload, .. new byte[] { 1, 2, 3 }]), ("payload/win-x64/web/index.html", Encoding.UTF8.GetBytes("<html/>")), ("notes/release-notes.en.md", Encoding.UTF8.GetBytes("# n"))]);
        Assert.Equal(Payload.Length, "backend-binary-BYTES".Length);
        foreach (var swapped in new[] { sameSize, longer })
        {
            var staging = Path.Combine(root, "stg-swap" + ++counter);
            var id = new string('3', 32);
            // verification sees the good package; the extraction then reads the tampered bytes (a file replaced under us)
            var ex = Assert.Throws<UpdatePackageException>(() => UpdateStaging.Extract(good, Trust(), null, staging, id, _ => new MemoryStream(File.ReadAllBytes(swapped))));
            Assert.Equal("package_digest_mismatch", ex.Code);
            Assert.False(Directory.Exists(Path.Combine(staging, id)));              // the staging folder is removed
        }
    }
}
