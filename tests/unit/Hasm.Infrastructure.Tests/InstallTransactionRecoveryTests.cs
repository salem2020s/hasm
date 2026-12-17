using System.Text;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Transaction;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Q-L30 (review M1 of Q-C5): the write-ahead intent entry and the recovery of a fresh install that stopped after its intent.</summary>
public sealed class InstallTransactionRecoveryTests
{
    private static InstallResult Run(InstallWorld w, InstallRequest? r = null) => new InstallTransaction(w.Ports).Apply(r ?? w.Request());

    private static InstallWorld InterruptedAfterIntent(out InstallRequest request)
    {
        // Run a real install up to the commit, then take the world as it stood before the closing entries: drop the install entry and the three markers (a crash between the program files and the commit point)
        var w = new InstallWorld(); request = w.Request();
        Assert.True(Run(w, request).Success);
        var install = w.Journal.List[1];
        foreach (var a in new[] { LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data }) { w.Fs.Nodes.Remove(w.Layout.PathOf(a) + "\\" + PreservedSetMarker.FileName); }
        w.Journal.List.Remove(install);
        return w;
    }

    [Fact]
    public void The_intent_is_the_first_journal_entry_and_precedes_every_mutation()
    {
        var w = new InstallWorld(); Assert.True(Run(w).Success);
        var firstMutation = w.Fault.Log.TakeWhile(x => x != "journal").Count();
        Assert.Equal("journal", w.Fault.Log[0]);                                                                       // the intent is appended before the data root is created
        Assert.Equal(2, w.Fault.Log.Count(x => x == "journal"));
        Assert.Equal(0, firstMutation);
    }

    [Fact]
    public void A_journal_that_cannot_take_the_intent_stops_the_install_before_anything_changes()
    {
        var w = new InstallWorld(); var before = w.State();
        w.Fault.FailAt = 1;
        var res = Run(w);
        Assert.False(res.Success); Assert.Equal("journal_append_failed", res.Code);
        Assert.Equal(before, w.State()); Assert.Empty(w.Journal.List);
    }

    [Fact]
    public void A_clean_failure_after_the_intent_closes_the_intent_with_a_rollback_entry_so_no_intent_stays_pending()
    {
        var w = new InstallWorld(); var req = w.Request();
        w.Fault.FailAt = 2;                                                                                             // the very first mutation after the intent fails, nothing else was created
        var res = Run(w, req);
        Assert.False(res.Success);
        Assert.Equal(2, w.Journal.List.Count); Assert.NotEqual(InstallTransaction.IntentPayloadSha(req), w.Journal.List[^1].PayloadSha256);
        Assert.True(InstallWorld.ChainValid(w.Journal.List));
    }

    [Fact]
    public void A_pending_intent_of_the_same_request_makes_a_new_apply_refuse_with_a_precise_code()
    {
        var w = InterruptedAfterIntent(out var req);
        var res = Run(w, req);
        Assert.False(res.Success); Assert.Equal("interrupted_intent_pending", res.Code);
    }

    [Fact]
    public void Recover_removes_exactly_what_the_request_proves_and_closes_the_intent()
    {
        var w = InterruptedAfterIntent(out var req);
        var res = new InstallTransaction(w.Ports).Recover(req);
        Assert.True(res.Success, res.Code + " " + string.Join(",", res.Problems));
        Assert.Equal("recovered", res.Code);
        Assert.False(w.Fs.Nodes.ContainsKey(w.Layout.ProgramRoot)); Assert.DoesNotContain(w.Layout.ServiceName, w.Services.Registered);
        Assert.DoesNotContain(w.Fs.Nodes.Keys, k => k.StartsWith(w.Layout.ProgramRoot, StringComparison.OrdinalIgnoreCase));
        Assert.True(InstallWorld.ChainValid(w.Journal.List)); Assert.NotEqual(InstallTransaction.IntentPayloadSha(req), w.Journal.List[^1].PayloadSha256);
        Assert.Contains(res.Problems, x => x.StartsWith("area_left_in_place:"));                                         // the preserved areas are named and untouched
        foreach (var a in new[] { w.Layout.ConfigDir, w.Layout.SecretsDir, w.Layout.DataDir, w.Layout.LogsDir }) Assert.True(w.Fs.Nodes.ContainsKey(a));
    }

    [Fact]
    public void Recover_never_removes_a_program_file_whose_content_is_not_the_requests_and_never_touches_preserved_content()
    {
        var w = InterruptedAfterIntent(out var req);
        var changed = w.Layout.ProgramRoot + @"\lib\a.dll"; w.Fs.FileBytes(changed, Encoding.UTF8.GetBytes("someone else's edit"));
        var preservedBefore = w.PreservedBytes();
        var res = new InstallTransaction(w.Ports).Recover(req);
        Assert.False(res.Success); Assert.Equal("recovered_with_problems", res.Code);
        Assert.Equal("someone else's edit", Encoding.UTF8.GetString(w.Fs.Nodes[changed].Bytes));
        Assert.Contains(res.Problems, x => x.StartsWith("left_in_place_modified:"));
        Assert.Equal(preservedBefore, w.PreservedBytes());
        Assert.True(w.Fs.Nodes.ContainsKey(w.Layout.ProgramRoot));                                                       // not empty: kept
    }

    [Fact]
    public void Recover_refuses_without_a_matching_pending_intent_for_other_operations_and_for_an_empty_set_id_and_changes_nothing()
    {
        var w = new InstallWorld(); var req = w.Request(); Assert.True(Run(w, req).Success);
        var before = w.State(); var entries = w.Journal.List.Count;
        Assert.Equal("no_pending_intent", new InstallTransaction(w.Ports).Recover(req).Code);                            // closed by a completion entry
        Assert.Equal("recover_not_supported_repeat_the_operation", new InstallTransaction(w.Ports).Recover(w.Request(InstallOperation.Upgrade, "v2")).Code);
        Assert.Equal("set_id_invalid", new InstallTransaction(w.Ports).Recover(w.Request(setId: Guid.Empty)).Code);
        var w2 = InterruptedAfterIntent(out var r2);
        Assert.Equal("no_pending_intent", new InstallTransaction(w2.Ports).Recover(w2.Request(content: "other-package")).Code);   // a different request does not match the intent
        Assert.Equal(before, w.State()); Assert.Equal(entries, w.Journal.List.Count);
    }

    [Fact]
    public void Recover_keeps_a_service_registered_differently_and_reports_failures_of_the_closing_entry()
    {
        var w = InterruptedAfterIntent(out var req);
        w.Services.Current_[w.Layout.ServiceName] = new ServiceSpec(w.Layout.ServiceName, w.Layout.ServiceAccount, @"C:\other\evil.exe", w.Layout.LogsDir);
        var res = new InstallTransaction(w.Ports).Recover(req);
        Assert.Contains(w.Layout.ServiceName, w.Services.Registered); Assert.Contains("service_left_in_place_different_registration", res.Problems); Assert.False(res.Success);
    }
}
