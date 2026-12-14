using System.Text;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Execution;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.5 install transaction executor (LW-M12 M-D P1): ordering, preservation decisions, refusals, idempotency, upgrade and repair. In-memory ports only; everything Windows-specific is NOT VERIFIED.</summary>
public sealed class InstallExecutionTests
{
    private static InstallResult Run(InstallWorld w, InstallRequest? r = null) => new InstallExecutor(w.Ports).Run(r ?? w.Request());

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
        var journalAt = log.IndexOf("journal");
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
        Assert.Single(w.Journal.List);
        Assert.True(InstallWorld.ChainValid(w.Journal.List));
        foreach (var area in new[] { LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data })
        {
            var parsed = PreservedSetMarker.Parse(w.Fs.Nodes[w.Layout.PathOf(area) + "\\" + PreservedSetMarker.FileName].Bytes);
            Assert.True(parsed.Ok, parsed.Code);
            Assert.True(InstallJournalChain.Verify(parsed.Marker!, new InstallJournalEvidence(parsed.Marker!.SetId, w.Journal.List)));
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
    public void A_secret_like_settings_file_is_refused_before_any_change()
    {
        var w = new InstallWorld();
        var r = w.Request() with { SettingsFile = Encoding.UTF8.GetBytes("{\"apiKey\":\"abc\"}") };
        var res = Run(w, r);
        Assert.False(res.Success); Assert.Equal("settings_content_refused", res.Code); Assert.Equal(0, w.Fault.Count);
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
        var res = Run(w, w.Request(InstallOperation.Upgrade, "v2"));
        Assert.True(res.Success, res.Code + " " + res.Step); Assert.Equal("upgraded", res.Code);
        Assert.Equal(Encoding.UTF8.GetBytes("api-v2"), w.Fs.Nodes[w.Layout.ProgramRoot + @"\Hasm.Api.exe"].Bytes);
        Assert.Equal(preserved, w.PreservedBytes());
        var during = w.Fault.Log.Skip(mark).ToList();
        Assert.DoesNotContain(during, x => new[] { w.Layout.ConfigDir, w.Layout.SecretsDir, w.Layout.DataDir, w.Layout.LogsDir }.Any(a => x.Contains(a, StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(2, w.Journal.List.Count); Assert.True(InstallWorld.ChainValid(w.Journal.List));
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
}
