using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Transaction;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Fail injection over EVERY mutating operation of the install transaction: the Nth mutation of the port bundle (directory, file, ACL, service, journal) fails (returns false, or throws), for N = 1 .. total.
/// After each failure the file system, the ACLs of surviving directories and the service registry must equal the state before the run, the rollback must report no problem, and the journal must still be a valid hash chain.
/// </summary>
public sealed class InstallTransactionFailureInjectionTests
{
    private static int CountMutations(Func<InstallWorld> make, Func<InstallWorld, InstallResult> run)
    {
        var w = make(); var res = run(w);
        Assert.True(res.Success, res.Code + " at " + res.Step);
        return w.Fault.Count;
    }

    private static InstallWorld Installed() { var w = new InstallWorld(); Assert.True(new InstallTransaction(w.Ports).Apply(w.Request()).Success); w.Services.Running.Add(w.Layout.ServiceName); w.Fault.Reset(); return w; }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failure_after_each_step_of_a_fresh_install_rolls_everything_back(bool throws)
    {
        var total = CountMutations(() => new InstallWorld(), w => new InstallTransaction(w.Ports).Apply(w.Request()));
        Assert.True(total >= 20,"the fresh install has many mutating steps: " + total);
        for (var n = 1; n <= total; n++)
        {
            var w = new InstallWorld(); var before = w.State();
            w.Fault.FailAt = n; w.Fault.Throw = throws;
            var res = new InstallTransaction(w.Ports).Apply(w.Request());
            var ctx = $"failure at mutation {n} ({w.Fault.Log[n - 1]}), code {res.Code}, step {res.Step}";
            Assert.False(res.Success, ctx);
            Assert.Empty(res.Problems);
            Assert.Equal(before, w.State());
            Assert.True(InstallWorld.ChainValid(w.Journal.List), ctx);
            Assert.DoesNotContain(w.Fs.Nodes.Keys, k => k.EndsWith(PreservedSetMarker.FileName, StringComparison.OrdinalIgnoreCase));
            Assert.Empty(w.Services.Registered);
        }
        var ok = new InstallWorld(); ok.Fault.FailAt = total + 1;
        Assert.True(new InstallTransaction(ok.Ports).Apply(ok.Request()).Success);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failure_after_each_step_of_an_upgrade_restores_the_previous_program_and_leaves_preserved_areas_untouched(bool throws)
    {
        var total = CountMutations(Installed, w => new InstallTransaction(w.Ports).Apply(w.Request(InstallOperation.Upgrade, "v2")));
        Assert.True(total >= 6, "the upgrade has several mutating steps: " + total);
        for (var n = 1; n <= total; n++)
        {
            var w = Installed();
            var before = w.State(); var preserved = w.PreservedBytes(); var chain = w.Journal.List.Count;
            w.Fault.FailAt = n; w.Fault.Throw = throws;
            var res = new InstallTransaction(w.Ports).Apply(w.Request(InstallOperation.Upgrade, "v2"));
            var ctx = $"failure at mutation {n} ({w.Fault.Log[n - 1]}), code {res.Code}, step {res.Step}";
            Assert.False(res.Success, ctx);
            Assert.Equal(before, w.State());
            Assert.Equal(preserved, w.PreservedBytes());
            Assert.True(InstallWorld.ChainValid(w.Journal.List), ctx);
            Assert.True(w.Journal.List.Count >= chain);
        }
    }

    [Fact]
    public void A_rollback_never_removes_something_it_did_not_create_even_when_the_folder_gained_content_meanwhile()
    {
        var w = new InstallWorld();
        var total = CountMutations(() => new InstallWorld(), x => new InstallTransaction(x.Ports).Apply(x.Request()));
        var foreign = w.Layout.DataDir + @"\foreign.db";
        w.Fault.FailAt = total;   // the last marker fails: everything is rolled back
        w.Fault.Hook = (n, what) => { if (what == "journal") w.Fs.File(foreign, "someone else's data"); };
        var res = new InstallTransaction(w.Ports).Apply(w.Request());
        Assert.False(res.Success);
        Assert.True(w.Fs.Nodes.ContainsKey(foreign), "the foreign file is left alone");
        Assert.Equal("someone else's data", System.Text.Encoding.UTF8.GetString(w.Fs.Nodes[foreign].Bytes));
        Assert.Contains(res.Problems, x => x.StartsWith("remove_refused:"));
        Assert.True(w.Fs.Nodes.ContainsKey(w.Layout.DataDir), "a directory with foreign content is not removed");
        Assert.Empty(w.Services.Registered);   // the service is still unregistered
    }

    [Fact]
    public void A_directory_that_existed_before_the_run_keeps_its_acl_and_content_when_a_later_step_fails()
    {
        var w = new InstallWorld();
        w.Fs.Dir(w.Layout.DataRoot); w.Acls.Map[w.Layout.DataRoot] = AclPlan.For(LayoutArea.DataRoot, w.Layout);
        w.Fs.Dir(w.Layout.LogsDir); w.Acls.Map[w.Layout.LogsDir] = AclPlan.For(LayoutArea.Logs, w.Layout); w.Fs.File(w.Layout.LogsDir + @"\old.log", "old");
        var before = w.State(); var preserved = w.PreservedBytes();
        w.Acls.Tamper[w.Layout.ProgramRoot] = new DirectoryAcl("Everyone", false, []);   // a later step (program ACL read-back) fails
        var res = new InstallTransaction(w.Ports).Apply(w.Request());
        Assert.False(res.Success); Assert.Equal("acl_readback_mismatch", res.Code);
        Assert.Equal(before, w.State()); Assert.Equal(preserved, w.PreservedBytes());
    }

    [Fact]
    public void An_install_that_failed_can_be_run_again_and_succeeds()
    {
        var w = new InstallWorld();
        w.Fault.FailAt = 12;
        Assert.False(new InstallTransaction(w.Ports).Apply(w.Request()).Success);
        w.Fault.FailAt = null;
        var res = new InstallTransaction(w.Ports).Apply(w.Request());
        Assert.True(res.Success, res.Code + " " + res.Step);
        Assert.True(InstallWorld.ChainValid(w.Journal.List));
    }
}
