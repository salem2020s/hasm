using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 group A review fixes: H1 child exemption, M1 state-dir binding, M2 signed candidate, M3 BeforeCopies, L1, L2.</summary>
public sealed class UpdateReviewFixTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "hasm-rf-" + Guid.NewGuid().ToString("N"));
    private const string Id = "0123456789abcdef0123456789abcdef", Other = "fedcba9876543210fedcba9876543210";
    public UpdateReviewFixTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    private void Open(string id = Id) => File.WriteAllText(Path.Combine(dir, UpdateFileSteps.MarkerName), id + "\n");

    internal static (byte[] Manifest, byte[] Signature) SignedManifest(string keyId, System.Security.Cryptography.ECDsa key, UpdateManifestTrust trust)
    {
        var m = new UpdateManifest(1, "hasm", "1.2.0", "b1", DateTimeOffset.UtcNow.AddMinutes(-1), keyId, new("1.0.0", "1.1.9"), ["linux-x64"], new(2, 2, [new("system", "s1", "a1")]), [16], new(3, new("1.0.0", "1.2.0")), trust, []);
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(m, UpdateTrust.StrictOptions);
        return (bytes, UpdateSigningKeys.Sign(key, keyId, bytes).ToBytes());
    }

    // ---- H1
    [Fact]
    public void H1_exactly_the_two_own_child_commands_with_this_updates_id_pass_the_open_marker()
    {
        Open();
        foreach (var c in UpdateMarkerCommandGate.OwnChildCommands) Assert.Null(UpdateMarkerCommandGate.Evaluate(c, dir, true, Id));
        foreach (var c in UpdateMarkerCommandGate.OwnChildCommands)
        {
            Assert.Equal("update_in_progress", UpdateMarkerCommandGate.Evaluate(c, dir, true, null));               // no proof
            Assert.Equal("update_in_progress", UpdateMarkerCommandGate.Evaluate(c, dir, true, Other));              // another update's id
            Assert.Equal("update_in_progress", UpdateMarkerCommandGate.Evaluate(c, dir, true, ""));
        }
        foreach (var c in UpdateOpenMarkerGuard.GuardRequired.Except(UpdateMarkerCommandGate.OwnChildCommands))
            Assert.Equal("update_in_progress", UpdateMarkerCommandGate.Evaluate(c, dir, true, Id));                  // never a broad bypass: even with the right id
    }

    [Fact]
    public void H1_child_process_path_the_migrate_steps_real_arguments_pass_the_gate_with_the_update_id_and_are_refused_without()
    {
        Open();
        var system = new UpdateDbTarget("system", UpdateTargetKind.System, "hasm_system", null, null);
        var company = new UpdateDbTarget("c", UpdateTargetKind.Company, "hasm_c", Guid.NewGuid(), "rt");
        foreach (var t in new[] { system, company })
        {
            var args = UpdateToolMigrator.ArgumentsFor(t);
            Assert.Null(UpdateMarkerCommandGate.Evaluate(args[0], dir, true, Id));
            Assert.Equal("update_in_progress", UpdateMarkerCommandGate.Evaluate(args[0], dir, true, null));
        }
    }

    [Fact]
    public async Task H1_the_started_child_receives_this_updates_id_and_never_an_inherited_proof()
    {
        if (OperatingSystem.IsWindows()) return;
        var script = Path.Combine(dir, "tool.sh"); var outFile = Path.Combine(dir, "env.txt");
        File.WriteAllText(script, $"#!/bin/sh\nprintf '%s' \"$Hasm__Update__ChildOf\" > '{outFile}'\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Environment.SetEnvironmentVariable("Hasm__Update__ChildOf", "inherited-proof");
        try
        {
            Assert.Equal(0, await UpdateToolMigrator.RunToolForExitCodeAsync(script, [], TimeSpan.FromSeconds(30), default));
            Assert.Equal("", File.ReadAllText(outFile));                                                                    // the inherited value is stripped (health/trial children never carry a proof)
            var ctx = new UpdateRunContext(Id, dir, dir, "", new UpdateTrust(1, []), null, "linux-x64", "1.0.0");
            var m = new UpdateToolMigrator(_ => script);
            await m.MigrateAsync(ctx, new UpdateDbTarget("system", UpdateTargetKind.System, "x", null, null), default);
            Assert.Equal(Id, File.ReadAllText(outFile));
        }
        finally { Environment.SetEnvironmentVariable("Hasm__Update__ChildOf", null); }
    }

    // ---- M1
    [Fact]
    public void M1_an_update_command_must_use_the_configured_state_directory()
    {
        foreach (var c in UpdateMarkerCommandGate.StateDirCommands)
        {
            Assert.Null(UpdateMarkerCommandGate.Evaluate(c, dir, true, null, dir));
            Assert.Null(UpdateMarkerCommandGate.Evaluate(c, dir, true, null, dir + Path.DirectorySeparatorChar));        // trailing separator is the same directory
            Assert.Equal("update_state_dir_mismatch", UpdateMarkerCommandGate.Evaluate(c, dir, true, null, Path.Combine(dir, "other")));
            Assert.Equal("update_state_dir_mismatch", UpdateMarkerCommandGate.Evaluate(c, dir, false, null, Path.Combine(dir, "other")));
            Assert.Equal("update_state_dir_not_configured", UpdateMarkerCommandGate.Evaluate(c, null, true, null, dir));
            Assert.Null(UpdateMarkerCommandGate.Evaluate(c, null, false, null, dir));
        }
        Assert.Null(UpdateMarkerCommandGate.Evaluate("backup-run", dir, true, null, Path.Combine(dir, "other")));        // only the update commands carry --state-dir
        var program = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Admin", "Program.cs"));
        Assert.Contains("UpdateForwardResume.Parse(args)?.StateDir", program); Assert.Contains("UpdateCommitRelease.Parse(args)?.StateDir", program);
        Assert.Contains("configuration[UpdateMarkerCommandGate.ChildOfKey], commandStateDir)", program);
    }

    // ---- M2
    [Fact]
    public void M2_the_candidate_is_the_signed_manifest_a_tampered_or_foreign_one_is_refused()
    {
        var (kid, key, pem) = UpdateSigningKeys.Generate();
        var installed = new UpdateTrust(1, [new TrustedUpdateKey(kid, pem, UpdateKeyStatus.Active)]);
        var (m, sig) = SignedManifest(kid, key, new UpdateManifestTrust(2, [.. installed.Entries]));
        UpdateCandidateTrustFile.Write(dir, Id, m, sig);
        Assert.Equal(2, UpdateCandidateTrustFile.Read(dir, Id, installed)!.Version);
        // tamper: ADD an Active key to the stored manifest, keep the old signature
        var (evilId, evilKeyObj, evilPem) = UpdateSigningKeys.Generate(); evilKeyObj.Dispose();
        var evil = new UpdateManifestTrust(2, [.. installed.Entries, new TrustedUpdateKey(evilId, evilPem, UpdateKeyStatus.Active)]);
        var (evilManifest, _) = SignedManifest(kid, key, evil);
        File.WriteAllBytes(Path.Combine(dir, UpdateCandidateTrustFile.NameFor(Id)), evilManifest);
        Assert.ThrowsAny<UpdatePackageException>(() => UpdateCandidateTrustFile.Read(dir, Id, installed));
        // a manifest signed by a key the INSTALLED list does not trust
        var (k2, key2, _) = UpdateSigningKeys.Generate();
        var (fm, fs) = SignedManifest(k2, key2, evil);
        UpdateCandidateTrustFile.Write(dir, Id, fm, fs);
        Assert.ThrowsAny<UpdatePackageException>(() => UpdateCandidateTrustFile.Read(dir, Id, installed));
        // one of the two files missing is a refusal, not "no candidate"
        File.Delete(Path.Combine(dir, UpdateCandidateTrustFile.SignatureNameFor(Id)));
        Assert.Equal("trust_list_invalid", Assert.Throws<UpdatePackageException>(() => UpdateCandidateTrustFile.Read(dir, Id, installed)).Code);
        UpdateCandidateTrustFile.Delete(dir, Id);
        Assert.Null(UpdateCandidateTrustFile.Read(dir, Id, installed));
    }

    // ---- L4
    [Fact]
    public void L4_migrate_database_is_refused_before_anything_is_read_unless_the_switch_is_on_and_ready()
    {
        var program = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Admin", "Program.cs"));
        var g = program.IndexOf("if ((command == \"migrate-database\" || trialAuditVerify is not null) && !updateGate.Wire)", StringComparison.Ordinal);
        Assert.True(g > 0);
        Assert.True(g < program.IndexOf("case \"migrate-database\":", StringComparison.Ordinal));      // before any database option or connection is used
        Assert.True(g < program.IndexOf("case \"audit-verify\" when trialAuditVerify is not null:", StringComparison.Ordinal));      // C08: the trial audit verification is inert with the switch off, like the trial migration
    }

    // ---- N2 / N3
    [Fact]
    public async Task N2_N3_a_genuinely_signed_manifest_of_another_version_is_refused_with_its_code_and_audited()
    {
        var state = Path.Combine(dir, "n2"); Directory.CreateDirectory(state);
        var journal = new UpdateApplyJournal(state);
        journal.Append("begin", UpdateJournalPhase.Begin, $"id={Id};from=1.0.0");
        journal.Append("install", UpdateJournalPhase.Intent, "existed=0;version=1.3.0");          // this update installed 1.3.0; the signed manifest below says 1.2.0
        var (kid, key, pem) = UpdateSigningKeys.Generate();
        var tf = Path.Combine(dir, "n2-trust.json");
        File.WriteAllBytes(tf, UpdateCandidateTrustFile.Serialize(new UpdateManifestTrust(1, [new TrustedUpdateKey(kid, pem, UpdateKeyStatus.Active)])));
        var (m, sig) = SignedManifest(kid, key, new UpdateManifestTrust(2, [new TrustedUpdateKey(kid, pem, UpdateKeyStatus.Active)]));
        UpdateCandidateTrustFile.Write(state, Id, m, sig);
        var audit = new RecordingAudit();
        var (ports, code) = await UpdateCommitWiring.TryBuildAsync(state, tf, audit, "admin");
        Assert.Null(ports); Assert.Equal("manifest_not_this_update", code);
        var ev = Assert.Single(audit.Events);
        Assert.Equal(UpdateAuditEvents.UpdateRefused, ev.Type); Assert.Contains("code=manifest_not_this_update", ev.Detail); Assert.Contains("by=admin", ev.Detail);
        // the matching version passes
        journal.Append("install", UpdateJournalPhase.Intent, "existed=0;version=1.2.0");
        Assert.NotNull((await UpdateCommitWiring.TryBuildAsync(state, tf, null, "admin")).Ports);
    }

    [Fact]
    public async Task R1_N2_the_install_intent_binds_the_manifest_build_id_a_different_signed_manifest_of_the_same_version_is_refused()
    {
        var state = Path.Combine(dir, "n2b"); Directory.CreateDirectory(state);
        var journal = new UpdateApplyJournal(state);
        journal.Append("begin", UpdateJournalPhase.Begin, $"id={Id};from=1.0.0");
        var (kid, key, pem) = UpdateSigningKeys.Generate();
        var tf = Path.Combine(dir, "n2b-trust.json");
        File.WriteAllBytes(tf, UpdateCandidateTrustFile.Serialize(new UpdateManifestTrust(1, [new TrustedUpdateKey(kid, pem, UpdateKeyStatus.Active)])));
        var (m, sig) = SignedManifest(kid, key, new UpdateManifestTrust(2, [new TrustedUpdateKey(kid, pem, UpdateKeyStatus.Active)]));     // version 1.2.0, build id "b1"
        UpdateCandidateTrustFile.Write(state, Id, m, sig);
        // the intent of ANOTHER build of the same version: refused
        journal.Append("install", UpdateJournalPhase.Intent, $"existed=0;version=1.2.0;build={UpdateCommitWiring.BuildDigest("other-build")}");
        Assert.Equal("manifest_not_this_update", (await UpdateCommitWiring.TryBuildAsync(state, tf, null, "admin")).RefusalCode);
        // the intent of THIS build passes
        journal.Append("install", UpdateJournalPhase.Intent, $"existed=0;version=1.2.0;build={UpdateCommitWiring.BuildDigest("b1")}");
        Assert.NotNull((await UpdateCommitWiring.TryBuildAsync(state, tf, null, "admin")).Ports);
        Assert.Equal(64, UpdateCommitWiring.BuildDigest("b1").Length); Assert.DoesNotContain("b1", UpdateCommitWiring.BuildDigest("b1"));
        // the rollback of the install step still recognises the extended intent (it only deletes a folder carrying this update's marker)
        Assert.Matches(new System.Text.RegularExpressions.Regex(@"^existed=0;version=(\d{1,9}\.\d{1,9}\.\d{1,9})(;build=[0-9a-f]{64})?$"), $"existed=0;version=1.2.0;build={UpdateCommitWiring.BuildDigest("b1")}");
        Assert.Contains("(;build=[0-9a-f]{64})?$", File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Updates", "UpdateFileSteps.cs")));
    }

    [Fact]
    public async Task R2_a_missing_trust_configuration_and_an_empty_journal_are_the_same_audited_refusals_with_their_fixed_codes()
    {
        var state = Path.Combine(dir, "r2"); Directory.CreateDirectory(state);
        var audit = new RecordingAudit();
        var (p1, c1) = await UpdateCommitWiring.TryBuildAsync(state, null, audit, "admin");
        Assert.Null(p1); Assert.Equal("trust_file_not_configured", c1);
        var tf = Path.Combine(dir, "r2-trust.json");
        var (kid, _, pem) = UpdateSigningKeys.Generate();
        File.WriteAllBytes(tf, UpdateCandidateTrustFile.Serialize(new UpdateManifestTrust(1, [new TrustedUpdateKey(kid, pem, UpdateKeyStatus.Active)])));
        var (p2, c2) = await UpdateCommitWiring.TryBuildAsync(state, tf, audit, "admin");
        Assert.Null(p2); Assert.Equal("update_journal_empty", c2);
        Assert.Equal(2, audit.Events.Count);
        Assert.All(audit.Events, e => { Assert.Equal(UpdateAuditEvents.UpdateRefused, e.Type); Assert.StartsWith("command=update-commit;by=admin;code=", e.Detail); Assert.DoesNotContain(dir, e.Detail); });
    }

    [Fact]
    public async Task L4_an_unreadable_installed_trust_file_is_the_same_audited_fixed_code_refusal()
    {
        var state = Path.Combine(dir, "l4"); Directory.CreateDirectory(state);
        var journal = new UpdateApplyJournal(state);
        journal.Append("begin", UpdateJournalPhase.Begin, $"id={Id};from=1.0.0");
        var tfDir = Path.Combine(dir, "l4-trust-is-a-directory"); Directory.CreateDirectory(tfDir);       // reading it throws UnauthorizedAccessException / IOException
        var audit = new RecordingAudit();
        var (ports, code) = await UpdateCommitWiring.TryBuildAsync(state, tfDir, audit, "admin");
        Assert.Null(ports); Assert.Equal("trust_file_unreadable", code);
        var ev = Assert.Single(audit.Events); Assert.Contains("code=trust_file_unreadable", ev.Detail); Assert.DoesNotContain(dir, ev.Detail);
    }

    [Fact]
    public void L_c_only_the_trust_file_read_maps_to_trust_file_unreadable()
    {
        var src = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Updates", "UpdateCommitWiring.cs"));
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(src, "TrustFileUnreadable\\)").Count);                                        // thrown at exactly one place
        Assert.Contains("when (ex is UpdatePackageException or UpdateApplyException or UpdateJournalException)", src);                          // no blanket IOException mapping in TryBuildAsync
    }

    private sealed class RecordingAudit : IUpdateAuditWriter
    {
        public List<(short Type, string Detail)> Events { get; } = [];
        public Task WriteAsync(short eventType, string detail, CancellationToken ct) { Events.Add((eventType, detail)); return Task.CompletedTask; }
    }

    // ---- M3
    [Fact]
    public void M3_a_refused_window_lock_is_audited_as_refused_not_rolled_back()
    {
        Assert.Contains(UpdateWindowLockSteps.AcquireName, UpdateApplyCommands.BeforeCopies);
        Assert.Contains(UpdatePreflightSteps.Name, UpdateApplyCommands.BeforeCopies);
        Assert.DoesNotContain(UpdateWindowLockSteps.ReleaseName, UpdateApplyCommands.BeforeCopies);
    }

    // ---- L1
    [Fact]
    public async Task L1_a_company_target_without_an_id_fails_the_audit_proof_closed_without_running_the_tool()
    {
        var calls = 0;
        var a = new UpdateHealthProofsAdapter(new Tool(() => calls++), new Keys(), _ => true);
        var ctx = new UpdateRunContext(Id, dir, dir, "", new UpdateTrust(1, []), null, "linux-x64", "1.0.0");
        var p = await a.AuditHeadsAsync(ctx, [new("s", UpdateTargetKind.System, "s", null, null), new("c", UpdateTargetKind.Company, "c", null, "rt")], default);
        Assert.Equal("health_audit_unavailable", p.Code); Assert.Equal(0, calls);
    }
    private sealed class Tool(Action hit) : IUpdateToolRunner { public Task<int> RunAsync(UpdateRunContext c, IReadOnlyList<string> a, CancellationToken ct) { hit(); return Task.FromResult(0); } }
    private sealed class Keys : IUpdateStoredKeyIds { public Task<IReadOnlyList<string>?> ReadAsync(IReadOnlyList<UpdateDbTarget> t, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>?>([]); }

    // ---- L2
    [Fact]
    public async Task L2_new_candidate_and_trust_files_are_owner_only_and_a_replacement_keeps_the_mode_of_the_file_it_replaces()
    {
        if (OperatingSystem.IsWindows()) return;
        var (kid, key, pem) = UpdateSigningKeys.Generate();
        var (m, sig) = SignedManifest(kid, key, new UpdateManifestTrust(1, [new TrustedUpdateKey(kid, pem, UpdateKeyStatus.Active)]));
        UpdateCandidateTrustFile.Write(dir, Id, m, sig);
        var owner = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        Assert.Equal(owner, File.GetUnixFileMode(Path.Combine(dir, UpdateCandidateTrustFile.NameFor(Id))));
        Assert.Equal(owner, File.GetUnixFileMode(Path.Combine(dir, UpdateCandidateTrustFile.SignatureNameFor(Id))));
        var trust = Path.Combine(dir, "trust.json");
        var inst = new UpdateFileTrustInstaller(trust);
        await inst.InstallAsync(new UpdateTrust(1, [new TrustedUpdateKey(kid, pem, UpdateKeyStatus.Active)]), default);
        Assert.Equal(owner, File.GetUnixFileMode(trust));                                                                // new file: owner-only
        File.SetUnixFileMode(trust, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);   // the installer made it readable for the service account
        await inst.InstallAsync(new UpdateTrust(2, [new TrustedUpdateKey(kid, pem, UpdateKeyStatus.Active)]), default);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead, File.GetUnixFileMode(trust));
    }

    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d!.FullName;
    }
}
