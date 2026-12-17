namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>Outcome class of one OS file call, mapped from the Win32 error by the production seam. Anything not positively recognised is <see cref="Other"/> (uncertain).</summary>
public enum WinStatus { Ok = 0, AlreadyExists, NotFound, PathNotFound, AccessDenied, SharingViolation, DirectoryNotEmpty, Other }

public enum WinOpenMode { CreateNew = 0, OpenExistingNoFollow }

[Flags]
public enum WinAccess { Query = 0, Read = 1, Write = 2, Delete = 4 }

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
    WinStatus Flush();
    /// <summary>The whole content, or null when unreadable or larger than <paramref name="maxBytes"/>.</summary>
    byte[]? ReadAll(int maxBytes);
    /// <summary>Marks the OBJECT BEHIND THIS HANDLE for deletion (a link opened with reparse semantics: the link itself, never its target). A directory that is not empty yields <see cref="WinStatus.DirectoryNotEmpty"/>.</summary>
    WinStatus MarkDelete();
}

/// <summary>The file system as the adapters see it: opens by handle with NO reparse traversal on the leaf. Faked in unit tests; <see cref="Win32Fs"/> is the production implementation (NOT VERIFIED beyond the guarded Windows test run).</summary>
public interface IWinFs
{
    (WinStatus Status, IWinFileHandle? Handle) Open(string path, WinAccess access, WinOpenMode mode);
}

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
