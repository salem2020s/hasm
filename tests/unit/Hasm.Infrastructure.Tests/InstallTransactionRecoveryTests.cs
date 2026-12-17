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
        Assert.False(res.Success); Assert.Equal("recovered_manual_cleanup_needed", res.Code);                             // the settings file this run wrote stays in config: never a full success (review L5)
        Assert.Contains(res.Problems, x => x.StartsWith("manual_cleanup_needed:") && x.Contains("config"));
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

    [Fact]
    public void Recover_with_only_empty_area_folders_left_is_a_full_success_and_the_next_fresh_install_of_the_same_request_is_accepted()
    {
        var w = InterruptedAfterIntent(out var req);
        w.Fs.Nodes.Remove(w.Layout.ConfigDir + @"\hasm.settings.json"); w.Fs.Nodes.Remove(w.Layout.ConfigDir + @"\license");
        var res = new InstallTransaction(w.Ports).Recover(req);
        Assert.True(res.Success, res.Code + " " + string.Join(",", res.Problems)); Assert.Equal("recovered", res.Code);
        Assert.Contains(res.Problems, x => x.StartsWith("area_left_in_place:"));                                         // still named
        Assert.DoesNotContain(res.Problems, x => x.StartsWith("manual_cleanup_needed:"));
        var again = new InstallTransaction(w.Ports).Apply(req);
        Assert.True(again.Success, again.Code + " " + string.Join(",", again.Problems));                                // the existing gate adopts the empty leftovers
    }

    [Fact]
    public void Recover_stops_a_running_or_unknown_state_service_before_it_unregisters_and_never_unregisters_after_a_failed_stop()
    {
        var w = InterruptedAfterIntent(out var req);
        w.Services.Running.Add(w.Layout.ServiceName);
        var res = new InstallTransaction(w.Ports).Recover(req);
        Assert.DoesNotContain(w.Layout.ServiceName, w.Services.Running); Assert.DoesNotContain(w.Layout.ServiceName, w.Services.Registered);
        var w2 = InterruptedAfterIntent(out var req2); w2.Services.Running.Add(w2.Layout.ServiceName); w2.Services.FailStop = true;
        var res2 = new InstallTransaction(w2.Ports).Recover(req2);
        Assert.Contains("service_stop_failed", res2.Problems); Assert.Contains(w2.Layout.ServiceName, w2.Services.Registered);
        var w3 = InterruptedAfterIntent(out var req3); w3.Services.UnknownRunning = true; w3.Services.Running.Add(w3.Layout.ServiceName);
        var res3 = new InstallTransaction(w3.Ports).Recover(req3);
        Assert.Contains(w3.Layout.ServiceName, w3.Services.StopCalls); Assert.DoesNotContain(w3.Layout.ServiceName, w3.Services.Registered);   // an unknown state is stopped first too
    }

    [Fact]
    public void Recover_does_not_remove_a_reparse_file_a_junction_folder_or_anything_below_a_junction_even_when_the_port_would()
    {
        var w = InterruptedAfterIntent(out var req); w.Fs.PortSkipsSafetyChecks = true;
        var a = w.Layout.ProgramRoot + @"\lib\a.dll";
        w.Fs.Nodes[a].Reparse = true;                                                                                    // the request's bytes, but a link
        w.Fs.Nodes[w.Layout.ProgramRoot + @"\lib\deep"].Reparse = true;                                                  // a junction at a listed folder: nothing below it, nothing of it is removed
        var res = new InstallTransaction(w.Ports).Recover(req);
        Assert.False(res.Success);
        Assert.Contains(a, w.Fs.Nodes.Keys); Assert.Contains(w.Layout.ProgramRoot + @"\lib\deep", w.Fs.Nodes.Keys);
        Assert.Contains(w.Layout.ProgramRoot + @"\lib\deep\b.dll", w.Fs.Nodes.Keys);                                      // below the junction (ancestor reparse): kept
        Assert.DoesNotContain(a, w.Fs.Removed); Assert.DoesNotContain(w.Layout.ProgramRoot + @"\lib\deep", w.Fs.Removed); Assert.DoesNotContain(w.Layout.ProgramRoot + @"\lib\deep\b.dll", w.Fs.Removed);
    }

    [Fact]
    public void Recover_does_not_remove_an_EMPTY_junction_at_a_listed_folder_even_when_the_port_would()
    {
        var w = InterruptedAfterIntent(out var req); w.Fs.PortSkipsSafetyChecks = true;
        var deep = w.Layout.ProgramRoot + @"\lib\deep";
        w.Fs.Nodes.Remove(deep + @"\b.dll"); w.Fs.Nodes[deep].Reparse = true;                                              // nothing below it: only the preservation decision keeps it
        new InstallTransaction(w.Ports).Recover(req);
        Assert.Contains(deep, w.Fs.Nodes.Keys); Assert.DoesNotContain(deep, w.Fs.Removed);
    }

    [Theory]
    [InlineData(InstallOperation.Upgrade)]
    [InlineData(InstallOperation.Repair)]
    public void An_interrupted_upgrade_or_repair_finishes_when_repeated_with_the_same_request(InstallOperation op)
    {
        var w = new InstallWorld(); Assert.True(Run(w).Success);
        w.Services.Running.Add(w.Layout.ServiceName);
        var req = w.Request(op, "v2");
        Assert.True(Run(w, req).Success);
        var closing = w.Journal.List[^1];
        w.Journal.List.Remove(closing);                                                                                  // interrupted after the intent: the closing entry never made it
        Assert.Equal(InstallTransaction.IntentPayloadSha(req), w.Journal.List[^1].PayloadSha256);
        var again = Run(w, req);
        Assert.True(again.Success, again.Code + " " + string.Join(",", again.Problems));
        Assert.NotEqual(InstallTransaction.IntentPayloadSha(req), w.Journal.List[^1].PayloadSha256);                      // the repeat's closing entry closes the pending intent
        Assert.True(InstallWorld.ChainValid(w.Journal.List));
    }

    [Fact]
    public void The_stale_temporary_files_of_an_interrupted_atomic_overwrite_are_removed_by_the_next_upgrade_and_nothing_else_is()
    {
        var w = new InstallWorld(); Assert.True(Run(w).Success);
        var good = ".hasm-new-" + new string('a', 32);
        w.Fs.File(w.Layout.ProgramRoot + "\\" + good, "stale"); w.Fs.File(w.Layout.ProgramRoot + @"\lib\" + good, "stale");
        w.Fs.File(w.Layout.ProgramRoot + @"\.hasm-new-short", "keep"); w.Fs.File(w.Layout.ProgramRoot + @"\.hasm-new-" + new string('g', 32), "keep");          // not the exact pattern
        w.Fs.File(w.Layout.ProgramRoot + @"\user.hasm-new-" + new string('a', 32), "keep"); w.Fs.Dir(w.Layout.ProgramRoot + @"\.hasm-new-" + new string('b', 32));    // a prefix, a folder
        w.Fs.File(w.Layout.DataDir + "\\" + good, "preserved");                                                           // never outside the program tree
        var res = Run(w, w.Request(InstallOperation.Upgrade, "v2"));
        Assert.True(res.Success, res.Code + "|" + res.Step + "|" + string.Join(",", res.Problems));
        Assert.DoesNotContain(w.Layout.ProgramRoot + "\\" + good, w.Fs.Nodes.Keys); Assert.DoesNotContain(w.Layout.ProgramRoot + @"\lib\" + good, w.Fs.Nodes.Keys);
        Assert.Contains(w.Layout.ProgramRoot + @"\.hasm-new-short", w.Fs.Nodes.Keys); Assert.Contains(w.Layout.ProgramRoot + @"\.hasm-new-" + new string('g', 32), w.Fs.Nodes.Keys);
        Assert.Contains(w.Layout.ProgramRoot + @"\user.hasm-new-" + new string('a', 32), w.Fs.Nodes.Keys); Assert.Contains(w.Layout.ProgramRoot + @"\.hasm-new-" + new string('b', 32), w.Fs.Nodes.Keys);
        Assert.Contains(w.Layout.DataDir + "\\" + good, w.Fs.Nodes.Keys);
    }

    [Fact]
    public void A_stale_temporary_that_is_a_link_is_never_removed_through_the_link()
    {
        var w = new InstallWorld(); Assert.True(Run(w).Success);
        var name = ".hasm-new-" + new string('c', 32);
        w.Fs.File(w.Layout.ProgramRoot + "\\" + name, "link-ish"); w.Fs.Nodes[w.Layout.ProgramRoot + "\\" + name].Reparse = true;
        var res = Run(w, w.Request(InstallOperation.Upgrade, "v2"));
        Assert.True(res.Success, res.Code); Assert.Contains(w.Layout.ProgramRoot + "\\" + name, w.Fs.Nodes.Keys);
    }
}
