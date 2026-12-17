namespace Hasm.Infrastructure.Installer.Windows;

using Hasm.Infrastructure.Installer.Transaction;

/// <summary>
/// Q-L22: OS slice of <see cref="IInstallFileSystem"/> over the Q-L8 file seam (<see cref="IWinFs"/>, <see cref="Win32Fs"/> in production). Semantics (each pinned by a test over the fake seam and, where the OS matters, by the guarded Windows test):
/// every operation works on an open handle without reparse traversal on the LEAF and refuses when the handle's resolved location differs from the requested path (an ANCESTOR junction or link was crossed);
/// <see cref="Probe"/> and every other fact answer null when the truth could not be established (fail closed; a path that resolved elsewhere, an unreadable listing, an unusual error);
/// <see cref="AncestorReparsePoint"/> inspects every directory from just below the drive root; creates are create-NEW (the OS decides the race) and a creation that turns out to be below a link or of the wrong kind is removed again;
/// <see cref="OverwriteFile"/> only replaces a plain file; <see cref="RemoveFile"/> and <see cref="RemoveEmptyDirectory"/> remove a link as the link itself, never its target; reads are size-capped.
/// The same-volume no-replace directory rename of the Q-C5 review is NOT part of this port: the only uninstall is <c>UninstallRunner</c> over <c>IUninstallOps</c> (Q-L20 decision), so nothing here moves a directory.
/// An overwrite is not atomic (a power loss can leave a mix of old and new bytes in one program file): recovery of that case is the M1 follow-up (write-ahead journal), not claimed here. Not verified on a real host except by the guarded test.
/// </summary>
public sealed class WindowsInstallFileSystem(IWinFs fs) : IInstallFileSystem
{
    private readonly IWinFs _fs = fs ?? throw new ArgumentNullException(nameof(fs));

    public FsFacts? Probe(string path)
    {
        var n = WinPaths.Normalize(path);
        if (n is null) return null;
        var i = WinInspect.Leaf(_fs, n);
        if (i.Status is WinStatus.NotFound or WinStatus.PathNotFound) return new FsFacts(false, false, false, false);
        if (i.Status != WinStatus.Ok || i.Facts is not { } f || i.SameLocation != true) return null;
        if (!f.IsDirectory || f.IsReparsePoint) return new FsFacts(true, f.IsDirectory, f.IsReparsePoint, false);
        var list = _fs.List(n);
        return list is null ? null : new FsFacts(true, true, false, list.Count == 0);
    }

    public bool? AncestorReparsePoint(string path)
    {
        var n = WinPaths.Normalize(path);
        if (n is null) return null;
        foreach (var anc in WinPaths.Ancestors(n))
        {
            var a = WinInspect.Leaf(_fs, anc);
            if (a.Status is WinStatus.NotFound or WinStatus.PathNotFound) return false;             // nothing there yet: nothing below it can be reached through a link
            if (a.Status != WinStatus.Ok || a.Facts is not { } f) return null;
            if (f.IsReparsePoint) return true;
            if (a.SameLocation != true || !f.IsDirectory) return null;                              // resolved elsewhere without a provable link, or not a directory: unknown
        }
        return false;
    }

    public bool CreateDirectoryExclusive(string path)
    {
        var n = WinPaths.Normalize(path);
        if (n is null || !AncestorsPlain(n)) return false;
        if (_fs.CreateDirectory(n) != WinStatus.Ok) return false;
        // what was created must be a plain directory at exactly this location; otherwise it is removed again (it was created just now by this call)
        var i = WinInspect.Leaf(_fs, n);
        if (i.Status == WinStatus.Ok && i.Facts is { IsDirectory: true, IsReparsePoint: false } && i.SameLocation == true) return true;
        TryRemove(n);
        return false;
    }

    public bool WriteFileExclusive(string path, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var n = WinPaths.Normalize(path);
        if (n is null || !AncestorsPlain(n)) return false;
        var (st, h) = _fs.Open(n, WinAccess.Write | WinAccess.Delete, WinOpenMode.CreateNew);
        if (h is null) return false;                                   // AlreadyExists or any refusal: nothing was created by this call
        using (h)
        {
            if (h.FinalPath() is not { } fp || !WinPaths.SameLocation(fp, n)) { h.MarkDelete(); return false; }      // created below a link: removed again
            if (h.Write(content) == WinStatus.Ok && h.Flush() == WinStatus.Ok) return true;
            h.MarkDelete();                                            // created by this call and incomplete: removed, the caller then sees "did not happen"
            return false;
        }
    }

    /// <summary>
    /// Q-L30: ATOMIC replacement of a plain file. The target is checked first (an existing plain file at its own location, closed again); the new content is written to a NEW temporary file in the SAME directory
    /// (create-new by handle, written, flushed), and the temporary file is then renamed onto the target in one operation by its own handle (the name is replaced, a link at the target name is never followed and its target never touched; a
    /// directory is refused by the OS). Readers see the old or the new content, never a mixture, and a failure at any step leaves the target exactly as it was and removes the temporary file. The replaced file takes the ACL the new file
    /// inherits from its folder (the installer's folders are protected and inherit the plan), not the old file's ACL. A leftover temporary file after a crash is a harmless <c>.hasm-new-*</c> file next to the target.
    /// </summary>
    public bool OverwriteFile(string path, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var n = WinPaths.Normalize(path);
        if (n is null || !AncestorsPlain(n)) return false;
        var slash = n.LastIndexOf('\\');
        if (slash < 3) return false;
        var (st, probe) = _fs.Open(n, WinAccess.Read, WinOpenMode.OpenExistingNoFollow);
        if (probe is null) return false;
        using (probe)
        {
            if (probe.Facts() is not { IsReparsePoint: false, IsDirectory: false }) return false;       // a link or a directory is never overwritten
            if (probe.FinalPath() is not { } pfp || !WinPaths.SameLocation(pfp, n)) return false;
        }
        // the verified parent directory (no-follow handle, location checked) stays open for the rename, which is then relative to IT (review L3 of Q-L30: no second resolution of the ancestors)
        var parentPath = n[..slash];
        var (ps, parent) = _fs.Open(parentPath, WinAccess.Query, WinOpenMode.OpenExistingNoFollow);
        if (parent is null) return false;
        using var parentGuard = parent;
        if (parent.Facts() is not { IsDirectory: true, IsReparsePoint: false } || parent.FinalPath() is not { } parentFp || !WinPaths.SameLocation(parentFp, parentPath)) return false;
        var temp = n[..(slash + 1)] + ".hasm-new-" + Guid.NewGuid().ToString("N");
        var (ts, h) = _fs.Open(temp, WinAccess.Write | WinAccess.Delete, WinOpenMode.CreateNew);
        if (h is null) return false;
        using (h)
        {
            if (h.FinalPath() is not { } fp || !WinPaths.SameLocation(fp, temp)) { h.MarkDelete(); return false; }
            if (h.Write(content) == WinStatus.Ok && h.Flush() == WinStatus.Ok && h.RenameReplace(n, parent) == WinStatus.Ok) return true;
            h.MarkDelete();                                                                              // not replaced: the temporary file goes, the target is untouched
            return false;
        }
    }

    /// <summary>Q-L30 review L2: hash and delete through ONE handle (open no-follow, plain file at its own location, read within the cap, compare, mark delete on the same handle).</summary>
    public bool RemoveFileIfSha256(string path, string sha256Hex)
    {
        var n = WinPaths.Normalize(path);
        if (n is null || sha256Hex is null || sha256Hex.Length != 64 || !AncestorsPlain(n)) return false;
        var (st, h) = _fs.Open(n, WinAccess.Read | WinAccess.Delete, WinOpenMode.OpenExistingNoFollow);
        if (h is null) return false;
        using (h)
        {
            if (h.Facts() is not { IsReparsePoint: false, IsDirectory: false }) return false;
            if (h.FinalPath() is not { } fp || !WinPaths.SameLocation(fp, n)) return false;
            var bytes = h.ReadAll(MaxReadBytes);
            if (bytes is null || !string.Equals(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), sha256Hex, StringComparison.Ordinal)) return false;
            return h.MarkDelete() == WinStatus.Ok;
        }
    }

    private const int MaxReadBytes = 64 * 1024 * 1024;

    public bool RemoveFile(string path) => Remove(path, WinDelete.Kind.File);

    public bool RemoveEmptyDirectory(string path) => Remove(path, WinDelete.Kind.EmptyDirectory);

    public byte[]? ReadAllBytes(string path, int maxBytes) => ReadPlain(path, maxBytes);

    // ---- IExistingAreaProbe ----
    public bool? DirectoryExists(string path)
    {
        var n = WinPaths.Normalize(path);
        if (n is null) return null;
        var i = WinInspect.Leaf(_fs, n);
        if (i.Status is WinStatus.NotFound or WinStatus.PathNotFound) return false;
        if (i.Status != WinStatus.Ok || i.Facts is not { } f || i.SameLocation != true) return null;
        return f.IsReparsePoint ? null : f.IsDirectory;                 // a reparse point is never reported as a directory (unknown)
    }

    public IReadOnlyList<DirEntry>? ListEntries(string path)
    {
        var n = WinPaths.Normalize(path);
        if (n is null || DirectoryExists(n) != true) return null;
        return _fs.List(n) is { } l ? [.. l.Select(e => new DirEntry(e.Name, e.IsDirectory, e.IsReparsePoint))] : null;
    }

    public byte[]? ReadFile(string path, int maxBytes) => maxBytes < 0 || maxBytes == int.MaxValue ? null : ReadPlain(path, maxBytes + 1);

    // ---- helpers ----
    private byte[]? ReadPlain(string path, int cap)
    {
        var n = WinPaths.Normalize(path);
        if (n is null || cap < 0) return null;
        var (st, h) = _fs.Open(n, WinAccess.Read, WinOpenMode.OpenExistingNoFollow);
        if (h is null) return null;
        using (h)
        {
            if (h.Facts() is not { IsReparsePoint: false, IsDirectory: false }) return null;
            if (h.FinalPath() is not { } fp || !WinPaths.SameLocation(fp, n)) return null;
            return h.ReadAll(cap);
        }
    }

    private bool Remove(string path, WinDelete.Kind kind)
    {
        var n = WinPaths.Normalize(path);
        if (n is null) return false;
        try { WinDelete.Run(_fs, n, kind, missingIsSuccess: false); return true; }
        catch (IOException) { return false; }
    }

    /// <summary>Every directory above the leaf exists, is a plain directory (no link) and resolved at its own location.</summary>
    private bool AncestorsPlain(string normalized)
    {
        foreach (var anc in WinPaths.Ancestors(normalized))
        {
            var a = WinInspect.Leaf(_fs, anc);
            if (a.Status != WinStatus.Ok || a.Facts is not { IsReparsePoint: false, IsDirectory: true } || a.SameLocation != true) return false;
        }
        return true;
    }

    /// <summary>Removes a directory this call created a moment ago but that turned out to be of the wrong kind or at another location (so the location check of <see cref="WinDelete"/> cannot apply): an EMPTY object only (the OS refuses a non-empty one), best effort.</summary>
    private void TryRemove(string normalized)
    {
        var (st, h) = _fs.Open(normalized, WinAccess.Delete, WinOpenMode.OpenExistingNoFollow);
        if (h is null) return;
        using (h) { if (h.Facts() is { IsDirectory: true }) h.MarkDelete(); }
    }
}
