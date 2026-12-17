using System.Runtime.InteropServices;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Windows;
using Xunit;

namespace Hasm.Infrastructure.Tests.Installer.Windows;

/// <summary>Q-L8: the uninstall adapter over fake OS seams (reparse probes, link deletion, service control and the runner's refusal and error mapping).</summary>
public sealed class WindowsUninstallOpsTests
{
    private static readonly InstallLayout Layout = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;
    private static string P(string rel) => Layout.ProgramRoot + "\\" + rel;

    private static (FakeWinFs Fs, FakeWinServices Svc, WindowsUninstallOps Sut, List<TimeSpan> Delays) Make(int polls = 3)
    {
        var fs = new FakeWinFs(); fs.Tree(Layout.ProgramRoot); fs.Tree(Layout.DataDir);
        var svc = new FakeWinServices(); var delays = new List<TimeSpan>();
        return (fs, svc, new WindowsUninstallOps(fs, svc, Layout.ServiceName, polls, TimeSpan.FromMilliseconds(5), delays.Add), delays);
    }

    // ---- probes
    [Fact]
    public void ProbeReparse_reports_plain_leaf_junction_at_the_leaf_and_junction_at_an_ancestor()
    {
        var (fs, _, sut, _) = Make();
        fs.File(P("a.dll")); Assert.Equal((false, false), sut.ProbeReparse(P("a.dll")));
        fs.Link(P("lnk"), Layout.DataDir); Assert.Equal((true, false), sut.ProbeReparse(P("lnk")));
        fs.File(Layout.DataDir + "\\secret.bin");
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void ProbeReparse_ancestor_junction_is_true_even_when_the_leaf_was_reached_through_it()
    {
        var (fs, _, sut, _) = Make();
        fs.File(Layout.DataDir + "\\secret.bin"); fs.Link(P("lnk"), Layout.DataDir);
        var (leaf, anc) = sut.ProbeReparse(P(@"lnk\secret.bin"));
        Assert.True(anc);                                     // refuses via the ancestor
        Assert.False(leaf);                                   // the leaf itself is not a link
    }

    [Fact]
    public void ProbeReparse_an_ancestor_resolved_elsewhere_without_a_reparse_flag_is_unknown_on_its_own()
    {
        // Review L1 (M3): only the ancestor check (resolved location differs, no reparse flag) catches this; the leaf itself resolves at its own location.
        var (fs, _, sut, _) = Make();
        fs.File(P("a.dll"));
        fs.FinalPathOverride[Layout.ProgramRoot] = @"D:\elsewhere";
        Assert.Equal((false, (bool?)null), sut.ProbeReparse(P("a.dll")));
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void ProbeReparse_a_leaf_resolved_elsewhere_with_every_ancestor_in_place_is_unknown_on_its_own()
    {
        // Review L1 (M4): every ancestor resolves at its own location, only the leaf does not: the final leaf rule alone answers "unknown", never "no link".
        var (fs, _, sut, _) = Make();
        fs.File(P("a.dll"));
        fs.FinalPathOverride[P("a.dll")] = @"D:\elsewhere\a.dll";
        Assert.Equal((false, (bool?)null), sut.ProbeReparse(P("a.dll")));
    }

    [Fact]
    public void ProbeReparse_answers_null_when_uncertain()
    {
        var (fs, _, sut, _) = Make();
        Assert.Equal((null, false), sut.ProbeReparse(P("missing.dll")));        // a missing leaf is unknown, never "no link"
        fs.File(P("b.dll")); fs.OpenError[P("b.dll")] = WinStatus.AccessDenied; Assert.Equal((null, false), sut.ProbeReparse(P("b.dll")));
        fs.OpenError.Clear(); fs.OpenError[Layout.ProgramRoot] = WinStatus.SharingViolation; Assert.Equal((false, null), sut.ProbeReparse(P("b.dll")));
        fs.OpenError.Clear(); fs.NullFinalPath = true; Assert.Equal((false, null), sut.ProbeReparse(P("b.dll")));
        fs.NullFinalPath = false;
        Assert.Equal((null, null), sut.ProbeReparse(@"\\server\share\x"));
        Assert.Equal((null, null), sut.ProbeReparse(""));
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void A_null_probe_refuses_the_removal_through_the_runner_and_nothing_is_deleted()
    {
        var (fs, _, sut, _) = Make();
        fs.File(P("a.dll")); fs.File(P("b.dll"));
        var plan = UninstallPlanner.Build(Layout, [new ProgramEntry(P("a.dll"), false, false, false), new ProgramEntry(P("b.dll"), false, false, false)], serviceRegistered: false);
        Assert.True(plan.Ok, plan.Code);
        fs.OpenError[P("b.dll")] = WinStatus.AccessDenied;        // unknowable at execution time
        var res = UninstallRunner.Run(Layout, plan, sut);
        Assert.False(res.Ok); Assert.Equal("uninstall_recheck_refused", res.Code);
        Assert.True(fs.Has(P("b.dll"))); Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void A_junction_introduced_after_planning_is_refused_and_its_target_is_untouched()
    {
        var (fs, _, sut, _) = Make();
        fs.File(Layout.DataDir + "\\secret.bin"); fs.Dir(P("lib"));
        var plan = UninstallPlanner.Build(Layout, [new ProgramEntry(P("lib"), true, false, false)], false);
        Assert.True(plan.Ok);
        fs.Nodes.Remove(P("lib")); fs.Link(P("lib"), Layout.DataDir);                // swapped after planning
        var res = UninstallRunner.Run(Layout, plan, sut);
        Assert.Equal("uninstall_recheck_refused", res.Code); Assert.True(fs.Has(Layout.DataDir + "\\secret.bin")); Assert.True(fs.Has(P("lib")));
    }

    [Fact]
    public void A_full_uninstall_removes_the_program_tree_and_never_the_preserved_sentinels()
    {
        var (fs, svc, sut, _) = Make();
        fs.Dir(P("backend")); fs.File(P(@"backend\Hasm.Api.exe")); fs.File(P("manifest.json")); fs.File(Layout.DataDir + "\\keep.enc");
        svc.QuerySequence = [new(WinServiceState.Running, 0), new(WinServiceState.Stopped, 0)];
        var entries = new[] { new ProgramEntry(P("backend"), true, false, false), new ProgramEntry(P(@"backend\Hasm.Api.exe"), false, false, false), new ProgramEntry(P("manifest.json"), false, false, false) };
        var plan = UninstallPlanner.Build(Layout, entries, serviceRegistered: true);
        var res = UninstallRunner.Run(Layout, plan, sut);
        Assert.True(res.Ok, res.Code);
        Assert.False(fs.Has(Layout.ProgramRoot)); Assert.True(fs.Has(Layout.DataDir + "\\keep.enc")); Assert.Equal(0, fs.OpenHandles);
    }

    // ---- deletion
    [Fact]
    public void DeleteFile_on_a_link_removes_the_link_and_never_the_target_file_or_directory()
    {
        var (fs, _, sut, _) = Make();
        fs.File(Layout.DataDir + "\\keep.enc", "keep"); fs.Link(P("flink"), Layout.DataDir + "\\keep.enc", dirLink: false); fs.Link(P("dlink"), Layout.DataDir);
        sut.DeleteFile(P("flink")); sut.DeleteFile(P("dlink"));
        Assert.False(fs.Has(P("flink"))); Assert.False(fs.Has(P("dlink")));
        Assert.Equal("keep", fs.Text(Layout.DataDir + "\\keep.enc")); Assert.True(fs.Has(Layout.DataDir));
    }

    [Fact]
    public void DeleteEmptyDirectory_on_a_junction_removes_only_the_junction_and_on_a_real_directory_needs_it_empty()
    {
        var (fs, _, sut, _) = Make();
        fs.File(Layout.DataDir + "\\keep.enc"); fs.Link(P("dlink"), Layout.DataDir);
        sut.DeleteEmptyDirectory(P("dlink"));
        Assert.False(fs.Has(P("dlink"))); Assert.True(fs.Has(Layout.DataDir + "\\keep.enc"));
        fs.Dir(P("d")); fs.File(P(@"d\f")); Assert.Throws<IOException>(() => sut.DeleteEmptyDirectory(P("d"))); Assert.True(fs.Has(P(@"d\f")));
        fs.Nodes.Remove(P(@"d\f")); sut.DeleteEmptyDirectory(P("d")); Assert.False(fs.Has(P("d")));
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void Deletion_refuses_the_wrong_kind_a_missing_path_and_a_path_below_a_link()
    {
        var (fs, _, sut, _) = Make();
        fs.Dir(P("d")); fs.File(P("f"));
        Assert.Throws<IOException>(() => sut.DeleteFile(P("d"))); Assert.Throws<IOException>(() => sut.DeleteEmptyDirectory(P("f")));
        Assert.Throws<IOException>(() => sut.DeleteFile(P("missing")));
        fs.File(Layout.DataDir + "\\keep.enc"); fs.Link(P("lnk"), Layout.DataDir);
        Assert.Throws<IOException>(() => sut.DeleteFile(P(@"lnk\keep.enc"))); Assert.True(fs.Has(Layout.DataDir + "\\keep.enc"));
        Assert.Throws<IOException>(() => sut.DeleteFile(@"\\server\share\x")); Assert.Throws<IOException>(() => sut.DeleteEmptyDirectory("rel"));
        Assert.True(fs.Has(P("d")) && fs.Has(P("f"))); Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void An_os_failure_while_deleting_is_mapped_by_the_runner_to_its_step_failed_code()
    {
        var (fs, _, sut, _) = Make();
        fs.File(P("a.dll")); fs.FailMarkDelete = true;
        var plan = UninstallPlanner.Build(Layout, [new ProgramEntry(P("a.dll"), false, false, false)], false);
        var res = UninstallRunner.Run(Layout, plan, sut);
        Assert.Equal("uninstall_step_failed", res.Code); Assert.True(fs.Has(P("a.dll")));
    }

    // ---- service
    [Fact]
    public void StopService_is_idempotent_for_stopped_and_not_installed()
    {
        var (_, svc, sut, delays) = Make();
        sut.StopService(); Assert.Equal(0, svc.StopCalls);
        svc.QueryCalls = 0; svc.QuerySequence = [new(WinServiceState.NotInstalled, 0)]; sut.StopService(); Assert.Equal(0, svc.StopCalls); Assert.Empty(delays);
    }

    [Fact]
    public void StopService_requests_the_stop_then_waits_until_stopped()
    {
        var (_, svc, sut, delays) = Make();
        svc.QuerySequence = [new(WinServiceState.Running, 0), new(WinServiceState.StopPending, 0), new(WinServiceState.StopPending, 0), new(WinServiceState.Stopped, 0)];
        sut.StopService();
        Assert.Equal(1, svc.StopCalls); Assert.Equal(3, delays.Count); Assert.All(delays, d => Assert.Equal(TimeSpan.FromMilliseconds(5), d));
    }

    [Fact]
    public void StopService_waits_while_the_service_is_starting_and_sends_no_stop_control_until_it_runs()
    {
        var (_, svc, sut, delays) = Make(polls: 6);
        svc.QuerySequence = [new(WinServiceState.StartPending, 0), new(WinServiceState.StartPending, 0), new(WinServiceState.Running, 0), new(WinServiceState.StopPending, 0), new(WinServiceState.Stopped, 0)];
        svc.StopSequence = [new(WinServiceState.StopPending, 0)];
        sut.StopService();
        Assert.Equal(1, svc.StopCalls);                                                           // nothing sent while StartPending (Windows would answer 1061 and the uninstall aborted)
        Assert.Equal([3], svc.StopAtQuery);                                                     // sent on the third poll, the first that saw Running
        Assert.Equal(4, delays.Count);
    }

    [Fact]
    public void StopService_sends_the_stop_control_once_even_while_the_service_still_reports_running()
    {
        var (_, svc, sut, _) = Make(polls: 6);
        svc.QuerySequence = [new(WinServiceState.Running, 0), new(WinServiceState.Running, 0), new(WinServiceState.Running, 0), new(WinServiceState.Stopped, 0)];
        sut.StopService();
        Assert.Equal(1, svc.StopCalls);
    }

    [Fact]
    public void StopService_repeats_a_stop_answered_cannot_accept_control_on_a_later_poll_and_still_times_out_bounded()
    {
        var (_, svc, sut, _) = Make(polls: 6);
        svc.QuerySequence = [new(WinServiceState.Running, 0), new(WinServiceState.Running, 0), new(WinServiceState.StopPending, 0), new(WinServiceState.Stopped, 0)];
        svc.StopSequence = [new(WinServiceState.Other, Win32Services.ErrorServiceCannotAcceptCtrl), new(WinServiceState.StopPending, 0)];
        sut.StopService();
        Assert.Equal(2, svc.StopCalls);

        var (_, svc2, sut2, _) = Make(polls: 2);
        svc2.QuerySequence = [new(WinServiceState.Running, 0)];
        svc2.StopSequence = [new(WinServiceState.Other, Win32Services.ErrorServiceCannotAcceptCtrl)];
        Assert.Throws<InvalidOperationException>(() => sut2.StopService());                    // never accepts: bounded timeout, fail closed
        Assert.Equal(3, svc2.StopCalls);
    }

    [Fact]
    public void StopService_failures_throw_invalid_operation_which_the_runner_maps()
    {
        var (_, svc, sut, _) = Make(polls: 2);
        svc.QuerySequence = [new(WinServiceState.Running, 0)]; svc.StopResult = new(WinServiceState.Other, 5);
        Assert.Throws<InvalidOperationException>(() => sut.StopService());                      // access denied
        svc.StopResult = new(WinServiceState.StopPending, 0); svc.QueryCalls = 0;
        Assert.Throws<InvalidOperationException>(() => sut.StopService());                      // never stops: timeout after the bounded polls
        Assert.True(svc.QueryCalls <= 3);
        svc.QuerySequence = [new(WinServiceState.Other, 1722)]; svc.QueryCalls = 0;
        Assert.Throws<InvalidOperationException>(() => sut.StopService());                      // state unreadable
        svc.QuerySequence = [new(WinServiceState.Running, 0)]; svc.StopResult = new(WinServiceState.Other, Win32Services.ErrorServiceNotActive); svc.QueryCalls = 0;
        Assert.Throws<InvalidOperationException>(() => sut.StopService());                      // "not active" is tolerated per request but a service still reported running times out
    }

    [Fact]
    public void Unregister_requires_a_stopped_service_and_treats_gone_or_marked_as_done()
    {
        var (_, svc, sut, _) = Make();
        sut.UnregisterService(); Assert.Equal(1, svc.DeleteCalls);
        svc.QuerySequence = [new(WinServiceState.NotInstalled, 0)]; svc.QueryCalls = 0; sut.UnregisterService(); Assert.Equal(1, svc.DeleteCalls);
        svc.QuerySequence = [new(WinServiceState.Running, 0)]; svc.QueryCalls = 0; Assert.Throws<InvalidOperationException>(() => sut.UnregisterService()); Assert.Equal(1, svc.DeleteCalls);
        svc.QuerySequence = [new(WinServiceState.Stopped, 0)]; svc.QueryCalls = 0;
        foreach (var e in new[] { Win32Services.ErrorServiceMarkedForDelete, Win32Services.ErrorServiceDoesNotExist }) { svc.DeleteResult = new(WinServiceState.Other, e); sut.UnregisterService(); }
        svc.DeleteResult = new(WinServiceState.Other, 5); Assert.Throws<InvalidOperationException>(() => sut.UnregisterService());
        svc.QuerySequence = [new(WinServiceState.Other, 5)]; svc.QueryCalls = 0; Assert.Throws<InvalidOperationException>(() => sut.UnregisterService());
    }

    [Fact]
    public void Service_errors_reach_the_runner_as_uninstall_step_failed_before_any_file_is_touched()
    {
        var (fs, svc, sut, _) = Make();
        fs.File(P("a.dll")); svc.QuerySequence = [new(WinServiceState.Running, 0)]; svc.StopResult = new(WinServiceState.Other, 5);
        var plan = UninstallPlanner.Build(Layout, [new ProgramEntry(P("a.dll"), false, false, false)], serviceRegistered: true);
        var res = UninstallRunner.Run(Layout, plan, sut);
        Assert.Equal("uninstall_step_failed", res.Code); Assert.Equal(0, res.Done); Assert.True(fs.Has(P("a.dll")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(@"a\b")]
    [InlineData("a/b")]
    public void An_unacceptable_service_name_is_refused_at_construction(string name) =>
        Assert.Throws<ArgumentException>(() => new WindowsUninstallOps(new FakeWinFs(), new FakeWinServices(), name));

    // ---- native layouts and mappings (run on every host)
    [Fact]
    public void Native_struct_sizes_and_status_mappings_are_pinned()
    {
        Assert.Equal(8, Marshal.SizeOf<Win32Fs.AttributeTagInfo>());
        Assert.Equal(36, Marshal.SizeOf<Win32Services.ServiceStatusProcess>());
        Assert.Equal(28, Marshal.SizeOf<Win32Services.ServiceStatus>());
        Assert.Equal(WinStatus.NotFound, Win32Fs.Map(2)); Assert.Equal(WinStatus.PathNotFound, Win32Fs.Map(3)); Assert.Equal(WinStatus.AccessDenied, Win32Fs.Map(5));
        Assert.Equal(WinStatus.SharingViolation, Win32Fs.Map(32)); Assert.Equal(WinStatus.SharingViolation, Win32Fs.Map(33));
        Assert.Equal(WinStatus.AlreadyExists, Win32Fs.Map(80)); Assert.Equal(WinStatus.AlreadyExists, Win32Fs.Map(183)); Assert.Equal(WinStatus.DirectoryNotEmpty, Win32Fs.Map(145));
        Assert.Equal(WinStatus.Other, Win32Fs.Map(1234));
        Assert.Equal(WinServiceState.Stopped, Win32Services.MapState(1)); Assert.Equal(WinServiceState.StopPending, Win32Services.MapState(3)); Assert.Equal(WinServiceState.Running, Win32Services.MapState(4)); Assert.Equal(WinServiceState.Other, Win32Services.MapState(7));
    }

    [Fact]
    public void On_a_non_windows_host_the_production_seams_answer_uncertain_and_never_throw()
    {
        if (OperatingSystem.IsWindows()) return;
        Assert.Equal(WinStatus.Other, new Win32Fs().Open("C:\\x", WinAccess.Query, WinOpenMode.OpenExistingNoFollow).Status);
        Assert.False(new Win32Services().Query("HasmQL8NoSuchService").Ok);
    }

    [Fact]
    public void Path_helpers_list_ancestors_below_the_drive_root_and_compare_resolved_locations()
    {
        Assert.Equal([@"C:\a", @"C:\a\b"], WinPaths.Ancestors(@"C:\a\b\f.txt")); Assert.Empty(WinPaths.Ancestors(@"C:\f.txt"));
        Assert.True(WinPaths.SameLocation(@"\\?\c:\A\B", @"C:\a\b")); Assert.False(WinPaths.SameLocation(@"\\?\UNC\h\s\a", @"C:\a")); Assert.False(WinPaths.SameLocation(null, @"C:\a"));
    }
}
