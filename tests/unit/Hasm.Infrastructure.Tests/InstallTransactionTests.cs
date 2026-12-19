using System.Text;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Transaction;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.5 install transaction (Q-L20, recovered from LW-M12 M-D P1 and reconciled): ordering, preservation decisions, refusals, idempotency, upgrade and repair. In-memory ports only; everything Windows-specific is NOT VERIFIED.</summary>
public sealed class InstallTransactionTests
{
    private static InstallResult Run(InstallWorld w, InstallRequest? r = null) => new InstallTransaction(w.Ports).Apply(r ?? w.Request());

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    [Fact]
    public void Fresh_install_creates_the_layout_in_the_designed_order_and_commits_markers_last()
    {
        var w = new InstallWorld();
        var res = Run(w);
        Assert.True(res.Success, res.Code + " at " + res.Step + " " + string.Join(",", res.Problems));
        Assert.Equal("installed", res.Code);
        foreach (var a in new[] { w.Layout.DataRoot, w.Layout.ConfigDir, w.Layout.SecretsDir, w.Layout.DataDir, w.Layout.LogsDir, w.Layout.ProgramRoot, w.Layout.ConfigDir + @"\license" }) Assert.True(w.Fs.Nodes.ContainsKey(a), a);
        Assert.True(w.Fs.Nodes.ContainsKey(w.Layout.ProgramRoot + @"\lib\deep\b.dll"));
        Assert.True(w.Services.Registered.Contains(w.Layout.ServiceName));

        var log = w.Fault.Log;
        var firstWrite = log.FindIndex(x => x.StartsWith("write "));
        var lastAcl = log.FindLastIndex(x => x.StartsWith("acl "));
        Assert.True(lastAcl < firstWrite, "every ACL is applied (and read back) before the first file is written");
        Assert.Equal("journal", log[0]);                                                  // the write-ahead intent precedes every mutation (Q-L30)
        var journalAt = log.LastIndexOf("journal");                                        // the install entry
        var markers = log.Select((x, i) => (x, i)).Where(t => t.x.EndsWith(PreservedSetMarker.FileName)).Select(t => t.i).ToList();
        Assert.Equal(3, markers.Count);
        Assert.All(markers, i => Assert.True(i > journalAt, "markers come after the journal entry"));
        Assert.Equal(log.Count - 3, markers[0]);   // the last three mutations of the whole run are the markers (the commit point)
        Assert.True(journalAt > log.FindIndex(x => x == "svc-register"));
    }

    [Fact]
    public void Markers_are_valid_for_the_journal_and_the_chain_verifies()
    {
        var w = new InstallWorld();
        Assert.True(Run(w).Success);
        Assert.Equal(2, w.Journal.List.Count);                                                                          // the write-ahead intent, then the install entry (Q-L30)
        Assert.Equal(InstallTransaction.IntentPayloadSha(w.Request()), w.Journal.List[0].PayloadSha256);
        Assert.True(InstallWorld.ChainValid(w.Journal.List));
        foreach (var area in new[] { LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data })
        {
            var parsed = PreservedSetMarker.Parse(w.Fs.Nodes[w.Layout.PathOf(area) + "\\" + PreservedSetMarker.FileName].Bytes);
            Assert.True(parsed.Ok, parsed.Code);
            Assert.True(InstallJournalChain.Verify(parsed.Marker!, new InstallJournalEvidence(parsed.Marker!.SetId, w.Journal.List.Where(e => e.Sequence >= parsed.Marker!.JournalSequence).ToList())));   // evidence starts at the marker (the intent entry before it is not part of it)
        }
    }

    [Fact]
    public void The_installer_writes_only_the_closed_list_in_preserved_areas_and_creates_no_key_material()
    {
        var w = new InstallWorld();
        Assert.True(Run(w).Success);
        var inAreas = w.Fs.Nodes.Keys.Where(k => new[] { w.Layout.ConfigDir, w.Layout.SecretsDir, w.Layout.DataDir, w.Layout.LogsDir }.Any(a => k.StartsWith(a + "\\", StringComparison.OrdinalIgnoreCase))).Select(k => k[(w.Layout.DataRoot.Length + 1)..]).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.Equal([@"config\hasm-preserved-set.json", @"config\hasm.settings.json", @"config\license", @"data\hasm-preserved-set.json", @"secrets\hasm-preserved-set.json"], inAreas);
        Assert.Equal(w.Layout.ProgramRoot + @"\Hasm.Api.exe", w.Services.Specs[0].BinaryPath);
        Assert.Equal(w.Layout.LogsDir, w.Services.Specs[0].LogDirectory);
    }

    [Fact]
    public void A_second_run_over_a_complete_install_changes_nothing()
    {
        var w = new InstallWorld();
        Assert.True(Run(w).Success);
        var state = w.State(); var ops = w.Fault.Count; var entries = w.Journal.List.Count;
        var again = Run(w);
        Assert.True(again.Success); Assert.Equal("already_installed", again.Code);
        Assert.Equal(ops, w.Fault.Count); Assert.Equal(state, w.State()); Assert.Equal(entries, w.Journal.List.Count);
    }

    [Fact]
    public void Foreign_content_in_an_existing_data_directory_refuses_before_any_change()
    {
        var w = new InstallWorld();
        w.Fs.Dir(w.Layout.DataRoot); w.Acls.Map[w.Layout.DataRoot] = AclPlan.For(LayoutArea.DataRoot, w.Layout);
        w.Fs.Dir(w.Layout.DataDir); w.Acls.Map[w.Layout.DataDir] = AclPlan.For(LayoutArea.Data, w.Layout); w.Fs.File(w.Layout.DataDir + @"\customer.db", "precious");
        var before = w.State();
        var res = Run(w);
        Assert.False(res.Success); Assert.Equal("preflight_existing_foreign_content", res.Code); Assert.False(res.RolledBack);
        Assert.Equal(before, w.State()); Assert.Equal(0, w.Fault.Count); Assert.Empty(w.Journal.List);
    }

    [Fact]
    public void A_reparse_point_on_an_ancestor_is_refused_and_nothing_is_created()
    {
        var w = new InstallWorld();
        w.Fs.Dir(@"C:\ProgramData", reparse: true);
        var before = w.State();
        var res = Run(w);
        Assert.False(res.Success); Assert.Equal("refused_ancestor_reparse_point", res.Code);
        Assert.Equal(before, w.State());
    }

    [Fact]
    public void Unknown_probe_facts_fail_closed_before_any_change()
    {
        var w = new InstallWorld { };
        w.Fs.UnknownFacts = true;
        var res = Run(w);
        Assert.False(res.Success); Assert.StartsWith("preflight_existing_state_unknown", res.Code); Assert.Equal(0, w.Fault.Count);
    }

    [Fact]
    public void An_acl_read_back_that_is_not_what_was_planned_aborts_before_anything_is_written_into_the_area_and_rolls_back()
    {
        var w = new InstallWorld();
        var before = w.State();
        w.Acls.Tamper[w.Layout.SecretsDir] = new DirectoryAcl(@"BUILTIN\Administrators", true, [new AclEntry("Everyone", AceType.Allow, AclPlan.RightsFor(AclLevel.Full), AceInheritance.All)]);
        var res = Run(w);
        Assert.False(res.Success); Assert.Equal("acl_readback_mismatch", res.Code); Assert.True(res.RolledBack); Assert.Empty(res.Problems);
        Assert.DoesNotContain(w.Fault.Log, x => x.StartsWith("write ") && x.Contains(@"\secrets\", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(before, w.State());
        Assert.True(InstallWorld.ChainValid(w.Journal.List));
    }

    [Fact]
    public void A_settings_request_that_the_builder_refuses_or_a_failed_preflight_changes_nothing()
    {
        var w = new InstallWorld();
        Assert.Equal("tls_validation_required", Run(w, w.Request() with { Settings = InstallWorld.SettingsRequest() with { SslMode = "Require" } }).Code);
        Assert.Equal("certificate_pfx_needs_key_custody", Run(w, w.Request() with { Settings = InstallWorld.SettingsRequest() with { CertificateIsPfxFile = true } }).Code);
        Assert.Equal("settings_required", Run(w, w.Request() with { Settings = null }).Code);
        Assert.Equal("preflight_not_passed", Run(w, w.Request() with { Preflight = null }).Code);
        Assert.Equal("preflight_not_passed", Run(w, w.Request() with { Preflight = [new("reachability", PreflightStatus.Fail, "unreachable")] }).Code);
        var warnTls = InstallWorld.Passing().Select(c => c.Id == "tls" ? c with { Status = PreflightStatus.Warn } : c).ToList();
        Assert.Equal("preflight_tls_not_verified", Run(w, w.Request() with { Preflight = warnTls }).Code);
        Assert.Equal(0, w.Fault.Count); Assert.Empty(w.Journal.List);
    }

    [Fact]
    public void The_settings_file_is_written_only_by_the_c22_configurator_with_its_read_back_and_never_by_the_file_port()
    {
        var w = new InstallWorld();
        var res = Run(w);
        Assert.True(res.Success, res.Code + " " + res.Step);
        var settings = w.Layout.ConfigDir + @"\hasm.settings.json";
        var built = InstallSettingsBuilder.Build(w.Layout, InstallWorld.SettingsRequest()).Bytes!;
        Assert.Equal(built, w.Fs.Nodes[settings].Bytes);                                                           // exactly the configurator's built bytes
        // structural: the transaction names no settings path of its own and has no settings-bytes input, so there is no second writer
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "src", "backend", "Hasm.Infrastructure", "Installer", "Transaction", "InstallTransaction.cs"));
        Assert.DoesNotContain("SettingsFileName", source); Assert.DoesNotContain("SettingsFile,", source); Assert.Contains("InstallConfigurator.Apply(", source);
        Assert.DoesNotContain(typeof(InstallRequest).GetProperties(), pr => pr.PropertyType == typeof(byte[]));
        // a configurator port that reports an existing file refuses (never overwrites) and the run rolls back
        var fresh = new InstallWorld();
        fresh.Config.RefuseAll = true;
        var refused = Run(fresh);
        Assert.False(refused.Success); Assert.Equal("settings_exists", refused.Code); Assert.True(refused.RolledBack); Assert.DoesNotContain(settings, fresh.Fs.Nodes.Keys);
    }

    [Fact]
    public void A_settings_file_that_does_not_read_back_as_built_aborts_and_the_whole_install_is_rolled_back()
    {
        var w = new InstallWorld(); var before = w.State();
        w.Config.CorruptOnCreate = true;
        var res = Run(w);
        Assert.False(res.Success); Assert.Equal("settings_verify_failed", res.Code); Assert.True(res.RolledBack); Assert.Empty(res.Problems);
        Assert.Equal(before, w.State());
    }

    [Fact]
    public void A_one_or_two_of_three_adopted_markers_is_a_mixed_preserved_set_and_refuses_before_any_change()
    {
        foreach (var removeMarkers in new[] { new[] { LayoutArea.Secrets, LayoutArea.Data }, new[] { LayoutArea.Data } })
        {
            var w = new InstallWorld();
            Assert.True(Run(w).Success);
            foreach (var a in removeMarkers) w.Fs.Nodes.Remove(w.Layout.PathOf(a) + "\\" + PreservedSetMarker.FileName);   // that area is empty again, the others keep a valid marker
            var before = w.State(); var ops = w.Fault.Count;
            var res = Run(w);
            Assert.False(res.Success); Assert.Equal("preflight_mixed_preserved_set", res.Code); Assert.False(res.RolledBack);
            Assert.Equal(before, w.State()); Assert.Equal(ops, w.Fault.Count);
        }
    }

    [Theory]
    [InlineData(@"..\evil.dll")]
    [InlineData(@"C:\evil.dll")]
    [InlineData(@"\evil.dll")]
    [InlineData(@"a/b.dll")]
    [InlineData(@"CON")]
    [InlineData(@"x\..\..\y.dll")]
    public void Program_file_paths_that_leave_the_program_tree_are_refused(string rel)
    {
        var w = new InstallWorld();
        var files = w.Request().ProgramFiles.Append(new ProgramFile(rel, [1])).ToList();
        var res = Run(w, w.Request() with { ProgramFiles = files });
        Assert.False(res.Success); Assert.StartsWith("program_file", res.Code); Assert.Equal(0, w.Fault.Count);
    }

    [Fact]
    public void Duplicate_program_files_and_a_missing_service_binary_are_refused()
    {
        var w = new InstallWorld();
        Assert.Equal("program_file_duplicate", Run(w, w.Request() with { ProgramFiles = [.. w.Request().ProgramFiles, new ProgramFile(@"LIB\A.DLL", [1])] }).Code);
        Assert.Equal("service_binary_missing", Run(w, w.Request() with { ProgramFiles = [new ProgramFile("x.dll", [1])] }).Code);
        Assert.Equal(0, w.Fault.Count);
    }

    [Fact]
    public void An_unreadable_journal_or_an_unknown_service_state_refuses_before_any_change()
    {
        var w = new InstallWorld(); w.Journal.Unreadable = true;
        Assert.Equal("journal_unreadable", Run(w).Code);
        var w2 = new InstallWorld(); w2.Services.Unknown = true;
        Assert.Equal("service_state_unknown", Run(w2).Code);
        Assert.Equal(0, w.Fault.Count + w2.Fault.Count);
    }

    [Fact]
    public void An_existing_program_root_is_never_overwritten_by_a_fresh_install()
    {
        var w = new InstallWorld();
        w.Fs.Dir(w.Layout.ProgramRoot); w.Fs.File(w.Layout.ProgramRoot + @"\other.exe", "x");
        var before = w.State();
        var res = Run(w);
        Assert.False(res.Success); Assert.Equal("preflight_program_root_exists", res.Code); Assert.Equal(before, w.State());
    }

    [Fact]
    public void Upgrade_replaces_program_files_only_and_never_writes_into_a_preserved_area()
    {
        var w = new InstallWorld();
        Assert.True(Run(w).Success);
        w.Fs.File(w.Layout.SecretsDir + @"\keyring\k1", "key-material"); w.Fs.Dir(w.Layout.SecretsDir + @"\keyring");
        w.Fs.File(w.Layout.DataDir + @"\attachments.enc", "customer"); w.Fs.File(w.Layout.LogsDir + @"\a.log", "log");
        var preserved = w.PreservedBytes(); var mark = w.Fault.Log.Count;
        w.Services.Running.Add(w.Layout.ServiceName);
        var res = Run(w, w.Request(InstallOperation.Upgrade, "v2"));
        Assert.True(res.Success, res.Code + " " + res.Step); Assert.Equal("upgraded", res.Code);
        Assert.Contains(w.Layout.ServiceName, w.Services.Running);                                                  // review M2: a service that ran before the upgrade runs again
        Assert.Equal(Encoding.UTF8.GetBytes("api-v2"), w.Fs.Nodes[w.Layout.ProgramRoot + @"\Hasm.Api.exe"].Bytes);
        Assert.Equal(preserved, w.PreservedBytes());
        var during = w.Fault.Log.Skip(mark).ToList();
        Assert.DoesNotContain(during, x => new[] { w.Layout.ConfigDir, w.Layout.SecretsDir, w.Layout.DataDir, w.Layout.LogsDir }.Any(a => x.Contains(a, StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(4, w.Journal.List.Count); Assert.True(InstallWorld.ChainValid(w.Journal.List));            // intent + install, intent + upgrade
    }

    [Fact]
    public void Repair_restores_a_damaged_program_file_and_adds_a_missing_one()
    {
        var w = new InstallWorld();
        Assert.True(Run(w).Success);
        w.Fs.Nodes[w.Layout.ProgramRoot + @"\lib\a.dll"].Bytes = [9, 9];
        w.Fs.Nodes.Remove(w.Layout.ProgramRoot + @"\lib\deep\b.dll");
        var res = Run(w, w.Request(InstallOperation.Repair));
        Assert.True(res.Success, res.Code); Assert.Equal("repaired", res.Code);
        Assert.Equal(Encoding.UTF8.GetBytes("a-v1"), w.Fs.Nodes[w.Layout.ProgramRoot + @"\lib\a.dll"].Bytes);
        Assert.True(w.Fs.Nodes.ContainsKey(w.Layout.ProgramRoot + @"\lib\deep\b.dll"));
    }

    [Fact]
    public void Upgrade_and_repair_without_an_installed_preserved_set_are_refused()
    {
        var w = new InstallWorld();
        Assert.Equal("preflight_preserved_set_required", Run(w, w.Request(InstallOperation.Upgrade)).Code);
        Assert.Equal("preflight_preserved_set_required", Run(w, w.Request(InstallOperation.Repair)).Code);
        Assert.Equal(0, w.Fault.Count);
    }

    [Fact]
    public void Unsupported_operations_are_refused()
    {
        var w = new InstallWorld();
        Assert.Equal("operation_not_supported", Run(w, w.Request(InstallOperation.Uninstall)).Code);
        Assert.Equal("operation_not_supported", Run(w, w.Request(InstallOperation.FailedInstallRollback)).Code);
    }

    [Fact]
    public void A_stopped_service_stays_stopped_by_upgrade_and_repair_and_is_not_stopped_or_started()
    {
        var w = new InstallWorld();
        Assert.True(Run(w).Success);
        var mark = w.Fault.Log.Count;
        Assert.True(Run(w, w.Request(InstallOperation.Upgrade, "v2")).Success);
        Assert.DoesNotContain(w.Layout.ServiceName, w.Services.Running);
        Assert.DoesNotContain(w.Fault.Log.Skip(mark), x => x is "svc-stop" or "svc-start");
    }

    [Fact]
    public void An_upgrade_that_fails_after_configure_restores_the_previous_registration_and_the_running_state()
    {
        var w = new InstallWorld();
        Assert.True(Run(w).Success);
        w.Services.Running.Add(w.Layout.ServiceName);
        var oldSpec = w.Services.Current_[w.Layout.ServiceName];
        w.Services.Current_[w.Layout.ServiceName] = oldSpec with { LogDirectory = @"D:\old-logs" };     // the registration differs from what the upgrade will configure
        var before = w.State(); var preserved = w.PreservedBytes();
        w.Acls.Tamper[w.Layout.ProgramRoot] = new DirectoryAcl("Everyone", false, []);                  // the program ACL post-check fails AFTER configure and journal
        var res = Run(w, w.Request(InstallOperation.Upgrade, "v2"));
        Assert.False(res.Success); Assert.Equal("post_check_acl_noncompliant", res.Code); Assert.True(res.RolledBack); Assert.Empty(res.Problems);
        Assert.Equal(@"D:\old-logs", w.Services.Current_[w.Layout.ServiceName].LogDirectory);
        Assert.Contains(w.Layout.ServiceName, w.Services.Running);
        Assert.Equal(before, w.State()); Assert.Equal(preserved, w.PreservedBytes());
    }

    [Fact]
    public void A_service_that_cannot_be_started_again_fails_the_upgrade_rolls_back_and_reports_what_could_not_be_restored()
    {
        var w = new InstallWorld();
        Assert.True(Run(w).Success);
        w.Services.Running.Add(w.Layout.ServiceName);
        var total = 0; { var probe = new InstallWorld(); Assert.True(Run(probe).Success); probe.Services.Running.Add(probe.Layout.ServiceName); probe.Fault.Reset(); Assert.True(Run(probe, probe.Request(InstallOperation.Upgrade, "v2")).Success); total = probe.Fault.Count; Assert.Equal("svc-start", probe.Fault.Log[^1]); }
        w.Fault.Reset(); w.Fault.FailAt = total;                                                         // the final Start fails
        var res = Run(w, w.Request(InstallOperation.Upgrade, "v2"));
        Assert.False(res.Success); Assert.Equal("service_start_failed", res.Code); Assert.True(res.RolledBack);
        Assert.Equal(Encoding.UTF8.GetBytes("api-v1"), w.Fs.Nodes[w.Layout.ProgramRoot + @"\Hasm.Api.exe"].Bytes);
        Assert.Contains(w.Layout.ServiceName, w.Services.Running);                                       // the rollback started it again
    }
}
