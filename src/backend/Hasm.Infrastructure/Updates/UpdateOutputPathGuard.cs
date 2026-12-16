namespace Hasm.Infrastructure.Updates;

/// <summary>The file-system facts the output-path guard needs, behind a seam (tests inject links, case rules and UNC shapes without platform dependence).</summary>
public interface IOutputPathFileSystem
{
    /// <summary>True on a case-insensitive platform (Windows): paths then compare ignoring case and treat <c>\</c> and <c>/</c> alike.</summary>
    bool CaseInsensitive { get; }
    /// <summary>The fully normalised path with every link (symlink, junction) of every EXISTING component resolved; components that do not exist are appended unchanged. Null when it cannot be resolved (I/O error, access denied, link loop).</summary>
    string? Resolve(string path);
    /// <summary>
    /// G-2: the location of the directory ENTRY the writers act on (they never write through a final link: <c>CreateNew</c> fails on an existing entry and an overwrite renames over it): the PARENT directory fully resolved, the final name appended unresolved.
    /// Default: <see cref="Resolve"/> (a seam without link semantics).
    /// </summary>
    string? ResolveEntry(string path) => Resolve(path);
}

/// <summary>Production seam: <see cref="Path.GetFullPath(string)"/> then component-wise link resolution (bounded depth, so a loop is "unresolvable").</summary>
public sealed class RealOutputPathFileSystem : IOutputPathFileSystem
{
    private const int MaxLinkDepth = 40;
    public bool CaseInsensitive => OperatingSystem.IsWindows();

    public string? Resolve(string path)
    {
        try { return ResolveCore(Path.GetFullPath(path), 0); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException) { return null; }
    }

    public string? ResolveEntry(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var parent = Path.GetDirectoryName(full);
            var name = Path.GetFileName(full);
            if (parent is null || string.IsNullOrEmpty(name)) return ResolveCore(full, 0);          // a root: no final entry to keep unresolved
            var resolvedParent = ResolveCore(parent, 0);
            return resolvedParent is null ? null : Path.Combine(resolvedParent, name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException) { return null; }
    }

    private static string? ResolveCore(string full, int depth)
    {
        if (depth > MaxLinkDepth) return null;
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root)) return null;
        var current = root;
        var rest = full[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < rest.Length; i++)
        {
            var next = Path.Combine(current, rest[i]);
            FileSystemInfo? info = Directory.Exists(next) ? new DirectoryInfo(next) : File.Exists(next) ? new FileInfo(next) : null;
            if (info is null) { current = next; continue; }                          // does not exist (yet): nothing to resolve
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            if (target is not null)
            {
                var resolved = ResolveCore(Path.GetFullPath(target.FullName), depth + 1);   // the link target's own ancestors may be links
                if (resolved is null) return null;
                current = resolved;
            }
            else current = next;
        }
        return current;
    }
}

/// <summary>
/// F-2 (delta-3 review), COMPONENT ONLY (REQUEST-001/002 name the command sites): the report and export commands that are exempt from the update-open guard because they touch no database, audit or installation state
/// (<c>support-bundle --out</c>, <c>identity-audit-report --out [--overwrite]</c>, <c>encryption-key-retirement-report --json</c>, <c>audit-export</c>, <c>audit-copy</c>) still accept an operator-chosen output path. This guard refuses a path that
/// resolves INSIDE a protected root (the update state directory, the installation tree, which also covers the journal, marker, lock, targets and role snapshot files): <c>output_path_in_update_state</c>. FAIL CLOSED: an empty or NUL path, a path with a
/// <c>..</c> segment, or one that cannot be resolved (also a protected root that cannot be resolved) is <c>output_path_unresolvable</c>. The comparison is on the link-resolved path, case-insensitive with <c>\</c>=<c>/</c> where the seam says so.
/// A path EQUAL to a root is inside it. This is an administrator-level safety net (the same administrator can copy over the file by hand), not a privilege boundary; it cannot stop a race after the check.
/// </summary>
public static class UpdateOutputPathGuard
{
    public const string InsideCode = "output_path_in_update_state", UnresolvableCode = "output_path_unresolvable";

    /// <summary>The protected roots of one installation: the state directory (covers every update state file) and the installation directory, plus the journal, marker and lock files by name (explicit so they stay protected even if the state directory were ever split).</summary>
    public static IReadOnlyList<string> ProtectedRoots(string stateDirectory, string installDirectory) =>
    [
        stateDirectory, installDirectory,
        Path.Combine(stateDirectory, UpdateApplyJournal.FileName), Path.Combine(stateDirectory, UpdateFileSteps.MarkerName), Path.Combine(stateDirectory, UpdateApplyJournal.LockFileName),
    ];

    /// <summary>Null when the output path is acceptable, otherwise the stable refusal code.</summary>
    public static string? Check(string outputPath, IReadOnlyList<string> protectedRoots, IOutputPathFileSystem? fs = null, bool outputIsDirectory = false)
    {
        ArgumentNullException.ThrowIfNull(protectedRoots);
        fs ??= new RealOutputPathFileSystem();
        if (string.IsNullOrWhiteSpace(outputPath) || outputPath.Contains('\0') || outputPath.Split('/', '\\').Any(s => s == "..")) return UnresolvableCode;
        if (protectedRoots.Count == 0) return UnresolvableCode;
        if (fs.CaseInsensitive && HasWindowsAlias(outputPath)) return UnresolvableCode;                       // G-3: a spelling the text comparison cannot canonicalise is refused, not guessed
        string? target;
        try { target = outputIsDirectory ? fs.Resolve(outputPath) : fs.ResolveEntry(outputPath); }   // L3: a directory output (support-bundle --out, audit-copy --dest) is written INTO, so its final link is followed
         catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { target = null; }
        if (string.IsNullOrEmpty(target)) return UnresolvableCode;
        var t = Normalise(target, fs.CaseInsensitive);
        foreach (var root in protectedRoots)
        {
            string? resolved;
            try { resolved = string.IsNullOrWhiteSpace(root) ? null : fs.Resolve(root); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { resolved = null; }
            if (string.IsNullOrEmpty(resolved)) return UnresolvableCode;
            var r = Normalise(resolved, fs.CaseInsensitive);
            if (t == r || t.StartsWith(r.EndsWith('/') ? r : r + "/", StringComparison.Ordinal)) return InsideCode;     // G-4: a root of "/" (or "D:/") already ends with the separator
        }
        return null;
    }

    /// <summary>Throws <see cref="UpdateApplyException"/> with the refusal code; changes nothing.</summary>
    public static void Require(string outputPath, IReadOnlyList<string> protectedRoots, IOutputPathFileSystem? fs = null)
    {
        var code = Check(outputPath, protectedRoots, fs);
        if (code is not null) throw new UpdateApplyException(code);
    }

    private static readonly string[] DeviceNames = ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"];

    /// <summary>
    /// G-3, Windows spellings the plain text comparison cannot unify (NOT VERIFIED on Windows, analytical): device-prefixed paths (<c>\\?\</c>, <c>\\.\</c>), 8.3 short-name segments (<c>HASM~1</c>), alternate data streams (<c>:</c> after the drive), segments with a trailing dot or space (Windows strips them),
    /// and reserved device names. Mapped drives, <c>subst</c> and other server names of one share are NOT detected by text: the guard stays an administrator-level safety net and the Windows file-identity comparison stays a pending native item.
    /// </summary>
    internal static bool HasWindowsAlias(string path)
    {
        var p = path.Replace('/', '\\');
        if (p.StartsWith("\\\\?\\", StringComparison.Ordinal) || p.StartsWith("\\\\.\\", StringComparison.Ordinal)) return true;
        var rest = p.Length >= 2 && p[1] == ':' ? p[2..] : p;
        if (rest.Contains(':')) return true;
        foreach (var seg in rest.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (seg.EndsWith('.') || seg.EndsWith(' ')) return true;
            if (System.Text.RegularExpressions.Regex.IsMatch(seg, "~[0-9]")) return true;
            var stem = seg.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if (DeviceNames.Contains(stem)) return true;
        }
        return false;
    }

    private static string Normalise(string path, bool caseInsensitive)
    {
        var p = caseInsensitive ? path.Replace('\\', '/').ToUpperInvariant() : path;
        return p.Length > 1 ? p.TrimEnd('/') : p;
    }
}
