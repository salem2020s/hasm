using System.Security.Cryptography;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Security;

namespace Hasm.Infrastructure.Diagnostics;

/// <summary>One key class to inspect: its directory, file extension, active id and the existing id/permission rules of its ring.</summary>
public sealed record KeyRotationClass(string Name, string? Directory, string? ActiveKeyId, string Extension, Func<string, bool> IsValidKeyId, bool SkipPermissionCheck, IReadOnlyList<string> PreviousKeyIds);

/// <summary>
/// Phase 4.6 S7: READ-ONLY key rotation dry run. Lists, per key class (audit MAC keys, file encryption master keys), the key ids, their age (last write time of the key file), whether each is the active key and whether the file looks usable and owner-only.
/// It reuses <see cref="AuditKeyRing.IsValidKeyId"/>, <see cref="KekRing.IsValidKeyId"/> and <see cref="AuditFilePermissions.EnsureOwnerOnly"/> (no duplicated rules). It never prints, returns or logs key material, paths or exception text: only key ids that passed the id rule,
/// ages in whole days and fixed status codes. It creates, changes and deletes nothing. Exit codes: 0 nothing to do, 8 advisories (rotation due or a finding to review), 3 configuration missing or invalid (fail closed), 1 failure.
/// </summary>
public static class KeyRotationCheck
{
    public const int Ok = 0, Failed = 1, BadConfig = 3, Advisories = 8;
    /// <summary>Advisory threshold only (a configurable default without accounting effect): an active key older than this is reported as rotation_due.</summary>
    public const int DefaultMaxActiveAgeDays = 365;
    private const int MaxFilesPerClass = 256;

    public static int Run(IReadOnlyList<KeyRotationClass> classes, DateTimeOffset now, int maxActiveAgeDays, TextWriter output, TextWriter error)
    {
        try
        {
            var worst = Ok;
            foreach (var c in classes)
            {
                var code = RunClass(c, now, maxActiveAgeDays, output);
                worst = Rank(code) > Rank(worst) ? code : worst;
            }
            output.WriteLine(worst == Ok ? "Result: no rotation action indicated (dry run, nothing was changed)." : worst == Advisories ? "Result: advisories listed above (dry run, nothing was changed)." : "Result: refused (dry run, nothing was changed).");
            return worst;
        }
        catch (Exception)
        {
            error.WriteLine("Refused: key_rotation_check_failed. Nothing was changed.");   // never exception text: it could carry paths
            return Failed;
        }
    }

    private static int Rank(int code) => code switch { Ok => 0, Advisories => 1, BadConfig => 2, _ => 3 };

    private static int RunClass(KeyRotationClass c, DateTimeOffset now, int maxAge, TextWriter output)
    {
        output.WriteLine($"Key class: {c.Name}");
        if (c.Directory is null || !Path.IsPathFullyQualified(c.Directory) || c.ActiveKeyId is null || !c.IsValidKeyId(c.ActiveKeyId))
        { output.WriteLine("  Problem: configuration_missing_or_invalid (key directory and active key id are required)"); return BadConfig; }
        var dirInfo = new DirectoryInfo(c.Directory);
        if (!dirInfo.Exists || dirInfo.LinkTarget is not null) { output.WriteLine("  Problem: key_directory_unusable"); return BadConfig; }

        var rows = new List<(string Id, int AgeDays, bool Active, string Status)>();
        var files = dirInfo.EnumerateFiles("*" + c.Extension).Take(MaxFilesPerClass + 1).ToList();
        if (files.Count > MaxFilesPerClass) { output.WriteLine("  Problem: too_many_key_files"); return Failed; }
        foreach (var f in files.OrderBy(x => x.Name, StringComparer.Ordinal))
        {
            var id = Path.GetFileNameWithoutExtension(f.Name);
            if (!c.IsValidKeyId(id) || !StrictId(id)) continue;   // a file whose name is not a valid id is never listed (its name could be anything)
            var age = (int)Math.Max(0, (now - new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero)).TotalDays);
            rows.Add((id, age, string.Equals(id, c.ActiveKeyId, StringComparison.Ordinal), Status(c, f)));
        }

        var result = Ok;
        foreach (var r in rows)
        {
            output.WriteLine($"  Key {r.Id}: age_days={r.AgeDays} role={(r.Active ? "active" : "retained")} status={r.Status}");
            if (!r.Status.StartsWith("ok", StringComparison.Ordinal)) result = Advisories;
        }
        var active = rows.FirstOrDefault(r => r.Active);
        if (active.Id is null) { output.WriteLine("  Problem: active_key_file_missing"); return BadConfig; }
        if (active.Status is "unreadable_or_invalid" or "link_refused" or "permissions_open") { output.WriteLine("  Problem: active_key_unusable (the service refuses this key: audit/encryption would stop)"); return BadConfig; }
        if (c.SkipPermissionCheck) { output.WriteLine("  Finding: insecure_permissions_switch_set (AllowInsecureFilePermissions is true: key file permissions are not checked)"); result = Advisories; }
        foreach (var prev in c.PreviousKeyIds.Distinct(StringComparer.Ordinal))
            if (!rows.Any(r => r.Id == prev)) { output.WriteLine($"  Finding: previous_key_file_missing id={prev}"); result = Advisories; }
        if (active.AgeDays >= maxAge) { output.WriteLine($"  Finding: rotation_due (active key age {active.AgeDays} days, advisory threshold {maxAge})"); result = Advisories; }
        if (rows.Count == 1) output.WriteLine("  Note: only one key exists; no rotation has happened yet. Rotation ADDS a key (see the runbook); old keys are never deleted.");
        return result;
    }

    /// <summary>Only lowercase letters, digits and hyphen: the shared id rule uses <c>$</c>, which also matches before a trailing newline (backlog V-25), so the command itself refuses any control character.</summary>
    private static bool StrictId(string id) => id.Length is >= 1 and <= 32 && id.All(ch => ch is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    private static string Status(KeyRotationClass c, FileInfo f)
    {
        if (f.LinkTarget is not null) return "link_refused";
        byte[]? buffer = null;
        try
        {
            if (f.Length is < 40 or > 4096) return "unreadable_or_invalid";   // a FIFO or device reports length 0 and is refused here, before any open
            // ONE open; size and content come from the handle; at most 4097 bytes are read
            using var handle = File.OpenHandle(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.None);
            f.Refresh();
            if (f.LinkTarget is not null) return "link_refused";
            var length = RandomAccess.GetLength(handle);
            if (length is < 40 or > 4096) return "unreadable_or_invalid";
            buffer = new byte[(int)length + 1];
            var read = RandomAccess.Read(handle, buffer, 0);
            if (read != length) return "unreadable_or_invalid";
            Span<char> text = stackalloc char[(int)length];
            for (var k = 0; k < read; k++) { if (buffer[k] > 127) return "unreadable_or_invalid"; text[k] = (char)buffer[k]; }
            var decoded = new byte[Base64Length((int)length)];
            try
            {
                if (!Convert.TryFromBase64Chars(System.MemoryExtensions.Trim((ReadOnlySpan<char>)text), decoded, out var n) || n < AuditKeyHandle.MinimumKeyBytes) return "unreadable_or_invalid";
            }
            finally { CryptographicOperations.ZeroMemory(decoded); text.Clear(); }
        }
        catch (Exception) { return "unreadable_or_invalid"; }
        finally { if (buffer is not null) CryptographicOperations.ZeroMemory(buffer); }
        if (c.SkipPermissionCheck) return "ok_permissions_not_checked";
        try { AuditFilePermissions.EnsureOwnerOnly(f.DirectoryName!, f.FullName); }
        catch (Exception) { return "permissions_open"; }
        return "ok";
    }

    private static int Base64Length(int chars) => chars / 4 * 3 + 3;
}
