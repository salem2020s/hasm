using System.IO.Compression;
using System.Security.Cryptography;

namespace Hasm.Infrastructure.Updates;

/// <summary>A refusal of the update apply machinery (staging, journal, engine; Phase 4.4 D-175/D-176). The code is a stable identifier; no path or package text is echoed.</summary>
public class UpdateApplyException : Exception
{
    public UpdateApplyException(string code) : base("The update could not be applied.") { Code = code; }
    /// <summary>With a DIAGNOSTIC (operation, exception type, PostgreSQL SqlState and scrubbed server text): never a connection string, password or path. The stable <see cref="Code"/> stays what the tool prints.</summary>
    public UpdateApplyException(string code, string diagnostic, Exception? inner) : base("The update could not be applied. [" + diagnostic + "]", inner) { Code = code; Diagnostic = diagnostic; }
    public string Code { get; }
    public string? Diagnostic { get; }
}

public sealed record UpdateStagingResult(UpdateManifest Manifest, string SigningKeyId, string StagingDirectory, IReadOnlyList<string> Files);

/// <summary>
/// Extracts a VERIFIED update package into a private staging folder (D-171 reading rules). Nothing is extracted before the whole package verified under the installed trust
/// (<see cref="UpdatePackageVerifier.Verify"/>); every listed entry is then streamed into a NEW file (CreateNew: an existing file or link is never overwritten or followed), hashed over the same bytes and cut at its declared size plus one,
/// so a package that changes between the verification and the extraction (a file replaced under us) is still caught by the signed digests. A failure deletes the staging folder. Nothing is executed.
/// No network, no key handling beyond the verification the verifier already does.
/// </summary>
public static class UpdateStaging
{
    public static UpdateStagingResult Extract(string packagePath, UpdateTrust installedTrust, UpdateEnvironment? environment, string stagingRoot, string updateId) =>
        Extract(packagePath, installedTrust, environment, stagingRoot, updateId, null);

    /// <summary><paramref name="afterVerified"/> is a test seam: it receives the verified package stream and returns the stream the entries are then read from (simulates a package whose bytes change between verification and extraction).</summary>
    internal static UpdateStagingResult Extract(string packagePath, UpdateTrust installedTrust, UpdateEnvironment? environment, string stagingRoot, string updateId, Func<Stream, Stream>? afterVerified)
    {
        if (!UpdateWorkspace.IsSafeId(updateId)) throw new UpdateApplyException("update_id_invalid");
        UpdateWorkspace.RequireAbsolute(stagingRoot);
        if (!File.Exists(packagePath)) throw new UpdatePackageException("package_missing");
        FileStream fs;
        try { fs = new FileStream(packagePath, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new UpdatePackageException("package_unreadable"); }
        using (fs)
        {
            var verified = UpdatePackageVerifier.Verify(fs, installedTrust, environment);
            var root = Path.GetFullPath(stagingRoot);
            UpdateWorkspace.CreatePrivateDirectory(root);
            var dest = Path.Combine(root, updateId);
            if (Directory.Exists(dest) || File.Exists(dest)) throw new UpdateApplyException("staging_exists");
            UpdateWorkspace.CreatePrivateDirectory(dest);
            try
            {
                fs.Position = 0;
                var files = new List<string>();
                var source = afterVerified is null ? fs : afterVerified(fs);
                using var zip = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
                foreach (var entry in verified.Manifest.Entries)
                {
                    var zipEntry = zip.GetEntry(entry.Path) ?? throw new UpdatePackageException("package_entry_missing");
                    var target = UpdateWorkspace.ResolveInside(dest, entry.Path);
                    UpdateWorkspace.CreateParentsInside(dest, target);
                    CopyVerified(zipEntry, entry, target);
                    files.Add(entry.Path);
                }
                return new UpdateStagingResult(verified.Manifest, verified.SigningKeyId, dest, files);
            }
            catch
            {
                UpdateWorkspace.DeleteTree(dest);
                throw;
            }
        }
    }

    private static void CopyVerified(ZipArchiveEntry zipEntry, UpdateEntry entry, string target)
    {
        try
        {
            using var src = zipEntry.Open();
            using var dst = new FileStream(target, UpdateWorkspace.PrivateFile(FileMode.CreateNew, FileAccess.Write, FileShare.None));
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buf = new byte[81920];
            long read = 0;
            int n;
            while ((n = src.Read(buf, 0, (int)Math.Min(buf.Length, entry.Size + 1 - read))) > 0)
            {
                read += n;
                if (read > entry.Size) throw new UpdatePackageException("package_digest_mismatch");
                hash.AppendData(buf, 0, n);
                dst.Write(buf, 0, n);
            }
            dst.Flush(true);
            if (read != entry.Size || !string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), entry.Sha256, StringComparison.Ordinal)) throw new UpdatePackageException("package_digest_mismatch");
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException) { throw new UpdatePackageException("package_entry_unsupported"); }
        catch (IOException) { throw new UpdateApplyException("staging_write_failed"); }
    }
}

/// <summary>Strict path rules of the update machinery: absolute roots, names resolved INSIDE a root, no traversal, no link components, owner-only directories.</summary>
public static class UpdateWorkspace
{
    public static bool IsSafeId(string? id) => id is { Length: 32 } && id.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    public static void RequireAbsolute(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0') || !Path.IsPathFullyQualified(path)) throw new UpdateApplyException("path_not_absolute");
        if (path.Split('/', '\\').Any(p => p == "..")) throw new UpdateApplyException("path_invalid");
    }

    /// <summary>The full path of the package-relative <paramref name="relative"/> under <paramref name="root"/>; a name that would leave the root (traversal, absolute, backslash, drive, empty segments) is refused.</summary>
    public static string ResolveInside(string root, string relative)
    {
        if (string.IsNullOrEmpty(relative) || relative.Contains('\0') || relative.Contains('\\') || relative.Contains(':') || relative.StartsWith('/')) throw new UpdatePackageException("package_path_invalid");
        foreach (var part in relative.Split('/'))
            if (part is "" or "." or ".." || part.EndsWith(' ') || part.EndsWith('.')) throw new UpdatePackageException("package_path_invalid");
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(fullRoot, relative));
        if (!full.StartsWith(fullRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) throw new UpdatePackageException("package_path_invalid");
        return full;
    }

    /// <summary>File options for an owner-only file: the Unix create mode is set only on Unix (it is not applicable on Windows, where the directory ACL of the installation applies).</summary>
    public static FileStreamOptions PrivateFile(FileMode mode, FileAccess access, FileShare share)
    {
        var o = new FileStreamOptions { Mode = mode, Access = access, Share = share };
        if (!OperatingSystem.IsWindows()) o.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return o;
    }

    public static void CreatePrivateDirectory(string path)
    {
        if (Directory.Exists(path)) { RefuseLink(path); return; }
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
        else Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Creates the directories between the root and the target file; a directory that is a link (symbolic link or reparse point) is refused, so no write can be redirected outside the root.</summary>
    public static void CreateParentsInside(string root, string targetFile)
    {
        var fullRoot = Path.GetFullPath(root);
        var dir = Path.GetDirectoryName(targetFile)!;
        var chain = new Stack<string>();
        for (var d = dir; d is not null && d.Length > fullRoot.Length; d = Path.GetDirectoryName(d)) chain.Push(d);
        foreach (var d in chain) CreatePrivateDirectory(d);
        if (File.Exists(targetFile) || Directory.Exists(targetFile)) throw new UpdatePackageException("package_entry_duplicate");
    }

    public static void RefuseLink(string path)
    {
        var info = new DirectoryInfo(path);
        if (info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new UpdateApplyException("path_is_link");
    }

    /// <summary>Deletes a folder this machinery created; a link inside is removed as a link, never followed.</summary>
    public static void DeleteTree(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return;
            var info = new DirectoryInfo(path);
            if (info.LinkTarget is not null) { info.Delete(); return; }
            foreach (var e in info.EnumerateFileSystemInfos())
            {
                if (e is DirectoryInfo d && d.LinkTarget is null) DeleteTree(d.FullName);
                else e.Delete();
            }
            info.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort: leftovers are private and found by update-status */ }
    }
}
