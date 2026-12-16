using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.Installer;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C22 (initial settings and rollback) and C25 (safe uninstall) over fakes. Nothing here ran on Windows: real ACLs, service control and file locking are NATIVE-PENDING.</summary>
public sealed class InstallerOps1CTests
{
    private static readonly InstallLayout Layout = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;

    private static InstallSettingsRequest Req(Func<InstallSettingsRequest, InstallSettingsRequest>? edit = null)
    {
        var r = new InstallSettingsRequest(["Hasm.Example.com"], "0.0.0.0", 7241, "hasm.example.com", false, "db.example.com", 5432, "hasm_system", "VerifyFull", null);
        return edit is null ? r : edit(r);
    }

    private static IReadOnlyList<PreflightCheck> Passing() =>
        [new("configuration", PreflightStatus.Pass, "configuration_valid"), new("reachability", PreflightStatus.Pass, "reachable"), new("server_version", PreflightStatus.Pass, "version_ok"), new("tls", PreflightStatus.Pass, "tls_encrypted"),
         new("admin_privileges", PreflightStatus.Pass, "admin_ok"), new("role_admin_privileges", PreflightStatus.Warn, "role_admin_not_configured"), new("system_database", PreflightStatus.Pass, "database_empty")];

    private sealed class Files : IInstallConfigFiles
    {
        public readonly Dictionary<string, byte[]> Store = new(StringComparer.OrdinalIgnoreCase);
        public bool FailRead, CorruptWrite, FailDelete, ThrowAfterCreate, ThrowUnknown, RaceForeign;
        public int ExistsCalls;
        public readonly List<string> Log = [];
        public bool Exists(string p) { ExistsCalls++; var r = Store.ContainsKey(p); if (RaceForeign && ExistsCalls == 1) Store[p] = [9, 9, 9]; return r; }      // RaceForeign: a foreign file appears right AFTER the pre-check answered "absent"
        public InstallCreateOutcome CreateNew(string p, byte[] b)
        {
            if (Store.ContainsKey(p)) return InstallCreateOutcome.AlreadyExisted;
            if (ThrowUnknown) throw new IOException("unknown failure");
            Store[p] = CorruptWrite ? [.. b.Take(b.Length - 3)] : b; Log.Add("create");
            if (ThrowAfterCreate) throw new InstallPartialCreateException("disk full");
            return InstallCreateOutcome.Created;
        }
        public byte[]? ReadAll(string p) => FailRead ? throw new IOException("read") : Store.GetValueOrDefault(p);
        public void Delete(string p) { if (FailDelete) throw new IOException("delete"); Store.Remove(p); Log.Add("delete"); }
    }

    // ---- C22
    [Fact]
    public void The_settings_carry_the_strict_hosts_https_store_certificate_validated_database_transport_and_pass_the_content_guard()
    {
        var r = InstallSettingsBuilder.Build(Layout, Req());
        Assert.True(r.Ok, r.Code); Assert.Null(SettingsContentGuard.Check(r.Bytes));
        using var doc = JsonDocument.Parse(r.Bytes!);
        var root = doc.RootElement;
        Assert.Equal("hasm.example.com;localhost", root.GetProperty("AllowedHosts").GetString());               // exact names, lower-cased, localhost added, never a wildcard
        Assert.Equal("VerifyFull", root.GetProperty("Hasm").GetProperty("Database").GetProperty("SslMode").GetString());
        Assert.True(root.GetProperty("Hasm").GetProperty("Hosting").GetProperty("StrictProduction").GetBoolean());
        Assert.Equal(Layout.LogsDir, root.GetProperty("Hasm").GetProperty("Service").GetProperty("LogDirectory").GetString());
        var ep = root.GetProperty("Kestrel").GetProperty("Endpoints").GetProperty("Https");
        Assert.Equal("https://0.0.0.0:7241", ep.GetProperty("Url").GetString()); Assert.Equal("hasm.example.com", ep.GetProperty("Certificate").GetProperty("Subject").GetString());
        var text = Encoding.UTF8.GetString(r.Bytes!);
        foreach (var forbidden in new[] { "AllowInsecureTransport", "Password", "Overprivileged", "AllowInsecureFilePermissions", "UnencryptedDevTestOnly", "AllowRemoteHost" }) Assert.DoesNotContain(forbidden, text, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("*", "server_host_invalid")]
    [InlineData("0.0.0.0", "server_host_invalid")]
    [InlineData("[::]", "server_host_invalid")]
    [InlineData("host.example.com:8443", "server_host_invalid")]
    [InlineData("https://host.example.com", "server_host_invalid")]
    [InlineData("a b", "server_host_invalid")]
    [InlineData("", "server_host_invalid")]
    public void A_wildcard_or_malformed_server_name_is_refused(string host, string code) => Assert.Equal(code, InstallSettingsBuilder.Build(Layout, Req(r => r with { ServerHostNames = [host] })).Code);

    [Fact]
    public void Missing_or_unsafe_inputs_are_refused_with_stable_codes()
    {
        string? Code(Func<InstallSettingsRequest, InstallSettingsRequest> e) => InstallSettingsBuilder.Build(Layout, Req(e)).Code;
        Assert.Equal("server_host_required", Code(r => r with { ServerHostNames = [] }));
        Assert.Equal("https_port_invalid", Code(r => r with { HttpsPort = 0 }));
        Assert.Equal("bind_host_invalid", Code(r => r with { BindHost = "http://x" }));
        Assert.Equal("certificate_pfx_needs_key_custody", Code(r => r with { CertificateIsPfxFile = true }));
        Assert.Equal("certificate_subject_required", Code(r => r with { CertificateSubject = " " }));
        Assert.Equal("database_host_invalid", Code(r => r with { DatabaseHost = "" }));
        Assert.Equal("database_name_invalid", Code(r => r with { SystemDatabaseName = "bad name;drop" }));
        foreach (var mode in new[] { "Require", "Prefer", "Disable", "verifyfull", "" }) Assert.Equal("tls_validation_required", Code(r => r with { SslMode = mode }));
        Assert.Equal("ssl_root_certificate_invalid", Code(r => r with { SslRootCertificate = @"..\..\x.pem" }));
        Assert.True(InstallSettingsBuilder.Build(Layout, Req(r => r with { SslMode = "VerifyCA", SslRootCertificate = Layout.ConfigDir + @"\ca.pem" })).Ok);
    }

    [Fact]
    public void A_fresh_install_writes_the_file_once_after_a_passing_preflight_and_never_overwrites()
    {
        var f = new Files();
        var ok = InstallConfigurator.Apply(Layout, Req(), Passing(), f);
        Assert.True(ok.Ok); Assert.Equal(Layout.ConfigDir + @"\hasm.settings.json", ok.CreatedPath); Assert.Single(f.Store);
        var again = InstallConfigurator.Apply(Layout, Req(), Passing(), f);
        Assert.False(again.Ok); Assert.Equal("settings_exists", again.Code); Assert.Single(f.Store); Assert.Equal(["create"], f.Log);          // the first run's file is untouched
    }

    [Fact]
    public void A_failed_or_unverified_preflight_and_a_non_validated_transport_write_nothing()
    {
        var f = new Files();
        var failed = Passing().Select(c => c.Id == "reachability" ? c with { Status = PreflightStatus.Fail, Code = "unreachable" } : c).ToList();
        Assert.Equal("preflight_not_passed", InstallConfigurator.Apply(Layout, Req(), failed, f).Code);
        var warnTls = Passing().Select(c => c.Id == "tls" ? c with { Status = PreflightStatus.Warn } : c).ToList();
        Assert.Equal("preflight_tls_not_verified", InstallConfigurator.Apply(Layout, Req(), warnTls, f).Code);
        Assert.Equal("preflight_not_passed", InstallConfigurator.Apply(Layout, Req(), [], f).Code);
        Assert.Equal("tls_validation_required", InstallConfigurator.Apply(Layout, Req(r => r with { SslMode = "Require" }), Passing(), f).Code);
        Assert.Empty(f.Store); Assert.Empty(f.Log);
    }

    [Fact]
    public void A_failure_after_the_file_was_created_removes_exactly_that_file_and_a_failing_removal_is_reported_not_hidden()
    {
        var corrupt = new Files { CorruptWrite = true };
        var r1 = InstallConfigurator.Apply(Layout, Req(), Passing(), corrupt);
        Assert.False(r1.Ok); Assert.Equal("settings_verify_failed", r1.Code); Assert.Empty(corrupt.Store); Assert.Equal(["create", "delete"], corrupt.Log);
        var unreadable = new Files { FailRead = true };
        Assert.Equal("settings_verify_failed", InstallConfigurator.Apply(Layout, Req(), Passing(), unreadable).Code); Assert.Empty(unreadable.Store);
        var stuck = new Files { CorruptWrite = true, FailDelete = true };
        var r3 = InstallConfigurator.Apply(Layout, Req(), Passing(), stuck);
        Assert.Equal("settings_verify_failed_rollback_failed", r3.Code); Assert.Equal(Layout.ConfigDir + @"\hasm.settings.json", r3.CreatedPath);           // the leftover is named so the operator knows
        // a stranger's file is never deleted: the create-new refusal happens before anything is created
        var foreign = new Files(); foreign.Store[Layout.ConfigDir + @"\hasm.settings.json"] = [1, 2, 3];
        Assert.Equal("settings_exists", InstallConfigurator.Apply(Layout, Req(), Passing(), foreign).Code); Assert.Equal([(byte)1, 2, 3], foreign.Store.Values.Single());
    }

    [Fact]
    public void L1_an_exception_after_the_file_was_created_removes_it_and_one_without_creation_removes_nothing()
    {
        var f = new Files { ThrowAfterCreate = true };
        var r = InstallConfigurator.Apply(Layout, Req(), Passing(), f);
        Assert.Equal("settings_write_failed", r.Code); Assert.Empty(f.Store); Assert.Equal(["create", "delete"], f.Log);
        var stuck = new Files { ThrowAfterCreate = true, FailDelete = true };
        Assert.Equal("settings_write_failed_rollback_failed", InstallConfigurator.Apply(Layout, Req(), Passing(), stuck).Code);
    }

    [Fact]
    public void M1_a_foreign_file_that_appears_between_the_check_and_the_create_is_never_deleted()
    {
        var f = new Files { RaceForeign = true };
        var r = InstallConfigurator.Apply(Layout, Req(), Passing(), f);
        Assert.Equal("settings_exists", r.Code); Assert.Equal([(byte)9, 9, 9], f.Store.Values.Single()); Assert.DoesNotContain("delete", f.Log);
        // an unknown failure with a file present (ownership not proven): kept and reported with its path
        var g = new Files { ThrowUnknown = true, RaceForeign = true };
        g.ExistsCalls = 1;                                      // the pre-check passes (absent), then the foreign file exists when the unknown failure is investigated
        g.Store[Layout.ConfigDir + @"\hasm.settings.json"] = [7];
        var gr = InstallConfigurator.Apply(Layout, Req(), Passing(), g);
        Assert.Equal("settings_exists", gr.Code); Assert.Equal([(byte)7], g.Store.Values.Single());
        // unknown failure, file visible only afterwards: never deleted, named
        var h = new HookFiles();
        var hr = InstallConfigurator.Apply(Layout, Req(), Passing(), h);
        Assert.Equal("settings_write_failed_rollback_failed", hr.Code); Assert.Equal(Layout.ConfigDir + @"\hasm.settings.json", hr.CreatedPath); Assert.Single(h.Store); Assert.False(h.Deleted);
    }

    private sealed class HookFiles : IInstallConfigFiles
    {
        public readonly Dictionary<string, byte[]> Store = new(StringComparer.OrdinalIgnoreCase); public bool Deleted; private int calls;
        public bool Exists(string p) => ++calls > 1 && Store.ContainsKey(p);
        public InstallCreateOutcome CreateNew(string p, byte[] b) { Store[p] = [5]; throw new IOException("unknown (a foreign process may have created it)"); }
        public byte[]? ReadAll(string p) => null;
        public void Delete(string p) { Deleted = true; Store.Remove(p); }
    }

    [Fact]
    public void L2_a_denied_rollback_removal_reports_the_left_over_file()
    {
        var f = new Files(); f.Store[@"C:\elsewhere\x.json"] = [1];
        var r = InstallConfigurator.Rollback(Layout, f, @"C:\elsewhere\x.json", "settings_verify_failed");
        Assert.Equal("settings_verify_failed_rollback_failed", r.Code); Assert.Equal(@"C:\elsewhere\x.json", r.CreatedPath); Assert.Single(f.Store);
    }

    [Theory]
    [InlineData("*.example.com")]
    [InlineData("*.")]
    public void L5_a_subdomain_wildcard_is_refused_too(string host) => Assert.Equal("server_host_invalid", InstallSettingsBuilder.Build(Layout, Req(r => r with { ServerHostNames = [host] })).Code);

    [Fact]
    public void L3_the_executor_re_probes_reparse_facts_and_refuses_a_junction_introduced_after_planning()
    {
        var (fs, entries) = ProgramTreeWithSentinels();
        var plan = UninstallPlanner.Build(Layout, entries, false);
        fs.ReparseAt = Layout.ProgramRoot + @"\backend\lib\a.dll";
        var res = UninstallExecutor.Run(Layout, plan, fs);
        Assert.Equal("uninstall_recheck_refused", res.Code); Assert.Contains(Layout.ProgramRoot + @"\backend\lib\a.dll", fs.Files);
    }

    [Fact]
    public void L_b_an_ancestor_junction_or_an_unknown_fact_at_execution_refuses_and_removes_nothing_further()
    {
        foreach (var mode in new[] { "ancestor", "null" })
        {
            var (fs, entries) = ProgramTreeWithSentinels();
            var plan = UninstallPlanner.Build(Layout, entries, false);
            var target = Layout.ProgramRoot + @"\backend\lib\a.dll";
            if (mode == "ancestor") fs.AncestorAt = target; else fs.NullAt = target;
            var res = UninstallExecutor.Run(Layout, plan, fs);
            Assert.Equal("uninstall_recheck_refused", res.Code); Assert.Contains(target, fs.Files);
            Assert.Equal(7, fs.Files.Count(f => !f.StartsWith(Layout.ProgramRoot, StringComparison.OrdinalIgnoreCase)));
        }
    }

    // ---- C25
    private sealed class Fs : IUninstallOps
    {
        public readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase), Dirs = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Log = [];
        public string? FailOn, ReparseAt, AncestorAt, NullAt;
        public (bool?, bool?) ProbeReparse(string p) => p == NullAt ? (null, false) : (p == ReparseAt, p == AncestorAt);
        public void StopService() => Log.Add("stop");
        public void UnregisterService() => Log.Add("unregister");
        public void DeleteFile(string p) { if (p == FailOn) throw new IOException("locked"); Files.Remove(p); Log.Add("f:" + p); }
        public void DeleteEmptyDirectory(string p) { if (Files.Any(f => f.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase)) || Dirs.Any(d => d.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase))) throw new IOException("not empty"); Dirs.Remove(p); Log.Add("d:" + p); }
    }

    private static (Fs Fs, List<ProgramEntry> Entries) ProgramTreeWithSentinels()
    {
        var fs = new Fs();
        string[] programDirs = [Layout.ProgramRoot, Layout.ProgramRoot + @"\backend", Layout.ProgramRoot + @"\backend\lib", Layout.ProgramRoot + @"\admin"];
        string[] programFiles = [Layout.ProgramRoot + @"\backend\Hasm.Api.exe", Layout.ProgramRoot + @"\backend\lib\a.dll", Layout.ProgramRoot + @"\admin\Hasm.Admin.exe", Layout.ProgramRoot + @"\manifest.json"];
        foreach (var d in programDirs) fs.Dirs.Add(d);
        foreach (var f in programFiles) fs.Files.Add(f);
        // sentinels in every preserved area (E11): the data, secrets, config, logs, a database file and recovery material
        foreach (var f in new[] { Layout.ConfigDir + @"\hasm.settings.json", Layout.SecretsDir + @"\keyring\k1", Layout.DataDir + @"\attachments\a.enc", Layout.DataDir + @"\pgdata\base\1", Layout.LogsDir + @"\api.log", Layout.ConfigDir + @"\license\entitlement.json", Layout.DataDir + @"\recovery\r.bin" }) fs.Files.Add(f);
        var entries = programDirs.Select(d => new ProgramEntry(d, true, false, false)).Concat(programFiles.Select(f => new ProgramEntry(f, false, false, false))).ToList();
        return (fs, entries);
    }

    [Fact]
    public void Uninstall_removes_the_program_tree_and_the_service_and_leaves_every_preserved_sentinel_byte_for_byte_in_place()
    {
        var (fs, entries) = ProgramTreeWithSentinels();
        var sentinels = fs.Files.Where(f => !f.StartsWith(Layout.ProgramRoot, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var plan = UninstallPlanner.Build(Layout, entries, serviceRegistered: true);
        Assert.True(plan.Ok, plan.Code);
        Assert.Equal(UninstallActionKind.StopService, plan.Actions[0].Kind); Assert.Equal(UninstallActionKind.UnregisterService, plan.Actions[1].Kind);
        var res = UninstallExecutor.Run(Layout, plan, fs);
        Assert.True(res.Ok, res.Code);
        Assert.Empty(fs.Files.Where(f => f.StartsWith(Layout.ProgramRoot, StringComparison.OrdinalIgnoreCase))); Assert.Empty(fs.Dirs);              // program tree gone, deepest directories first (a non-empty directory would have thrown)
        Assert.Equal(sentinels, fs.Files.OrderBy(x => x, StringComparer.Ordinal).ToList());                                                           // every sentinel survived
        Assert.Equal(4, plan.Preserved.Count); Assert.All(plan.Preserved, p => Assert.DoesNotContain(Layout.ProgramRoot, p));
        Assert.DoesNotContain(fs.Log, l => l.Contains(Layout.DataRoot, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_single_unsafe_entry_refuses_the_whole_plan_before_anything_is_touched()
    {
        var (fs, entries) = ProgramTreeWithSentinels();
        string[] bad = [Layout.DataDir + @"\attachments\a.enc", Layout.SecretsDir + @"\keyring\k1", Layout.ConfigDir, Layout.DataRoot, @"C:\Windows\x.dll"];
        foreach (var path in bad)
        {
            var plan = UninstallPlanner.Build(Layout, [.. entries, new ProgramEntry(path, false, false, false)], true);
            Assert.False(plan.Ok); Assert.Empty(plan.Actions); Assert.StartsWith("uninstall_refused_", plan.Code);
        }
        // a junction inside the program tree (it could point into data), a junction ancestor and unknown facts
        Assert.StartsWith("uninstall_refused_", UninstallPlanner.Build(Layout, [.. entries, new ProgramEntry(Layout.ProgramRoot + @"\link", true, true, false)], true).Code);
        Assert.StartsWith("uninstall_refused_", UninstallPlanner.Build(Layout, [.. entries, new ProgramEntry(Layout.ProgramRoot + @"\x", false, false, true)], true).Code);
        Assert.StartsWith("uninstall_refused_", UninstallPlanner.Build(Layout, [.. entries, new ProgramEntry(Layout.ProgramRoot + @"\y", null, false, false)], true).Code);
        Assert.Equal(11, fs.Files.Count); Assert.Empty(fs.Log);
        Assert.Equal("uninstall_refused_x", UninstallExecutor.Run(Layout, UninstallPlan.Refused("uninstall_refused_x"), fs).Code);
    }

    [Fact]
    public void A_failure_midway_stops_at_once_and_only_program_files_were_removed_the_executor_rechecks_every_path()
    {
        var (fs, entries) = ProgramTreeWithSentinels();
        fs.FailOn = Layout.ProgramRoot + @"\backend\lib\a.dll";
        var res = UninstallExecutor.Run(Layout, UninstallPlanner.Build(Layout, entries, false), fs);
        Assert.False(res.Ok); Assert.Equal("uninstall_step_failed", res.Code);
        Assert.Equal(7, fs.Files.Count(f => !f.StartsWith(Layout.ProgramRoot, StringComparison.OrdinalIgnoreCase)));                                    // all seven sentinels
        // a hand-built plan naming a preserved path is refused by the executor itself (defence in depth)
        var evil = new UninstallPlan(true, "uninstall_plan_ready", [new(UninstallActionKind.RemoveProgramFile, Layout.DataDir + @"\attachments\a.enc")], []);
        var fs2 = new Fs(); fs2.Files.Add(Layout.DataDir + @"\attachments\a.enc");
        Assert.Equal("uninstall_recheck_refused", UninstallExecutor.Run(Layout, evil, fs2).Code); Assert.Single(fs2.Files);
    }
}
