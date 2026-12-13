using System.Security.Cryptography;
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
            var o = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, Options = FileOptions.WriteThrough };
            if (!OperatingSystem.IsWindows()) o.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var fs = new FileStream(temp, o)) { fs.Write(content); fs.Flush(flushToDisk: true); }
            if (new FileInfo(full).Exists || new FileInfo(full).LinkTarget is not null) { TryDelete(temp); return "already_exists"; }
            File.Move(temp, full, overwrite: false);
            return null;
        }
        catch (IOException) when (File.Exists(full)) { TryDelete(temp); return "already_exists"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { TryDelete(temp); return "write_failed"; }
    }

    private static void TryDelete(string temp) { try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    public static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>Reads an existing regular file (never through a link) up to <paramref name="maxBytes"/>. Returns null bytes and a code on refusal.</summary>
    public static (byte[]? Bytes, string? Code) ReadRegularFile(string path, long maxBytes)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0')) return (null, "path_invalid");
        if (!Path.IsPathFullyQualified(path)) return (null, "path_not_absolute");
        if (HasTraversal(path)) return (null, "path_traversal");
        try
        {
            var full = Path.GetFullPath(path);
            if (BackupDestinations.LinkOnPath(full)) return (null, "symbolic_link_refused");
            var info = new FileInfo(full);
            if (!info.Exists) return (null, "file_missing");
            if (info.Length > maxBytes) return (null, "file_too_large");
            return (File.ReadAllBytes(full), null);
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
