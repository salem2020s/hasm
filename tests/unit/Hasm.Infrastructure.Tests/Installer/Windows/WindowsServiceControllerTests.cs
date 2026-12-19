using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Transaction;
using Hasm.Infrastructure.Installer.Windows;
using Xunit;

namespace Hasm.Infrastructure.Tests.Installer.Windows;

/// <summary>Q-L22: <see cref="WindowsServiceController"/> over the fake service seam: virtual account without a password, null when unknown, bounded start, one stop/unregister logic. No real service is created or touched.</summary>
public sealed class WindowsServiceControllerTests
{
    private static readonly InstallLayout Layout = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;
    private static string Name => Layout.ServiceName;
    private static ServiceSpec Spec(string? account = null, string? binary = null, string? name = null) => new(name ?? Name, account ?? @"NT SERVICE\" + Name, binary ?? Layout.ProgramRoot + @"\Hasm.Api.exe", Layout.LogsDir);

    private static (WindowsServiceController Sut, FakeWinServices Svc, List<TimeSpan> Delays) Make(int polls = 5)
    {
        var svc = new FakeWinServices(); var delays = new List<TimeSpan>();
        return (new WindowsServiceController(new FakeWinFs(), svc, Layout, polls, TimeSpan.FromSeconds(1), delays.Add), svc, delays);
    }

    [Fact]
    public void The_virtual_account_of_the_layout_is_the_default_service_account()
    {
        Assert.Equal(@"NT SERVICE\HASM", WindowsServiceController.VirtualAccount("HASM"));
        Assert.Equal(WindowsServiceController.VirtualAccount(Name), Layout.ServiceAccount);
    }

    [Fact]
    public void Register_creates_the_service_under_the_virtual_account_with_a_quoted_validated_binary_and_no_password()
    {
        var (sut, svc, _) = Make();
        Assert.True(sut.Register(Spec()));
        var c = Assert.Single(svc.Created);
        Assert.Equal((Name, "\"" + Layout.ProgramRoot + "\\Hasm.Api.exe\"", @"NT SERVICE\" + Name), c);
        Assert.Empty(typeof(IWinServices).GetMethods().SelectMany(m => m.GetParameters()).Where(p => p.Name!.Contains("password", StringComparison.OrdinalIgnoreCase)));   // the seam has no password parameter at all
    }

    [Theory]
    [InlineData(@"NT AUTHORITY\SYSTEM", null, null)]
    [InlineData(@".\someuser", null, null)]
    [InlineData(@"NT SERVICE\OTHER", null, null)]
    [InlineData(null, @"C:\Windows\System32\cmd.exe", null)]
    [InlineData(null, @"C:\Program Files\HASM\..\evil.exe", null)]
    [InlineData(null, @"relative.exe", null)]
    [InlineData(null, null, "SomeOtherService")]
    public void Register_and_configure_refuse_any_other_account_name_or_a_binary_outside_the_program_folder_and_touch_nothing(string? account, string? binary, string? name)
    {
        var (sut, svc, _) = Make();
        var spec = Spec(account, binary, name);
        Assert.False(sut.Register(spec)); Assert.False(sut.Configure(spec));
        Assert.Empty(svc.Created); Assert.Empty(svc.Changed);
    }

    [Fact]
    public void The_program_root_itself_is_not_a_service_binary_and_a_null_spec_is_refused()
    {
        var (sut, svc, _) = Make();
        Assert.False(sut.Register(Spec(binary: Layout.ProgramRoot))); Assert.False(sut.Register(null!)); Assert.Empty(svc.Created);
    }

    [Fact]
    public void Register_and_configure_report_false_when_the_manager_refuses()
    {
        var (sut, svc, _) = Make();
        svc.CreateResult = new(WinServiceState.Other, Win32Services.ErrorServiceExists); Assert.False(sut.Register(Spec()));
        svc.ChangeResult = new(WinServiceState.Other, 5); Assert.False(sut.Configure(Spec()));
        svc.ChangeResult = new(WinServiceState.Other, 0); Assert.True(sut.Configure(Spec())); Assert.Equal(2, svc.Changed.Count);
    }

    [Fact]
    public void Exists_and_running_state_are_null_when_unknown_and_never_a_guess_for_pending_states()
    {
        var (sut, svc, _) = Make();
        svc.QuerySequence = [new(WinServiceState.NotInstalled, 0)]; Assert.False(sut.Exists(Name)); Assert.Null(sut.IsRunning(Name));
        svc.QueryCalls = 0; svc.QuerySequence = [new(WinServiceState.Running, 0)]; Assert.True(sut.Exists(Name)); Assert.True(sut.IsRunning(Name));
        svc.QuerySequence = [new(WinServiceState.Stopped, 0)]; Assert.True(sut.Exists(Name)); Assert.False(sut.IsRunning(Name));
        svc.QuerySequence = [new(WinServiceState.StopPending, 0)]; Assert.True(sut.Exists(Name)); Assert.Null(sut.IsRunning(Name));
        svc.QuerySequence = [new(WinServiceState.StartPending, 0)]; Assert.Null(sut.IsRunning(Name));
        svc.QuerySequence = [new(WinServiceState.Other, 5)]; Assert.Null(sut.Exists(Name)); Assert.Null(sut.IsRunning(Name));
        Assert.Null(sut.Exists("OtherService")); Assert.Null(sut.IsRunning("OtherService"));
    }

    [Fact]
    public void Current_returns_the_registered_binary_and_account_unquoted_or_null()
    {
        var (sut, svc, _) = Make();
        svc.ConfigResult = new("\"" + Layout.ProgramRoot + "\\Hasm.Api.exe\"", @"NT SERVICE\" + Name, 0);
        var s = sut.Current(Name)!;
        Assert.Equal(new ServiceSpec(Name, @"NT SERVICE\" + Name, Layout.ProgramRoot + @"\Hasm.Api.exe", Layout.LogsDir), s);
        svc.ConfigResult = new(null, null, 1060); Assert.Null(sut.Current(Name));
        svc.ConfigResult = new("x", null, 0); Assert.Null(sut.Current(Name));
        Assert.Null(sut.Current("OtherService"));
    }

    [Fact]
    public void Start_requests_a_start_only_for_a_stopped_service_and_waits_a_bounded_time_for_running()
    {
        var (sut, svc, delays) = Make(5);
        svc.QuerySequence = [new(WinServiceState.Stopped, 0), new(WinServiceState.StartPending, 0), new(WinServiceState.StartPending, 0), new(WinServiceState.Running, 0)];
        Assert.True(sut.Start(Name)); Assert.Equal(1, svc.StartCalls); Assert.Equal(2, delays.Count);
        var (sut2, svc2, _) = Make(); svc2.QuerySequence = [new(WinServiceState.Running, 0)];
        Assert.True(sut2.Start(Name)); Assert.Equal(0, svc2.StartCalls);                       // already running: nothing requested
    }

    [Fact]
    public void Start_fails_when_refused_when_it_falls_back_to_stopped_or_when_it_does_not_finish_in_time()
    {
        var (a, sa, _) = Make(); sa.QuerySequence = [new(WinServiceState.Stopped, 0)]; sa.StartResult = new(WinServiceState.Other, 5); Assert.False(a.Start(Name));
        var (b, sb, _) = Make(); sb.QuerySequence = [new(WinServiceState.Stopped, 0)]; Assert.False(b.Start(Name));      // the request was accepted but the service stays stopped
        var (c, sc, dc) = Make(3); sc.QuerySequence = [new(WinServiceState.Stopped, 0), new(WinServiceState.StartPending, 0)]; Assert.False(c.Start(Name)); Assert.Equal(3, dc.Count);
        var (d, sd, _) = Make(); sd.QuerySequence = [new(WinServiceState.NotInstalled, 0)]; Assert.False(d.Start(Name)); Assert.Equal(0, sd.StartCalls);
        var (e, se, _) = Make(); se.QuerySequence = [new(WinServiceState.StopPending, 0)]; Assert.False(e.Start(Name));
        var (f, sf, _) = Make(); Assert.False(f.Start("OtherService")); Assert.Equal(0, sf.QueryCalls);
        var (g, sg, _) = Make(); sg.QuerySequence = [new(WinServiceState.Stopped, 0)]; sg.StartResult = new(WinServiceState.Other, Win32Services.ErrorServiceAlreadyRunning);
        sg.QuerySequence = [new(WinServiceState.Stopped, 0), new(WinServiceState.Running, 0)]; Assert.True(g.Start(Name));
    }

    [Fact]
    public void Stop_and_unregister_use_the_reviewed_uninstall_logic_and_report_false_instead_of_throwing()
    {
        var (sut, svc, _) = Make();
        svc.QuerySequence = [new(WinServiceState.Stopped, 0)];
        Assert.True(sut.Stop(Name)); Assert.Equal(0, svc.StopCalls);
        Assert.True(sut.Unregister(Name)); Assert.Equal(1, svc.DeleteCalls);
        var (b, sb, _) = Make(2); sb.QuerySequence = [new(WinServiceState.Running, 0)]; sb.StopResult = new(WinServiceState.Running, 0);
        Assert.False(b.Stop(Name));                                                               // never stops within the bound
        Assert.False(b.Unregister(Name)); Assert.Equal(0, sb.DeleteCalls);                        // a running service is never unregistered
        Assert.False(sut.Stop("OtherService")); Assert.False(sut.Unregister("OtherService"));
    }
}
