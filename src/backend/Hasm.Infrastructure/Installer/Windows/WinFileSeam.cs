namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>Outcome class of one OS file call, mapped from the Win32 error by the production seam. Anything not positively recognised is <see cref="Other"/> (uncertain).</summary>
public enum WinStatus { Ok = 0, AlreadyExists, NotFound, PathNotFound, AccessDenied, SharingViolation, DirectoryNotEmpty, Other }

public enum WinOpenMode { CreateNew = 0, OpenExistingNoFollow, /* Q-L32: an existing file opened WITHOUT sharing (no other open of it succeeds while the handle lives; a second one fails with SharingViolation) */ OpenExistingExclusive, /* Q-L33: an existing file opened with READ sharing only (write and delete sharing denied): an open writer makes this open fail with SharingViolation, and no writer can open while the handle lives */ OpenExistingNoFollowDenyWrite }

[Flags]
public enum WinAccess { Query = 0, Read = 1, Write = 2, Delete = 4, ReadSecurity = 8, WriteSecurity = 16 }

/// <summary>Facts read from an OPEN handle (never from the path): a handle opened with reparse-point semantics reports the link itself.</summary>
public readonly record struct WinHandleFacts(bool IsDirectory, bool IsReparsePoint);

/// <summary>One open OS handle. Disposing closes it. All members report failure through the status or null; none throws for an expected OS refusal.</summary>
public interface IWinFileHandle : IDisposable
{
    WinHandleFacts? Facts();
    /// <summary>The path the OS resolved for this handle (the real location after any ancestor link was followed), without the extended-length prefix; null when unknown.</summary>
    string? FinalPath();
    long? Length();
    WinStatus Write(byte[] bytes);
    /// <summary>Writes the bytes at the given offset of the object behind this handle (Q-L22: journal append, overwrite).</summary>
    WinStatus WriteAt(long offset, byte[] bytes);
    /// <summary>Truncates or extends the file behind this handle to exactly this length.</summary>
    WinStatus SetLength(long length);
    /// <summary>Flushes to the disk (fsync); a write is durable only after this returned <see cref="WinStatus.Ok"/>.</summary>
    WinStatus Flush();
    /// <summary>The self-relative security descriptor (owner and DACL, with the control flags) of the object behind this handle, or null when it could not be read. Needs <see cref="WinAccess.ReadSecurity"/>.</summary>
    byte[]? ReadSecurity();
    /// <summary>Sets the owner (a SID in binary form) and the DACL (an ACL in binary form) of the object behind this handle and marks the DACL protected (no inheritance from the parent). Needs <see cref="WinAccess.WriteSecurity"/>.</summary>
    WinStatus WriteSecurity(byte[] ownerSid, byte[] dacl);
    /// <summary>The whole content, or null when unreadable or larger than <paramref name="maxBytes"/>.</summary>
    byte[]? ReadAll(int maxBytes);
    /// <summary>Marks the OBJECT BEHIND THIS HANDLE for deletion (a link opened with reparse semantics: the link itself, never its target). A directory that is not empty yields <see cref="WinStatus.DirectoryNotEmpty"/>.</summary>
    WinStatus MarkDelete();
    /// <summary>Atomically renames the object of this handle onto <paramref name="normalizedTarget"/> (same volume), replacing an existing FILE or link at that name (the name is replaced, a link is never followed) and failing for a directory. The handle needs <see cref="WinAccess.Delete"/>. Q-L30.</summary>
    WinStatus RenameReplace(string normalizedTarget);
}

/// <summary>The file system as the adapters see it: opens by handle with NO reparse traversal on the leaf. Faked in unit tests; <see cref="Win32Fs"/> is the production implementation (NOT VERIFIED beyond the guarded Windows test run).</summary>
public interface IWinFs
{
    (WinStatus Status, IWinFileHandle? Handle) Open(string path, WinAccess access, WinOpenMode mode);
    /// <summary>Creates ONE directory (the parent must exist); <see cref="WinStatus.AlreadyExists"/> when anything is there. The caller verifies the result through a no-follow handle.</summary>
    WinStatus CreateDirectory(string path);
    /// <summary>The entries directly inside a directory (a link is listed as itself, never followed), or null when the directory could not be listed.</summary>
    IReadOnlyList<WinDirEntry>? List(string path);
}

public readonly record struct WinDirEntry(string Name, bool IsDirectory, bool IsReparsePoint);

/// <summary>Path helpers shared by the adapters (pure; Windows semantics on every host).</summary>
internal static class WinPaths
{
    /// <summary>The normalised path, or null when <see cref="WindowsPathRules"/> refuses it (control characters, UNC, device namespace, relative, dot segments, ...).</summary>
    internal static string? Normalize(string? path)
    {
        var c = WindowsPathRules.Validate(path);
        return c.Ok ? c.Normalized : null;
    }

    /// <summary>Every directory strictly between the drive root and the leaf, top-down (for C:\a\b\f: C:\a, C:\a\b).</summary>
    internal static IReadOnlyList<string> Ancestors(string normalized)
    {
        var list = new List<string>();
        for (var i = 3; i < normalized.Length; i++)
            if (normalized[i] == '\\') list.Add(normalized[..i]);
        return list;
    }

    internal static bool SameLocation(string? finalPath, string normalized) =>
        finalPath is not null && string.Equals(StripExtendedPrefix(finalPath), normalized, StringComparison.OrdinalIgnoreCase);

    internal static string StripExtendedPrefix(string p) => p.StartsWith(@"\\?\", StringComparison.Ordinal) && !p.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? p[4..] : p;
}

/// <summary>What a leaf looks like through a no-follow handle, with the resolved-location check that proves no ancestor link was crossed.</summary>
internal sealed record WinInspection(WinStatus Status, WinHandleFacts? Facts, bool? SameLocation);

internal static class WinInspect
{
    internal static WinInspection Leaf(IWinFs fs, string normalized)
    {
        var (st, h) = fs.Open(normalized, WinAccess.Query, WinOpenMode.OpenExistingNoFollow);
        if (h is null) return new(st == WinStatus.Ok ? WinStatus.Other : st, null, null);
        using (h)
        {
            var facts = h.Facts();
            var fp = h.FinalPath();
            return new(WinStatus.Ok, facts, fp is null ? null : WinPaths.SameLocation(fp, normalized));
        }
    }
}
