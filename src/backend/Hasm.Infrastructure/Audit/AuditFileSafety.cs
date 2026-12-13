using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Hasm.Infrastructure.Backup;

namespace Hasm.Infrastructure.Audit;

// Phase 4.6 S3b/S4: path safety and atomic, never-overwriting file creation for audit export files and their protected copies. Reuses the 4.3 destination link check (BackupDestinations.LinkOnPath).
// Codes are fixed strings, never paths or exception text. Nothing here ever deletes or replaces an existing file; only a temporary file this call created itself is removed on failure.

public static class AuditFileSafety
{
    public const string TempMarker = ".tmp-";

    /// <summary>True when any path segment (either separator) is "..": refused outright, even if it would resolve inside the parent.</summary>
    public static bool HasTraversal(string path) => path.Split('/', '\\').Any(s => s == "..");

    /// <summary>Checks a directory: absolute, no traversal, exists, no link on the path, not writable by group/others. Returns a stable code or null when safe.</summary>
    public static string? CheckDirectory(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || directory.Contains('\0')) return "path_invalid";
        if (!Path.IsPathFullyQualified(directory)) return "path_not_absolute";
        if (HasTraversal(directory)) return "path_traversal";
        try
        {
            var full = Path.GetFullPath(directory);
            if (!Directory.Exists(full)) return File.Exists(full) ? "path_invalid" : "parent_missing";
            if (BackupDestinations.LinkOnPath(full)) return "symbolic_link_refused";
            if (new DirectoryInfo(full).Attributes.HasFlag(FileAttributes.ReparsePoint)) return "symbolic_link_refused";
            try { AuditFilePermissions.EnsureNotWritableByOthers(full); }
            catch (AuditUnavailableException) { return "parent_writable_by_others"; }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return "path_invalid"; }
    }

    /// <summary>Checks a file that must not exist yet: absolute, no traversal, safe parent directory, nothing (not even a dangling link) at the name. Returns a stable code or null.</summary>
    public static string? CheckNewFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0')) return "path_invalid";
        if (!Path.IsPathFullyQualified(path)) return "path_not_absolute";
        if (HasTraversal(path)) return "path_traversal";
        try
        {
            var full = Path.GetFullPath(path);
            var name = Path.GetFileName(full);
            var parent = Path.GetDirectoryName(full);
            if (name.Length == 0 || parent is null || path.EndsWith('/') || path.EndsWith('\\')) return "path_invalid";
            if (name.Contains(TempMarker, StringComparison.Ordinal) && name.StartsWith('.')) return "path_invalid";
            if (CheckDirectory(parent) is { } parentProblem) return parentProblem;
            if (BackupDestinations.LinkOnPath(full)) return "symbolic_link_refused";
            var info = new FileInfo(full);
            if (info.LinkTarget is not null || info.Exists || Directory.Exists(full)) return "already_exists";
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return "path_invalid"; }
    }

    /// <summary>
    /// Writes <paramref name="content"/> to a NEW file: temporary file in the same directory (created exclusively, owner-only 0600 on Unix, written through), flushed to disk, then renamed to the final name WITHOUT overwrite.
    /// Returns null on success or a stable code. On any failure the temporary file is removed; an existing file is never touched.
    /// </summary>
    public static string? WriteNewAtomic(string path, byte[] content)
    {
        if (CheckNewFile(path) is { } problem) return problem;
        var full = Path.GetFullPath(path);
        var temp = Path.Combine(Path.GetDirectoryName(full)!, "." + Path.GetFileName(full) + TempMarker + Guid.NewGuid().ToString("N"));
        try
        {
            using (var fs = CreateOwnerOnly(temp)) { fs.Write(content); fs.Flush(flushToDisk: true); }
            if (new FileInfo(full).Exists || new FileInfo(full).LinkTarget is not null) { TryDelete(temp); return "already_exists"; }
            File.Move(temp, full, overwrite: false);
            return null;
        }
        catch (IOException) when (File.Exists(full)) { TryDelete(temp); return "already_exists"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { TryDelete(temp); return "write_failed"; }
    }

    /// <summary>
    /// Creates the file exclusively and owner-only FROM THE START: Unix mode 0600; on Windows an explicit protected ACL (no inherited entries, full control for the current user only) is passed to the
    /// creation call itself, so the content is never readable under the directory's inherited ACL (audit details can contain personal data). The rename keeps the security descriptor.
    /// </summary>
    private static FileStream CreateOwnerOnly(string path)
    {
        if (OperatingSystem.IsWindows()) return CreateOwnerOnlyWindows(path);
        var o = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, Options = FileOptions.WriteThrough, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite };
        return new FileStream(path, o);
    }

    /// <summary>The owner-only ACL applied at creation on Windows (also used by the Windows-only test).</summary>
    [SupportedOSPlatform("windows")]
    internal static FileSecurity OwnerOnlySecurity()
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        using var me = WindowsIdentity.GetCurrent();
        security.AddAccessRule(new FileSystemAccessRule(me.User!, FileSystemRights.FullControl, AccessControlType.Allow));
        return security;
    }

    [SupportedOSPlatform("windows")]
    private static FileStream CreateOwnerOnlyWindows(string path) =>
        new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write | FileSystemRights.Read, FileShare.None, 4096, FileOptions.WriteThrough, OwnerOnlySecurity());

    private static void TryDelete(string temp) { try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    [DllImport("libc", SetLastError = true)] private static extern int statx(int dirfd, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, byte[] buf);
    [DllImport("libc", EntryPoint = "open", SetLastError = true)] private static extern int OpenFd([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    /// <summary>Test seams (LW-46 D1/D2). <see cref="AfterTypeCheckHook"/> runs between the type check and the open (a FIFO planted there must not hang the tool); <see cref="ForceStatxUnavailable"/> simulates glibc older than 2.28.</summary>
    [ThreadStatic] internal static Action<string>? AfterTypeCheckHook;
    [ThreadStatic] internal static bool ForceStatxUnavailable;

    /// <summary>
    /// Linux only: the S_IFMT bits of the entry (statx(2); struct statx has an architecture-independent layout, stx_mode at offset 28), or null when it does not exist. Any other failure throws IOException.
    /// <paramref name="fd"/> &gt;= 0 asks about the open descriptor itself (AT_EMPTY_PATH) instead of the path (AT_SYMLINK_NOFOLLOW). Returns false when statx is unavailable (glibc older than 2.28, LW-46 D2): the caller then uses the portable checks.
    /// </summary>
    [SupportedOSPlatform("linux")]
    private static bool TryLinuxFileType(string path, int fd, out int? type)
    {
        type = null;
        if (ForceStatxUnavailable) return false;
        var buf = new byte[256];
        int rc;
        try { rc = fd >= 0 ? statx(fd, "", 0x1000 /* AT_EMPTY_PATH */, 0x1 /* STATX_TYPE */, buf) : statx(-100 /* AT_FDCWD */, path, 0x100 /* AT_SYMLINK_NOFOLLOW */, 0x1 /* STATX_TYPE */, buf); }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { return false; }
        if (rc != 0)
        {
            if (fd < 0 && Marshal.GetLastWin32Error() == 2 /* ENOENT */) return true;
            // statx(2) itself missing in the kernel (ENOSYS): same as unavailable
            if (Marshal.GetLastWin32Error() == 38 /* ENOSYS */) return false;
            throw new IOException("file_unreadable");
        }
        type = BitConverter.ToUInt16(buf, 28) & 0xF000;
        return true;
    }

    /// <summary>
    /// Opens read-only with O_NONBLOCK | O_NOFOLLOW | O_CLOEXEC, so that a FIFO (or a link) swapped in after the type check can never block the tool in open(2). Returns null if the open fails (the caller reports file_unreadable).
    /// O_NONBLOCK and O_CLOEXEC are the same on every Linux architecture; O_NOFOLLOW is 0x20000 on x86/x64 and 0x8000 on the architectures using the generic or powerpc values (arm, arm64, ppc64le, s390x, riscv64, loongarch64). Any other architecture fails closed (the file is refused).
    /// </summary>
    [SupportedOSPlatform("linux")]
    private static FileStream? OpenNonBlocking(string full)
    {
        int noFollow;
        switch (RuntimeInformation.ProcessArchitecture)
        {
            case Architecture.X64: case Architecture.X86: noFollow = 0x20000; break;
            case Architecture.Arm: case Architecture.Armv6: case Architecture.Arm64: case Architecture.Ppc64le: case Architecture.S390x: case Architecture.RiscV64: case Architecture.LoongArch64: noFollow = 0x8000; break;
            default: return null;   // unknown flag value: refuse rather than open without O_NOFOLLOW
        }
        int fd;
        try { fd = OpenFd(full, 0 /* O_RDONLY */ | 0x800 /* O_NONBLOCK */ | noFollow | 0x80000 /* O_CLOEXEC */); }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { return null; }
        if (fd < 0) return null;
        var handle = new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)fd, ownsHandle: true);
        try
        {
            // the descriptor decides, not the earlier path check
            if (TryLinuxFileType("", fd, out var t) && t != 0x8000) { handle.Dispose(); return null; }
            return new FileStream(handle, FileAccess.Read, 1, false);
        }
        catch { handle.Dispose(); throw; }
    }

    public static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>
    /// Reads an existing REGULAR file (never through a link) up to <paramref name="maxBytes"/>. Returns null bytes and a code on refusal. Not a regular file (<c>not_a_regular_file</c>): on Linux the file type is checked
    /// with statx(2) before opening (anything but a regular file is refused); everywhere a directory, a Windows device and any entry that reports size 0 (an empty file is never an export; character and block devices, FIFOs, sockets and procfs entries report size 0, so they are refused BEFORE they are opened and a FIFO
    /// can never block the tool). The read itself is bounded: it stops after the reported length plus one byte, and a file whose content does not match its reported length is refused (<c>file_changed_while_reading</c>).
    /// </summary>
    public static (byte[]? Bytes, string? Code) ReadRegularFile(string path, long maxBytes)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0')) return (null, "path_invalid");
        if (!Path.IsPathFullyQualified(path)) return (null, "path_not_absolute");
        if (HasTraversal(path)) return (null, "path_traversal");
        try
        {
            var full = Path.GetFullPath(path);
            if (BackupDestinations.LinkOnPath(full)) return (null, "symbolic_link_refused");
            if (OperatingSystem.IsLinux() && TryLinuxFileType(full, -1, out var linuxType))
            {
                // the file TYPE, not following a final link: a device, FIFO, socket or directory is never opened
                switch (linuxType)
                {
                    case null: return (null, "file_missing");
                    case 0x8000: break;                                   // S_IFREG
                    case 0xA000: return (null, "symbolic_link_refused");  // S_IFLNK
                    default: return (null, "not_a_regular_file");
                }
            }
            if (Directory.Exists(full)) return (null, "not_a_regular_file");
            var info = new FileInfo(full);
            if (!info.Exists) return (null, "file_missing");
            if (info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Attributes.HasFlag(FileAttributes.Device)) return (null, "not_a_regular_file");
            if (info.Length == 0) return (null, "not_a_regular_file");
            if (info.Length > maxBytes) return (null, "file_too_large");
            AfterTypeCheckHook?.Invoke(full);
            using var fs = OperatingSystem.IsLinux()
                ? OpenNonBlocking(full)
                : new FileStream(full, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read });
            if (fs is null) return (null, "not_a_regular_file");
            var expected = info.Length;
            var buffer = new byte[expected + 1];
            var total = 0;
            while (total < buffer.Length)
            {
                var n = fs.Read(buffer, total, buffer.Length - total);
                if (n == 0) break;
                total += n;
            }
            if (total != expected) return (null, "file_changed_while_reading");
            return (buffer[..total], null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return (null, "file_unreadable"); }
    }
}

public sealed record AuditCopyResult(bool Ok, string Code, string? Sha256 = null);

/// <summary>S4 protected external copy: byte-exact copy of the bytes that were just verified, atomic, never overwriting, with a <c>.sha256</c> sidecar and a read-back check. The source is never modified or deleted.</summary>
public static class AuditCopier
{
    public const string SidecarExtension = ".sha256";

    public static AuditCopyResult CopyVerified(byte[] verifiedBytes, string fileName, string destinationDirectory, Action<string>? afterCopyHook = null)
    {
        if (fileName.Length == 0 || fileName != Path.GetFileName(fileName) || fileName.StartsWith('.') || fileName.Contains('\0')) return new(false, "file_name_invalid");
        if (AuditFileSafety.CheckDirectory(destinationDirectory) is { } dirProblem) return new(false, dirProblem);
        var dest = Path.Combine(Path.GetFullPath(destinationDirectory), fileName);
        var sidecar = dest + SidecarExtension;
        if (AuditFileSafety.CheckNewFile(dest) is { } p1) return new(false, p1);
        if (AuditFileSafety.CheckNewFile(sidecar) is { } p2) return new(false, p2);

        var hash = AuditFileSafety.Sha256Hex(verifiedBytes);
        if (AuditFileSafety.WriteNewAtomic(dest, verifiedBytes) is { } w1) return new(false, w1);
        var line = System.Text.Encoding.UTF8.GetBytes($"{hash}  {fileName}\n");
        if (AuditFileSafety.WriteNewAtomic(sidecar, line) is { } w2) { TryRemoveOwn(dest); return new(false, w2); }

        afterCopyHook?.Invoke(dest);   // test seam: simulates a damaged destination between write and read-back
        // read back the copy (not the in-memory bytes) and compare with the hash of what was verified
        var (back, code) = AuditFileSafety.ReadRegularFile(dest, verifiedBytes.LongLength + 1);
        if (back is null || !string.Equals(AuditFileSafety.Sha256Hex(back), hash, StringComparison.Ordinal))
        {
            // both files were created by this call: remove them so no unverified copy stays behind
            TryRemoveOwn(dest); TryRemoveOwn(sidecar);
            return new(false, back is null ? code ?? "copy_unreadable" : "copy_hash_mismatch");
        }
        return new(true, "copied", hash);
    }

    private static void TryRemoveOwn(string path) { try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
}
