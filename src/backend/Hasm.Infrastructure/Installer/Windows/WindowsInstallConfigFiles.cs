namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>
/// OS slice of <see cref="IInstallConfigFiles"/> (Q-L8). Every operation works on an open handle opened without reparse traversal on the leaf, and refuses when the handle's resolved location differs from the requested path (an ancestor
/// junction or symbolic link was crossed). Semantics: <see cref="Exists"/> answers false ONLY on a positive not-found, so anything uncertain counts as existing (the settings step then never overwrites); <see cref="CreateNew"/> is
/// create-new and exclusive (the OS decides the race, no check-then-create), refuses a path below a link and, if a link appeared after the pre-check, removes what it created through that link and throws a plain I/O error (ownership then
/// named by the caller's existence check); <see cref="ReadAll"/> returns null for anything that is not a plain file of at most <see cref="MaxReadBytes"/> bytes at its own location; <see cref="Delete"/> removes a plain file, or a link
/// ITSELF (never its target), is idempotent when nothing is there, and refuses a directory or a path below a link. Not verified on a real Windows host except by the guarded test (<c>WindowsInstallAdaptersWindowsTests</c>).
/// </summary>
public sealed class WindowsInstallConfigFiles(IWinFs fs) : IInstallConfigFiles
{
    public const int MaxReadBytes = 1 << 20;
    private readonly IWinFs _fs = fs ?? throw new ArgumentNullException(nameof(fs));

    public bool Exists(string path)
    {
        var n = WinPaths.Normalize(path);
        if (n is null) return true;                                   // an unusable path is never claimed free
        var i = WinInspect.Leaf(_fs, n);
        return !(i.Status is WinStatus.NotFound or WinStatus.PathNotFound);
    }

    public InstallCreateOutcome CreateNew(string path, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var n = WinPaths.Normalize(path) ?? throw new IOException("The path is not an acceptable local path.");
        foreach (var anc in WinPaths.Ancestors(n))
        {
            var a = WinInspect.Leaf(_fs, anc);
            if (a.Status != WinStatus.Ok || a.Facts is not { IsReparsePoint: false, IsDirectory: true } || a.SameLocation != true)
                throw new IOException("A parent directory is a link or could not be verified.");
        }
        var (st, h) = _fs.Open(n, WinAccess.Write | WinAccess.Delete, WinOpenMode.CreateNew);
        if (h is null)
        {
            if (st == WinStatus.AlreadyExists) return InstallCreateOutcome.AlreadyExisted;
            throw new IOException("The file could not be created (" + st + ").");
        }
        using (h)
        {
            // the OS created it just now: it is positively ours. A link may have replaced an ancestor between the pre-check and the create: then the file exists elsewhere.
            if (h.FinalPath() is not { } fp || !WinPaths.SameLocation(fp, n))
            {
                if (h.MarkDelete() != WinStatus.Ok) throw new IOException("The file was created below a link and could not be removed.");
                throw new IOException("A parent directory became a link during the create; the created file was removed.");
            }
            if (h.Write(bytes) != WinStatus.Ok || h.Flush() != WinStatus.Ok) throw new InstallPartialCreateException("The file was created but could not be written completely.");
        }
        return InstallCreateOutcome.Created;
    }

    public byte[]? ReadAll(string path)
    {
        var n = WinPaths.Normalize(path);
        if (n is null) return null;
        var (st, h) = _fs.Open(n, WinAccess.Read, WinOpenMode.OpenExistingNoFollow);
        if (h is null) return null;
        using (h)
        {
            if (h.Facts() is not { IsReparsePoint: false, IsDirectory: false }) return null;
            if (h.FinalPath() is not { } fp || !WinPaths.SameLocation(fp, n)) return null;
            return h.ReadAll(MaxReadBytes);
        }
    }

    public void Delete(string path)
    {
        var n = WinPaths.Normalize(path) ?? throw new IOException("The path is not an acceptable local path.");
        WinDelete.Run(_fs, n, WinDelete.Kind.File, missingIsSuccess: true);
    }
}

/// <summary>Deletion through the open handle of the object itself (shared by the config-file and uninstall adapters).</summary>
internal static class WinDelete
{
    internal enum Kind { File, EmptyDirectory }

    internal static void Run(IWinFs fs, string normalized, Kind kind, bool missingIsSuccess)
    {
        var (st, h) = fs.Open(normalized, WinAccess.Delete, WinOpenMode.OpenExistingNoFollow);
        if (h is null)
        {
            if (st is WinStatus.NotFound or WinStatus.PathNotFound && missingIsSuccess) return;
            throw new IOException("The path could not be opened for removal (" + st + ").");
        }
        using (h)
        {
            if (h.FinalPath() is not { } fp || !WinPaths.SameLocation(fp, normalized)) throw new IOException("The path is below a link or could not be verified; nothing was removed.");
            if (h.Facts() is not { } f) throw new IOException("The kind of the path could not be read; nothing was removed.");
            // a link of either kind is removed as the link itself (the handle is the link, not its target); a real object must be of the expected kind
            if (!f.IsReparsePoint && f.IsDirectory != (kind == Kind.EmptyDirectory)) throw new IOException(kind == Kind.File ? "The path is a directory; nothing was removed." : "The path is a file; nothing was removed.");
            var r = h.MarkDelete();
            if (r != WinStatus.Ok) throw new IOException("The removal failed (" + r + ").");
        }
    }
}
