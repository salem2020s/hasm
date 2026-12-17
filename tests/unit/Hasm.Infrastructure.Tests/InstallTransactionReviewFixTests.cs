using System.Text;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Transaction;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Independent review findings of Q-L20 (2026-12-17): M1 foreign settings file never removed by the rollback; L2 empty set id refused for every operation.</summary>
public sealed class InstallTransactionReviewFixTests
{
    /// <summary>A settings port that loses the create race: a FOREIGN file appears at the path and the create then fails with an IO error (ownership unknown).</summary>
    private sealed class ForeignAppearsConfig(FakeFs fs) : IInstallConfigFiles
    {
        public bool Exists(string path) => fs.Nodes.ContainsKey(path);
        public InstallCreateOutcome CreateNew(string path, byte[] bytes) { fs.FileBytes(path, Encoding.UTF8.GetBytes("FOREIGN")); throw new IOException("lost the race"); }
        public byte[]? ReadAll(string path) => fs.Nodes.TryGetValue(path, out var n) && !n.IsDir ? n.Bytes : null;
        public void Delete(string path) { fs.Nodes.Remove(path); fs.Removed.Add(path); }
    }

    [Fact]
    public void A_foreign_settings_file_that_appeared_during_the_create_is_never_removed_by_the_rollback_and_is_named()
    {
        var w = new InstallWorld();
        var ports = new InstallPorts(w.Fs, w.Acls, w.Services, w.Journal, new ForeignAppearsConfig(w.Fs));
        var result = new InstallTransaction(ports).Apply(w.Request());
        var settings = w.Layout.ConfigDir + @"\hasm.settings.json";
        Assert.False(result.Success);
        Assert.Contains(settings, w.Fs.Nodes.Keys);                                                // the foreign file is still there
        Assert.Equal("FOREIGN", Encoding.UTF8.GetString(w.Fs.Nodes[settings].Bytes));
        Assert.DoesNotContain(settings, w.Fs.Removed);
        Assert.Contains(result.Problems, p => p.StartsWith("settings_path_not_removed:") && p.EndsWith("hasm.settings.json", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(InstallOperation.FreshInstall)]
    [InlineData(InstallOperation.Upgrade)]
    [InlineData(InstallOperation.Repair)]
    public void An_empty_set_id_is_refused_for_every_operation_before_anything_is_touched(InstallOperation op)
    {
        var w = new InstallWorld(); var before = w.State();
        var result = new InstallTransaction(w.Ports).Apply(w.Request(op, setId: Guid.Empty));
        Assert.False(result.Success); Assert.Equal("set_id_invalid", result.Code); Assert.Equal(before, w.State());
    }
}
