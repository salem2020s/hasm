using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Windows;
using Xunit;

namespace Hasm.Infrastructure.Tests.Installer.Windows;

/// <summary>Q-L32: <see cref="WindowsInstallLock"/> over the in-memory seam.</summary>
public sealed class WindowsInstallLockTests
{
    private static readonly InstallLayout Layout = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;
    private const string Dir = @"C:\ProgramData\HASM-journal";
    private const string File = Dir + @"\install-journal.log.lock";

    private static (WindowsInstallLock Sut, FakeWinFs Fs) Make()
    {
        var fs = new FakeWinFs(); fs.Tree(Dir);
        return (new WindowsInstallLock(fs, Layout, File), fs);
    }

    [Fact]
    public void The_first_holder_gets_the_lock_a_second_attempt_is_busy_until_it_is_released()
    {
        var (sut, fs) = Make();
        var a = sut.TryAcquire();
        Assert.NotNull(a.Held); Assert.False(a.Busy);
        var b = sut.TryAcquire();
        Assert.Null(b.Held); Assert.True(b.Busy);
        a.Held!.Dispose();
        var c = sut.TryAcquire();
        Assert.NotNull(c.Held);                                                                    // an existing lock file is reused
        c.Held!.Dispose();
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void An_existing_lock_file_is_opened_exclusively_too_so_the_second_attempt_is_busy()
    {
        var (sut, fs) = Make();
        fs.File(File);                                                                             // left over from an earlier run
        using var held = sut.TryAcquire().Held;
        Assert.NotNull(held);
        var second = sut.TryAcquire();
        Assert.Null(second.Held); Assert.True(second.Busy);
    }

    [Fact]
    public void A_second_instance_over_the_same_file_is_busy_as_a_second_process_would_be()
    {
        var (sut, fs) = Make();
        using var held = sut.TryAcquire().Held;
        var other = new WindowsInstallLock(fs, Layout, File).TryAcquire();
        Assert.Null(other.Held); Assert.True(other.Busy);
    }

    [Fact]
    public void An_unreadable_location_a_directory_a_link_or_a_moved_location_is_not_established_and_never_busy()
    {
        var (sut, fs) = Make();
        fs.OpenError[File] = WinStatus.AccessDenied;
        var denied = sut.TryAcquire(); Assert.Null(denied.Held); Assert.False(denied.Busy);
        fs.OpenError.Clear();
        fs.Dir(File);
        var dir = sut.TryAcquire(); Assert.Null(dir.Held); Assert.False(dir.Busy); fs.Nodes.Remove(File);
        fs.File(@"C:\ProgramData\target", "x"); fs.Link(File, @"C:\ProgramData\target", dirLink: false);
        var link = sut.TryAcquire(); Assert.Null(link.Held); Assert.False(link.Busy); fs.Nodes.Remove(File);
        fs.NullFinalPath = true;
        var moved = sut.TryAcquire(); Assert.Null(moved.Held); Assert.False(moved.Busy);
        Assert.Equal(0, fs.OpenHandles);                                                           // every refused attempt closed its handle
    }

    [Fact]
    public void Nothing_is_opened_or_created_below_a_link()
    {
        var fs = new FakeWinFs(); fs.Tree(@"C:\ProgramData"); fs.Tree(@"C:\target"); fs.Link(Dir, @"C:\target");
        var r = new WindowsInstallLock(fs, Layout, File).TryAcquire();
        Assert.Null(r.Held); Assert.False(r.Busy);
        Assert.DoesNotContain(fs.Nodes.Keys, k => k.StartsWith(@"C:\target\", StringComparison.OrdinalIgnoreCase)); Assert.Empty(fs.Deleted);
    }

    [Fact]
    public void A_missing_directory_is_not_established()
    {
        var fs = new FakeWinFs(); fs.Tree(@"C:\ProgramData");
        var r = new WindowsInstallLock(fs, Layout, File).TryAcquire();
        Assert.Null(r.Held); Assert.False(r.Busy);
    }

    [Theory]
    [InlineData(@"C:\Program Files\HASM\x.lock")]
    [InlineData(@"C:\ProgramData\HASM\config\x.lock")]
    [InlineData(@"C:\ProgramData\HASM\secrets\x.lock")]
    [InlineData(@"C:\ProgramData\HASM\data\x.lock")]
    [InlineData(@"C:\ProgramData\HASM\logs\x.lock")]
    [InlineData(@"relative\x.lock")]
    public void The_lock_file_cannot_live_in_a_preserved_area_the_program_folder_or_at_an_unusable_path(string path) =>
        Assert.Throws<ArgumentException>(() => new WindowsInstallLock(new FakeWinFs(), Layout, path));
}
