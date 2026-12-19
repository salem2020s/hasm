using System.Diagnostics;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Windows;
using Xunit;

namespace Hasm.Installer.WindowsTests;

/// <summary>
/// Q-L8 evidence tests on a REAL Windows host (Windows-only project tests/windows/Hasm.Installer.WindowsTests, owner decision 2026-12-19 PR 827 item H; it fails, never skips, elsewhere). They use only a temporary directory they create themselves, junctions made with the unprivileged <c>mklink /J</c>, and the service control manager read-only
/// with a service name that does not exist: no real service is touched, nothing needs elevation.
/// </summary>
public sealed class WindowsInstallAdaptersWindowsTests
{
    public WindowsInstallAdaptersWindowsTests() => WindowsHostRequired.Check();

    private static string NewTemp()
    {
        var d = Path.Combine(Path.GetTempPath(), "hasm-ql8-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(d);
        return Path.GetFullPath(d);
    }

    private static void Junction(string link, string target)
    {
        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi)!; p.WaitForExit(); Assert.Equal(0, p.ExitCode);
    }

    [Fact]
    public void Config_files_on_real_ntfs_create_new_exclusive_read_and_delete_links_not_targets()
    {
        var root = NewTemp();
        try
        {
            var sut = new WindowsInstallConfigFiles(new Win32Fs());
            var f = Path.Combine(root, "hasm.settings.json");
            Assert.False(sut.Exists(f));
            Assert.Equal(InstallCreateOutcome.Created, sut.CreateNew(f, [1, 2, 3]));
            Assert.Equal(InstallCreateOutcome.AlreadyExisted, sut.CreateNew(f, [9]));
            Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(f)); Assert.Equal(new byte[] { 1, 2, 3 }, sut.ReadAll(f));

            // a junction at an ancestor: nothing is created, read or deleted through it
            var outside = Path.Combine(root, "outside"); Directory.CreateDirectory(outside); File.WriteAllText(Path.Combine(outside, "t.json"), "target");
            var jn = Path.Combine(root, "jn"); Junction(jn, outside);
            Assert.Throws<IOException>(() => sut.CreateNew(Path.Combine(jn, "new.json"), [1]));
            Assert.False(File.Exists(Path.Combine(outside, "new.json")));
            Assert.Null(sut.ReadAll(Path.Combine(jn, "t.json")));
            Assert.Throws<IOException>(() => sut.Delete(Path.Combine(jn, "t.json"))); Assert.True(File.Exists(Path.Combine(outside, "t.json")));

            // the junction as the leaf: deleting it removes the link itself and leaves the target and its content
            sut.Delete(jn);
            Assert.False(Directory.Exists(jn)); Assert.True(File.Exists(Path.Combine(outside, "t.json")));
            sut.Delete(f); Assert.False(File.Exists(f)); sut.Delete(f);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void Uninstall_ops_on_real_ntfs_probe_junctions_and_remove_links_without_touching_targets_and_service_control_for_a_missing_service_is_a_noop()
    {
        var root = NewTemp();
        try
        {
            var ops = new WindowsUninstallOps(new Win32Fs(), new Win32Services(), "HasmQL8NoSuchService", stopPolls: 1, pollInterval: TimeSpan.FromMilliseconds(1));
            var outside = Path.Combine(root, "outside"); Directory.CreateDirectory(outside); File.WriteAllText(Path.Combine(outside, "keep.txt"), "keep");
            var plain = Path.Combine(root, "plain.dll"); File.WriteAllText(plain, "x");
            var jn = Path.Combine(root, "jn"); Junction(jn, outside);

            Assert.Equal((false, false), ops.ProbeReparse(plain));
            Assert.Equal((true, false), ops.ProbeReparse(jn));
            var (leaf, anc) = ops.ProbeReparse(Path.Combine(jn, "keep.txt"));
            Assert.True(anc); Assert.False(leaf);
            Assert.Equal((null, false), ops.ProbeReparse(Path.Combine(root, "missing.dll")));

            Assert.Throws<IOException>(() => ops.DeleteFile(Path.Combine(jn, "keep.txt")));
            ops.DeleteEmptyDirectory(jn);
            Assert.False(Directory.Exists(jn)); Assert.Equal("keep", File.ReadAllText(Path.Combine(outside, "keep.txt")));
            ops.DeleteFile(plain); Assert.False(File.Exists(plain));
            Assert.Throws<IOException>(() => ops.DeleteEmptyDirectory(outside));          // not empty

            ops.StopService(); ops.UnregisterService();                                   // the service does not exist: read-only SCM queries, nothing changes
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
