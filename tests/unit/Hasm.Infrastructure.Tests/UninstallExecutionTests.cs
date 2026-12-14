using System.Text;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Execution;
using Hasm.Infrastructure.Installer.Uninstall;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.5 E11 preservation-first uninstall (LW-M12 M-D P2) over in-memory ports. Everything Windows-specific is NOT VERIFIED.</summary>
public sealed class UninstallExecutionTests
{
    internal static InstallWorld InstalledWithSentinels()
    {
        var w = new InstallWorld();
        var res = new InstallExecutor(w.Ports).Run(w.Request());
        Assert.True(res.Success, res.Code);
        w.Fs.File(w.Layout.ConfigDir + @"\operator.json", "{\"mine\":1}");
        w.Fs.Dir(w.Layout.SecretsDir + @"\keyring"); w.Fs.File(w.Layout.SecretsDir + @"\keyring\k1", "key-material-sentinel");
        w.Fs.Dir(w.Layout.DataDir + @"\db"); w.Fs.File(w.Layout.DataDir + @"\db\ledger.db", "customer-ledger-sentinel");
        w.Fs.File(w.Layout.LogsDir + @"\app.log", "log-sentinel");
        w.Fault.Reset();
        return w;
    }

    private static UninstallResult Uninstall(InstallWorld w) => new UninstallExecutor(w.Ports).Run(new UninstallRequest(w.Layout));

    [Fact]
    public void Uninstall_removes_the_program_tree_and_the_service_and_keeps_every_preserved_byte()
    {
        var w = InstalledWithSentinels();
        var preserved = w.PreservedBytes();
        Assert.Equal(8, preserved.Count);   // 3 markers + the settings file + 4 sentinels
        var res = Uninstall(w);
        Assert.True(res.Success, res.Code + " " + res.Step); Assert.Equal("uninstalled", res.Code); Assert.Empty(res.Warnings);
        Assert.DoesNotContain(w.Fs.Nodes.Keys, k => k.StartsWith(w.Layout.ProgramRoot, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(w.Services.Registered);
        Assert.Equal(preserved, w.PreservedBytes());
        Assert.Equal(3, w.Fs.Nodes.Keys.Count(k => k.EndsWith(PreservedSetMarker.FileName, StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(3, w.Journal.List.Count); Assert.True(InstallWorld.ChainValid(w.Journal.List));
    }

    [Fact]
    public void Nothing_in_a_preserved_area_is_touched_by_any_mutating_operation_of_an_uninstall()
    {
        var w = InstalledWithSentinels();
        Uninstall(w);
        var areas = new[] { w.Layout.DataRoot, w.Layout.ConfigDir, w.Layout.SecretsDir, w.Layout.DataDir, w.Layout.LogsDir };
        Assert.DoesNotContain(w.Fault.Log, x => areas.Any(a => x.Contains(a, StringComparison.OrdinalIgnoreCase)));
        Assert.Empty(w.Fs.Removed.Where(r => areas.Any(a => r.StartsWith(a, StringComparison.OrdinalIgnoreCase))));
    }

    [Fact]
    public void Install_then_uninstall_then_reinstall_adopts_the_preserved_set_without_writing_into_it()
    {
        var w = InstalledWithSentinels();
        var preserved = w.PreservedBytes();
        Assert.True(Uninstall(w).Success);
        w.Fault.Reset();
        var res = new InstallExecutor(w.Ports).Run(w.Request(InstallOperation.FreshInstall, "v2"));
        Assert.True(res.Success, res.Code + " " + res.Step);
        Assert.Equal(preserved, w.PreservedBytes());
        var areas = new[] { w.Layout.ConfigDir, w.Layout.SecretsDir, w.Layout.DataDir, w.Layout.LogsDir };
        Assert.DoesNotContain(w.Fault.Log, x => areas.Any(a => x.Contains(a, StringComparison.OrdinalIgnoreCase)));
        Assert.True(InstallWorld.ChainValid(w.Journal.List));
        Assert.True(w.Services.Registered.Contains(w.Layout.ServiceName));
    }

    [Fact]
    public void Uninstalling_twice_is_a_no_op()
    {
        var w = InstalledWithSentinels();
        Assert.True(Uninstall(w).Success);
        w.Fault.Reset();
        var again = Uninstall(w);
        Assert.True(again.Success); Assert.Equal("already_uninstalled", again.Code); Assert.Equal(0, w.Fault.Count);
    }

    [Fact]
    public void A_reparse_point_inside_the_program_tree_refuses_the_whole_uninstall_untouched()
    {
        var w = InstalledWithSentinels();
        w.Fs.Dir(w.Layout.ProgramRoot + @"\lib\junction", reparse: true);
        var before = w.State();
        var res = Uninstall(w);
        Assert.False(res.Success); Assert.Equal("refused_reparse_point", res.Code);
        Assert.Equal(before, w.State()); Assert.Equal(0, w.Fault.Count);
    }

    [Fact]
    public void Unknown_facts_unknown_service_state_and_an_existing_tombstone_refuse_untouched()
    {
        var w = InstalledWithSentinels(); var before = w.State();
        w.Fs.UnknownFacts = true;
        Assert.Equal("facts_unknown", Uninstall(w).Code);
        w.Fs.UnknownFacts = false; w.Services.Unknown = true;
        Assert.Equal("service_state_unknown", Uninstall(w).Code);
        w.Services.Unknown = false; w.Fs.Dir(w.Layout.ProgramRoot + UninstallExecutor.TombstoneSuffix);
        var res = Uninstall(w);
        Assert.Equal("tombstone_exists", res.Code); Assert.False(res.Success);
        w.Fs.Nodes.Remove(w.Layout.ProgramRoot + UninstallExecutor.TombstoneSuffix);
        Assert.Equal(before, w.State()); Assert.Equal(0, w.Fault.Count);
    }

    [Fact]
    public void An_unreadable_journal_refuses_before_anything_changes()
    {
        var w = InstalledWithSentinels(); var before = w.State();
        w.Journal.Unreadable = true;
        var res = Uninstall(w);
        Assert.False(res.Success); Assert.Equal("journal_unreadable", res.Code);
        Assert.Equal(before, w.State());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failure_at_any_mutating_step_leaves_the_system_fully_uninstalled_program_side_or_untouched_and_never_touches_preserved_data(bool throws)
    {
        var probe = InstalledWithSentinels(); Assert.True(Uninstall(probe).Success);
        var total = probe.Fault.Count;
        Assert.True(total >= 6, "journal, stop, move, unregister, journal and the cleanup removals: " + total);
        for (var n = 1; n <= total; n++)
        {
            var w = InstalledWithSentinels();
            var before = w.State(); var preserved = w.PreservedBytes();
            w.Fault.FailAt = n; w.Fault.Throw = throws;
            var res = Uninstall(w);
            var ctx = $"failure at mutation {n} ({w.Fault.Log[n - 1]}): {res.Code} {res.Step}";
            Assert.Equal(preserved, w.PreservedBytes());
            Assert.True(InstallWorld.ChainValid(w.Journal.List), ctx);
            if (res.Success)
            {
                Assert.DoesNotContain(w.Fs.Nodes.Keys, k => k.Equals(w.Layout.ProgramRoot, StringComparison.OrdinalIgnoreCase) || k.StartsWith(w.Layout.ProgramRoot + "\\", StringComparison.OrdinalIgnoreCase));
                Assert.Empty(w.Services.Registered);
            }
            else
            {
                Assert.Equal(before, w.State());
                Assert.True(w.Services.Registered.Contains(w.Layout.ServiceName), ctx);
                Assert.Empty(res.Warnings.Where(x => x == "restore_failed"));
            }
        }
    }

    [Fact]
    public void A_failed_service_unregistration_moves_the_program_back_and_records_the_abort()
    {
        var w = InstalledWithSentinels(); var before = w.State();
        w.Fault.FailAt = 4;   // journal begin, stop, move, UNREGISTER
        var res = Uninstall(w);
        Assert.False(res.Success); Assert.Equal("service_unregister_failed", res.Code);
        Assert.Equal(before, w.State());
        Assert.Equal(3, w.Journal.List.Count);   // install, uninstall_begin, uninstall_aborted
        Assert.True(InstallWorld.ChainValid(w.Journal.List));
    }
}
