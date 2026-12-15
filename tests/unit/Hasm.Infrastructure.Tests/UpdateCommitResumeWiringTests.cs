using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C11/C12/C13: dispatch gating, the candidate trust file, the atomic idempotent trust installer, the commit ports.</summary>
public sealed class UpdateCommitResumeWiringTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "hasm-cw-" + Guid.NewGuid().ToString("N"));
    private const string Id = "0123456789abcdef0123456789abcdef";
    public UpdateCommitResumeWiringTests() => Directory.CreateDirectory(root);
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private static readonly Dictionary<string, string> Pems = [];
    private static string Name(int n) { var k = Pems.Keys.OrderBy(x => x, StringComparer.Ordinal).ElementAtOrDefault(n); if (k is not null) return k; var (id, key, pem) = UpdateSigningKeys.Generate(); key.Dispose(); Pems[id] = pem; return id; }

    /// <summary>A valid trust list of <paramref name="count"/> real generated keys (the first <paramref name="active"/> Active, the rest Retired).</summary>
    private static UpdateManifestTrust Trust(int version, int count = 1, int active = 1)
    {
        while (Pems.Count < count) Name(Pems.Count);
        var ids = Pems.Keys.OrderBy(x => x, StringComparer.Ordinal).Take(count).ToList();
        return new UpdateManifestTrust(version, ids.Select((id, i) => new TrustedUpdateKey(id, Pems[id], i < active ? UpdateKeyStatus.Active : UpdateKeyStatus.Retired, i < active ? null : DateTimeOffset.UnixEpoch)).ToList());
    }

    [Fact]
    public void The_candidate_trust_list_round_trips_through_the_state_file_and_is_deleted_with_the_stage_compensation()
    {
        var t = Trust(2, 2, 1);
        UpdateCandidateTrustFile.Write(root, Id, t);
        var back = UpdateCandidateTrustFile.Read(root, Id)!;
        Assert.Equal(2, back.Version);
        Assert.Equal(t.Keys.Select(k => (k.KeyId, k.Status)).OrderBy(x => x.KeyId), back.Entries.Select(k => (k.KeyId, k.Status)).OrderBy(x => x.KeyId));
        Assert.Null(UpdateCandidateTrustFile.Read(root, "fedcba9876543210fedcba9876543210"));
        UpdateCandidateTrustFile.Delete(root, Id);
        Assert.Null(UpdateCandidateTrustFile.Read(root, Id));
        Assert.Throws<UpdateApplyException>(() => UpdateCandidateTrustFile.Read(root, "../escape"));
    }

    [Fact]
    public async Task The_installer_replaces_atomically_leaves_no_temporary_file_and_an_identical_list_is_not_rewritten()
    {
        var path = Path.Combine(root, "trust.json");
        var old = new UpdateTrust(1, Trust(1).Keys);
        var next = new UpdateTrust(2, Trust(2, 2, 2).Keys);
        var installer = new UpdateFileTrustInstaller(path);
        await installer.InstallAsync(old, default);
        Assert.Equal(1, UpdateTrust.Parse(File.ReadAllBytes(path)).Version);
        await installer.InstallAsync(next, default);
        Assert.Equal(2, UpdateTrust.Parse(File.ReadAllBytes(path)).Version);
        Assert.Equal([path], Directory.GetFiles(root, "*", SearchOption.TopDirectoryOnly).Where(f => Path.GetFileName(f).Contains("trust.json")).ToArray());       // no .tmp left over
        File.SetLastWriteTimeUtc(path, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await installer.InstallAsync(next, default);                                                                                     // idempotent re-run
        Assert.Equal(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public async Task A_failed_write_leaves_the_installed_trust_list_unchanged()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;                          // directory permissions do not bind root
        var dir = Path.Combine(root, "ro"); Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "trust.json");
        var old = new UpdateTrust(1, Trust(1).Keys);
        await new UpdateFileTrustInstaller(path).InstallAsync(old, default);
        var before = File.ReadAllBytes(path);
        File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try { await Assert.ThrowsAnyAsync<Exception>(() => new UpdateFileTrustInstaller(path).InstallAsync(new UpdateTrust(2, Trust(2).Keys), default)); }
        finally { File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void The_commit_ports_need_the_trust_file_and_read_the_candidate_by_the_journals_update_id()
    {
        var state = Path.Combine(root, "state"); Directory.CreateDirectory(state);
        new UpdateApplyJournal(state).Append("begin", UpdateJournalPhase.Begin, $"id={Id};from=1.0.0");
        var trustFile = Path.Combine(root, "trust.json");
        File.WriteAllBytes(trustFile, UpdateCandidateTrustFile.Serialize(Trust(1)));
        Assert.Equal("trust_file_not_configured", Assert.Throws<UpdateApplyException>(() => UpdateCommitWiring.Build(state, null, null)).Code);
        Assert.Equal("trust_file_not_configured", Assert.Throws<UpdateApplyException>(() => UpdateCommitWiring.Build(state, "relative.json", null)).Code);
        Assert.Null(UpdateCommitWiring.Build(state, trustFile, null).Candidate);                              // a package that carried no staged list
        UpdateCandidateTrustFile.Write(state, Id, Trust(2));
        var ports = UpdateCommitWiring.Build(state, trustFile, null);
        Assert.Equal(1, ports.Installed.Version); Assert.Equal(2, ports.Candidate!.Version);
        Assert.IsType<UpdateFileTrustInstaller>(ports.TrustInstaller);
    }

    [Fact]
    public void C11_C12_the_three_commands_refuse_update_apply_not_wired_with_null_ports_and_change_nothing()
    {
        var state = Path.Combine(root, "s2");                                                                  // never created
        foreach (var args in new[] { new[] { "update-resume", "--state-dir", state, "--install-dir", Path.Combine(root, "i") }, ["update-commit", "--state-dir", state, "--operator", "admin"], ["update-release", "--state-dir", state, "--operator", "admin"] })
        {
            var e = new StringWriter();
            var rc = args[0] switch
            {
                "update-resume" => UpdateForwardResume.Run(args, TextWriter.Null, e, null),
                "update-commit" => UpdateCommitRelease.RunCommit(args, TextWriter.Null, e, null),
                _ => UpdateCommitRelease.RunRelease(args, TextWriter.Null, e, null),
            };
            Assert.Equal(1, rc); Assert.Contains("update_apply_not_wired", e.ToString());
        }
        Assert.False(Directory.Exists(state));
        var program = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Admin", "Program.cs"));
        // reachability: the switch-off block with ports: null precedes the wired path, and the wired path needs the readiness gate
        Assert.True(program.IndexOf("UpdateResumeCommand.Run(args, Console.Out, Console.Error, ports: null)", StringComparison.Ordinal) < program.IndexOf("if (updateWired) return await UpdateCommandAsync", StringComparison.Ordinal));
        Assert.Contains("var updateOwnCommand = command is \"update-apply\" or \"update-rollback\" or \"update-resume\" or \"update-commit\" or \"update-release\"", program);
        foreach (var c in new[] { "update-resume", "update-commit", "update-release" }) { Assert.Contains(c, UpdateOpenMarkerGuard.UpdateOwn.Keys); Assert.Contains(c, Hasm.Infrastructure.Approvals.ApprovalRouting.AdminCommands.Keys); }
    }

    [Fact]
    public void C12_the_commit_and_release_dispatch_proves_the_named_operator_before_building_any_port()
    {
        var program = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Admin", "Program.cs"));
        var block = program[program.IndexOf("if (args[0] is \"update-commit\" or \"update-release\")", StringComparison.Ordinal)..];
        block = block[..block.IndexOf("CLOUD-OPS-1 C03/C04", StringComparison.Ordinal)];
        Assert.True(block.IndexOf("ProveAsync(named.Operator", StringComparison.Ordinal) < block.IndexOf("UpdateCommitWiring.Build", StringComparison.Ordinal));
        Assert.True(block.IndexOf("ProveAsync(named.Operator", StringComparison.Ordinal) < block.IndexOf("new UpdateReleasePorts", StringComparison.Ordinal));
        Assert.Contains("if (who is null)", block);
    }

    [Fact]
    public void C13_the_release_archives_by_rename_and_the_previous_version_folder_is_never_deleted_by_it()
    {
        var src = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Infrastructure", "Updates", "UpdateCommitRelease.cs"));
        var release = src[src.IndexOf("public static async Task ReleaseAsync", StringComparison.Ordinal)..];
        Assert.Contains("File.Move(journal.FilePath, archive)", release);
        Assert.DoesNotContain("versions", release);                                                           // previous-version deletion stays deferred (owner retention decision)
        Assert.DoesNotContain("Directory.Delete", release); Assert.DoesNotContain("DeleteTree", release);
        Assert.DoesNotContain("File.Delete(journal", release);
    }

    private static string RepositoryRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
