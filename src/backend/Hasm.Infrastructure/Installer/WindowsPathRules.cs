using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Installer;

/// <summary>
/// Phase 4.5 E4 slice S1 (docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md section 4): PURE Windows path rules for installer roots. Operates on strings only (no file system, no OS call), with Windows semantics on every host,
/// so it is unit-testable on Linux. Names alone cannot prove a directory is not a junction or symbolic link: that needs an OS probe, whose result is supplied as plain facts to <see cref="InstallLayout"/>.
/// Fail closed: anything not positively recognised as a plain, fully qualified, local drive path is refused.
/// </summary>
public static partial class WindowsPathRules
{
    public const int MaxPathLength = 200;
    public const int MaxSegmentLength = 100;

    /// <summary>Result of <see cref="Validate"/>: either a normalised path (upper-case drive, single backslashes, no trailing separator) or one stable code.</summary>
    public sealed record PathCheck(bool Ok, string Code, string Normalized, IReadOnlyList<string> Segments);

    private static PathCheck Reject(string code) => new(false, code, "", []);

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "CLOCK$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    // 8.3 alias form: up to 6 characters, ~N, optional extension of up to 3 characters. The alias can resolve to a different directory than the name suggests.
    [GeneratedRegex(@"^[^.]{1,6}~[0-9]+(\.[^.]{0,3})?$", RegexOptions.CultureInvariant)]
    private static partial Regex ShortNameForm();

    public static PathCheck Validate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return Reject("path_empty");
        foreach (var ch in path)
        {
            if (ch < 0x20 || ch == 0x7F || (ch >= 0x80 && ch <= 0x9F)) return Reject("path_control_char");
            // Bidirectional and zero-width controls hide the real name; fullwidth forms are best-fit mapped to ASCII separators and dots by some Windows APIs.
            if ((ch >= '​' && ch <= '‏') || (ch >= '‪' && ch <= '‮') || (ch >= '⁦' && ch <= '⁩') || ch == '﻿' || (ch >= '＀' && ch <= '￯')) return Reject("path_confusable_char");
        }
        if (path.Contains('/')) return Reject("path_forward_slash");
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
            return path.Length >= 3 && (path[2] == '?' || path[2] == '.') ? Reject("path_device_namespace") : Reject("path_unc");
        if (path.Length >= 2 && path[1] == ':' && char.IsAsciiLetter(path[0]))
        {
            if (path.Length == 2 || path[2] != '\\') return Reject("path_drive_relative");
        }
        else if (path[0] == '\\') return Reject("path_rooted_without_drive");
        else return Reject("path_relative");

        var rest = path[3..];
        if (rest.EndsWith('\\')) rest = rest[..^1]; // one trailing separator is tolerated and normalised away
        if (rest.Length == 0) return Reject("path_drive_root");
        var segments = rest.Split('\\');
        foreach (var s in segments)
        {
            if (s.Length == 0) return Reject("path_empty_segment");
            if (s is "." or "..") return Reject("path_dot_segment");
            if (s.Length > MaxSegmentLength) return Reject("path_too_long");
            if (s.EndsWith('.') || s.EndsWith(' ')) return Reject("path_trailing_dot_or_space");
            if (s.StartsWith(' ')) return Reject("path_leading_space");
            if (s.Contains(':')) return Reject("path_stream_or_colon");
            if (s.IndexOfAny(['<', '>', '"', '|', '?', '*']) >= 0) return Reject("path_invalid_char");
            var stem = s.Split('.')[0].TrimEnd(' ');
            if (ReservedNames.Contains(stem)) return Reject("path_reserved_name");
            if (ShortNameForm().IsMatch(s)) return Reject("path_short_name");
        }
        var normalized = char.ToUpperInvariant(path[0]) + @":\" + string.Join('\\', segments);
        if (normalized.Length > MaxPathLength) return Reject("path_too_long");
        return new PathCheck(true, "", normalized, segments);
    }

    /// <summary>True when <paramref name="path"/> equals or lies below <paramref name="ancestor"/> (both validated and normalised; NTFS case-insensitive comparison, whole segments only).</summary>
    public static bool IsSameOrUnder(string ancestor, string path)
    {
        var a = Validate(ancestor);
        var p = Validate(path);
        if (!a.Ok || !p.Ok) return false;
        return IsSameOrUnderNormalized(a.Normalized, p.Normalized);
    }

    internal static bool IsSameOrUnderNormalized(string ancestor, string path)
    {
        if (string.Equals(ancestor, path, StringComparison.OrdinalIgnoreCase)) return true;
        return path.Length > ancestor.Length && path.StartsWith(ancestor + "\\", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsSame(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
