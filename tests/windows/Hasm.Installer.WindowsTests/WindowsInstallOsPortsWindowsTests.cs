using System.Diagnostics;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Transaction;
using Hasm.Infrastructure.Installer.Windows;
using Xunit;

namespace Hasm.Installer.WindowsTests;

/// <summary>
/// Q-L22 evidence on a REAL Windows host (Windows-only project, owner decision 2026-12-19 PR 827 item H; it fails, never skips, elsewhere): a temporary directory the test creates itself and the unprivileged <c>mklink /J</c>. The ACL test applies a protected DACL for the CURRENT USER only to a directory it just created
/// and reads it back (no system folder, no other principal, no elevation). No service is created or touched (real service creation needs administrator rights and is NOT RUN anywhere).
/// </summary>
public sealed class WindowsInstallOsPortsWindowsTests
{
    public WindowsInstallOsPortsWindowsTests() => WindowsHostRequired.Check();

    private static string NewTemp()
    {
        var d = Path.Combine(Path.GetTempPath(), "hasm-ql22-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(d);
        return Path.GetFullPath(d);
    }

    private static void Junction(string link, string target)
    {
        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi)!; p.WaitForExit(); Assert.Equal(0, p.ExitCode);
    }

    private static void HardLink(string link, string existing)
    {
        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /H \"{link}\" \"{existing}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi)!; p.WaitForExit(); Assert.Equal(0, p.ExitCode);
    }

    /// <summary>Removes the junction itself first (rmdir removes the link, never its target), then the temporary tree; cleanup problems never mask an assertion.</summary>
    private static void Cleanup(string root)
    {
        try
        {
            var lk = Path.Combine(root, "lk");
            if (Directory.Exists(lk)) { using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c rmdir \"{lk}\"") { UseShellExecute = false, CreateNoWindow = true })!; p.WaitForExit(); }
            Directory.Delete(root, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    [Fact]
    public void File_system_port_on_real_ntfs_creates_new_overwrites_in_place_lists_and_removes_links_not_targets()
    {
        var root = NewTemp();
        try
        {
            var sut = new WindowsInstallFileSystem(new Win32Fs());
            var d = Path.Combine(root, "sub"); Assert.True(sut.CreateDirectoryExclusive(d)); Assert.False(sut.CreateDirectoryExclusive(d));
            var f = Path.Combine(d, "a.bin");
            Assert.True(sut.WriteFileExclusive(f, [1, 2, 3, 4, 5, 6])); Assert.False(sut.WriteFileExclusive(f, [9]));
            Assert.True(sut.OverwriteFile(f, [7, 8])); Assert.Equal(new byte[] { 7, 8 }, File.ReadAllBytes(f));
            Assert.Equal(new byte[] { 7, 8 }, sut.ReadAllBytes(f, 100)); Assert.Null(sut.ReadAllBytes(f, 1));
            Assert.Equal(new FsFacts(true, true, false, false), sut.Probe(d)); Assert.Equal(new FsFacts(false, false, false, false), sut.Probe(Path.Combine(root, "none")));
            Assert.Contains(new DirEntry("a.bin", false, false), sut.ListEntries(d)!);

            var target = Path.Combine(root, "target"); Directory.CreateDirectory(target); File.WriteAllText(Path.Combine(target, "keep.txt"), "keep");
            var link = Path.Combine(root, "link"); Junction(link, target);
            Assert.True(sut.Probe(link)!.IsReparsePoint); Assert.True(sut.AncestorReparsePoint(Path.Combine(link, "x")));
            Assert.False(sut.WriteFileExclusive(Path.Combine(link, "evil.bin"), [1])); Assert.False(File.Exists(Path.Combine(target, "evil.bin")));
            Assert.Null(sut.DirectoryExists(link)); Assert.False(sut.RemoveFile(Path.Combine(link, "keep.txt")));
            Assert.True(sut.RemoveEmptyDirectory(link)); Assert.False(Directory.Exists(link));
            Assert.Equal("keep", File.ReadAllText(Path.Combine(target, "keep.txt")));
            Assert.True(sut.RemoveFile(f)); Assert.True(sut.RemoveEmptyDirectory(d));
        }
        finally { Cleanup(root); }
    }

    [Fact]
    public void Overwrite_on_real_ntfs_is_an_atomic_replace_that_leaves_no_temporary_file_and_never_replaces_a_directory()
    {
        var root = NewTemp();
        try
        {
            var sut = new WindowsInstallFileSystem(new Win32Fs());
            var f = Path.Combine(root, "p.dll"); File.WriteAllBytes(f, new byte[100_000]);
            Assert.True(sut.OverwriteFile(f, [1, 2, 3])); Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(f));
            var big = Enumerable.Range(0, 200_000).Select(i => (byte)i).ToArray();
            Assert.True(sut.OverwriteFile(f, big)); Assert.Equal(big, File.ReadAllBytes(f));
            Assert.Equal([f], Directory.GetFileSystemEntries(root));                                       // no .hasm-new-* left
            // a reader holding the old file open with delete sharing keeps its old view; a reader without delete sharing makes the replace fail and nothing changes
            using (var blocker = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.False(sut.OverwriteFile(f, [9])); Assert.Equal(big.Length, blocker.Length);
            }
            Assert.Equal(big, File.ReadAllBytes(f)); Assert.Equal([f], Directory.GetFileSystemEntries(root));
            // hard links: the replace breaks the name away from the other link (which keeps the old content), so a hard link is never written through
            var hl = Path.Combine(root, "hardlink.dll"); HardLink(hl, f);
            Assert.True(sut.OverwriteFile(f, [5, 5])); Assert.Equal(new byte[] { 5, 5 }, File.ReadAllBytes(f)); Assert.Equal(big, File.ReadAllBytes(hl));
            Assert.True(sut.RemoveFile(hl)); File.WriteAllBytes(f, big);
            var d = Path.Combine(root, "dir"); Directory.CreateDirectory(d);
            Assert.False(sut.OverwriteFile(d, [1])); Assert.True(Directory.Exists(d)); Assert.Equal(2, Directory.GetFileSystemEntries(root).Length);
            Assert.False(sut.OverwriteFile(Path.Combine(root, "absent"), [1])); Assert.Equal(2, Directory.GetFileSystemEntries(root).Length);
            var t = Path.Combine(root, "t"); Directory.CreateDirectory(t); File.WriteAllText(Path.Combine(t, "keep"), "keep"); var lk = Path.Combine(root, "lk"); Junction(lk, t);
            Assert.False(sut.OverwriteFile(Path.Combine(lk, "keep"), [1])); Assert.Equal("keep", File.ReadAllText(Path.Combine(t, "keep")));
        }
        finally { Cleanup(root); }
    }

    [Fact]
    public void Hash_checked_removal_on_real_ntfs_deletes_only_the_exact_content_and_never_through_a_junction()
    {
        var root = NewTemp();
        try
        {
            var sut = new WindowsInstallFileSystem(new Win32Fs());
            var f = Path.Combine(root, "a.dll"); File.WriteAllText(f, "ours");
            string Sha(string t) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(t)));
            Assert.False(sut.RemoveFileIfSha256(f, Sha("other"))); Assert.True(File.Exists(f));
            Assert.True(sut.RemoveFileIfSha256(f, Sha("ours"))); Assert.False(File.Exists(f));
            var t = Path.Combine(root, "t"); Directory.CreateDirectory(t); File.WriteAllText(Path.Combine(t, "keep.dll"), "ours"); var lk = Path.Combine(root, "lk"); Junction(lk, t);
            Assert.False(sut.RemoveFileIfSha256(Path.Combine(lk, "keep.dll"), Sha("ours"))); Assert.True(File.Exists(Path.Combine(t, "keep.dll")));
            Assert.False(sut.RemoveFileIfSha256(Path.Combine(root, "gone.dll"), Sha("ours")));
            Assert.False(sut.RemoveFileIfSha256(t, Sha("ours"))); Assert.True(Directory.Exists(t));
        }
        finally { Cleanup(root); }
    }

    [Fact]
    public void Hash_checked_removal_on_real_ntfs_refuses_while_another_handle_is_open_for_write_and_deletes_after_it_closes()
    {
        var root = NewTemp();
        try
        {
            var sut = new WindowsInstallFileSystem(new Win32Fs());
            var f = Path.Combine(root, "a.dll"); File.WriteAllText(f, "ours");
            var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("ours")));
            using (var writer = new FileStream(f, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                Assert.False(sut.RemoveFileIfSha256(f, sha));                 // a concurrent writer: refused, nothing deleted
                Assert.True(File.Exists(f));
            }
            using (var reader = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                Assert.True(sut.RemoveFileIfSha256(f, sha));                  // a plain reader does not block it
            Assert.False(File.Exists(f));
        }
        finally { Cleanup(root); }
    }

    [Fact]
    public void Acl_port_on_real_ntfs_applies_a_protected_dacl_for_the_current_user_and_reads_it_back()
    {
        var root = NewTemp();
        try
        {
            var me = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
            var d = Path.Combine(root, "acl"); Directory.CreateDirectory(d);
            var sut = new WindowsAclApplier(new Win32Fs());
            var plan = new DirectoryAcl(me, true, [new AclEntry(me, AceType.Allow, AclPlan.RightsFor(AclLevel.Full), AceInheritance.All)]);
            Assert.True(sut.Apply(d, plan));
            var read = sut.Read(d)!;
            Assert.Equal(me, read.Owner); Assert.True(read.InheritanceProtected);
            var e = Assert.Single(read.Entries); Assert.Equal(me, e.Principal); Assert.Equal(AceInheritance.All, e.Inheritance); Assert.False(e.Inherited); Assert.Equal(AclLevel.Full, e.Level);
            Assert.False(sut.Apply(Path.Combine(root, "missing"), plan));
            var f = Path.Combine(root, "file"); File.WriteAllText(f, "x"); Assert.False(sut.Apply(f, plan)); Assert.Null(sut.Read(f));
            var t = Path.Combine(root, "t"); Directory.CreateDirectory(t); var lk = Path.Combine(root, "lk"); Junction(lk, t);
            Assert.False(sut.Apply(lk, plan)); Assert.Null(sut.Read(lk));
            Assert.False(sut.Apply(d, plan with { Entries = [new AclEntry(@"NoSuchDomainXyz\nobody", AceType.Allow, AceRights.Read, AceInheritance.All)] }));
            Assert.Equal(me, sut.Read(d)!.Entries[0].Principal);                      // the failed apply changed nothing
        }
        finally { Cleanup(root); }
    }

    private static int OtherProcessTouches(string file)
    {
        var psi = new ProcessStartInfo("cmd.exe", $"/c (echo x)>>\"{file}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi)!; p.WaitForExit(); return p.ExitCode;
    }

    [Fact]
    public void Lock_on_real_ntfs_excludes_a_second_instance_and_a_second_process_until_released()
    {
        var root = NewTemp();
        try
        {
            var layout = InstallLayout.Resolve(WindowsHostRequired.DefaultLayoutRequest()).Layout!;
            var file = Path.Combine(root, "journal.log.lock");
            var first = new WindowsInstallLock(new Win32Fs(), layout, file).TryAcquire();
            Assert.NotNull(first.Held);
            var second = new WindowsInstallLock(new Win32Fs(), layout, file).TryAcquire();
            Assert.Null(second.Held); Assert.True(second.Busy);
            Assert.NotEqual(0, OtherProcessTouches(file));                                           // another process cannot even open the file while the lock is held
            first.Held!.Dispose();
            Assert.Equal(0, OtherProcessTouches(file));                                              // released: the file is free again
            var again = new WindowsInstallLock(new Win32Fs(), layout, file).TryAcquire(); Assert.NotNull(again.Held); again.Held!.Dispose();
            var t = Path.Combine(root, "t"); Directory.CreateDirectory(t); var lk = Path.Combine(root, "lk"); Junction(lk, t);
            var viaLink = new WindowsInstallLock(new Win32Fs(), layout, Path.Combine(lk, "x.lock")).TryAcquire();
            Assert.Null(viaLink.Held); Assert.False(File.Exists(Path.Combine(t, "x.lock")));
        }
        finally { Cleanup(root); }
    }

    [Fact]
    public void Journal_on_real_ntfs_appends_a_chain_flushes_and_detects_tampering()
    {
        var root = NewTemp();
        try
        {
            var layout = InstallLayout.Resolve(WindowsHostRequired.DefaultLayoutRequest()).Layout!;
            var file = Path.Combine(root, "journal.log"); var sut = new WindowsInstallJournal(new Win32Fs(), layout, file);
            Assert.Empty(sut.Entries()!);
            var e0 = InstallJournalChain.Next(null, new string('a', 64)); var e1 = InstallJournalChain.Next(e0, new string('b', 64));
            Assert.True(sut.Append(e0)); Assert.True(sut.Append(e1)); Assert.False(sut.Append(e0));
            Assert.Equal([e0, e1], new WindowsInstallJournal(new Win32Fs(), layout, file).Entries());
            File.AppendAllText(file, "1 torn"); Assert.Equal([e0, e1], sut.Entries());
            File.WriteAllText(file, File.ReadAllText(file).Replace(new string('b', 64), new string('c', 64)));
            Assert.Null(sut.Entries());
            var t = Path.Combine(root, "t"); Directory.CreateDirectory(t); var lk = Path.Combine(root, "lk"); Junction(lk, t);
            Assert.False(new WindowsInstallJournal(new Win32Fs(), layout, Path.Combine(lk, "j.log")).Append(e0)); Assert.False(File.Exists(Path.Combine(t, "j.log")));
        }
        finally { Cleanup(root); }
    }
}
