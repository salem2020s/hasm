using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.Identity;

/// <summary>
/// The operator's recorded disposition of each user of the identity audit report (identity integrity S-2c part 2, owner decision OD-3 and its 2026-11-23 disposition: no record is tagged blindly; each one needs an explicit,
/// documented acceptance). Plain text, one line per user: <c>&lt;user id&gt; accept &lt;reason&gt;</c>; blank lines and lines starting with <c>#</c> are ignored. The only disposition the tagging command honours is
/// <c>accept</c>; a user without a line is never tagged (revoking a user is done with the existing state commands, not here). The parser is strict and fail-closed: an unknown verb, a malformed id, a duplicate user, a
/// missing, too short or too long reason, a control character or an oversized file refuses the whole file (<see cref="Parsed.Error"/>), so a typo never silently tags or skips a record.
/// </summary>
public static class IdentityDispositions
{
    public const int MaxFileBytes = 64 * 1024, MinReason = 10, MaxReason = 200, MaxEntries = 1000;

    public sealed record Parsed(IReadOnlyDictionary<Guid, string> Accepted, string? Error, string Digest)
    {
        public bool Ok => Error is null;
    }

    public static Parsed Parse(string? text)
    {
        if (text is null) return Fail("dispositions_missing");
        if (string.IsNullOrWhiteSpace(text)) return Fail("dispositions_empty");
        if (Encoding.UTF8.GetByteCount(text) > MaxFileBytes) return Fail("dispositions_too_large");
        var accepted = new Dictionary<Guid, string>();
        var lineNo = 0;
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split([' ', '\t'], 3, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) return Fail($"line_{lineNo}_malformed");
            if (!Guid.TryParse(parts[0], out var id) || id == Guid.Empty) return Fail($"line_{lineNo}_bad_user_id");
            if (!string.Equals(parts[1], "accept", StringComparison.Ordinal)) return Fail($"line_{lineNo}_unknown_disposition");
            var reason = parts[2].Trim();
            if (reason.Length < MinReason) return Fail($"line_{lineNo}_reason_too_short");
            if (reason.Length > MaxReason) return Fail($"line_{lineNo}_reason_too_long");
            if (reason.Any(InvalidReasonChar)) return Fail($"line_{lineNo}_reason_invalid");
            if (!accepted.TryAdd(id, reason)) return Fail($"line_{lineNo}_duplicate_user");
            if (accepted.Count > MaxEntries) return Fail("dispositions_too_many");
        }
        // a digest of the canonical (sorted, normalised) content, recorded in the audit event so the exact dispositions behind a tagging run can be matched to the file kept by the operator
        var canonical = string.Join("\n", accepted.OrderBy(k => k.Key).Select(k => $"{k.Key:N} accept {k.Value}"));
        return new Parsed(accepted, null, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))));
    }

    /// <summary>Control, format (bidirectional overrides, zero-width), separator, private-use and unassigned characters, and ';' (which the audit detail uses as its field separator, so a reason cannot imitate a field such as "operator").</summary>
    private static bool InvalidReasonChar(char c) => c == ';' || char.IsControl(c) || System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) is
        System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator
        or System.Globalization.UnicodeCategory.PrivateUse or System.Globalization.UnicodeCategory.OtherNotAssigned;

    /// <summary>Reads and parses a disposition file: the path must be absolute, the file must exist, be non-empty and at most <see cref="MaxFileBytes"/> (each its own stable code, never a content-dependent one).</summary>
    public static Parsed ParseFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return Fail("dispositions_path_not_absolute");
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return Fail("dispositions_missing");
            if (info.Length == 0) return Fail("dispositions_empty");
            if (info.Length > MaxFileBytes) return Fail("dispositions_too_large");
            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Fail("dispositions_unreadable"); }
    }

    private static Parsed Fail(string code) => new(new Dictionary<Guid, string>(), code, "");
}
