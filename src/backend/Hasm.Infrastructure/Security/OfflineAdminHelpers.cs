using System.Text;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Backup;

namespace Hasm.Infrastructure.Security;

/// <summary>
/// Operator identity recorded in the audit detail of the offline administrative grants and revocations (finding F-392). The audit event has no actor USER
/// (offline commands act through the privileged database account), so the operating-system account that ran the tool is recorded in the detail text, in the
/// ONE existing format of the backup audit (<see cref="BackupAudit.Operator"/>: <c>os:&lt;account&gt;</c>). It is a forensic hint taken from the
/// environment, NOT authentication; the value is reduced to a safe, bounded character set so it can never inject text into the audited detail.
/// </summary>
public static class OfflineOperator
{
    public const int MaxLength = 64 + 3;

    /// <summary>Keeps letters, digits and . _ - : (at most 67 characters); anything else becomes '_'. Empty becomes "unknown".</summary>
    public static string Sanitize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "unknown";
        var sb = new StringBuilder(Math.Min(raw.Length, MaxLength));
        foreach (var ch in raw.Trim())
        {
            if (sb.Length >= MaxLength) break;
            sb.Append(char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '-' or ':' ? ch : '_');
        }
        return sb.Length == 0 ? "unknown" : sb.ToString();
    }

    public static string Current() => Sanitize(BackupAudit.Operator());

    /// <summary>The audit detail with the operator appended, or the detail unchanged when no operator is configured.</summary>
    public static string Append(string detail, string? operatorName) => operatorName is null ? detail : $"{detail}; operator: {Sanitize(operatorName)}";
}

/// <summary>
/// Writes an operator-requested report file (finding F-393). The file is created OWNER-ONLY from the start through <see cref="AuditFilePermissions"/> (mode 0600 on
/// Unix at creation, ACL restricted to the current user on Windows). Without overwrite it is created exclusively (O_EXCL: an existing file or a symbolic link, even a
/// dangling one, is never opened). With overwrite the content goes to a NEW owner-only temporary file in the same folder that then replaces the target atomically, so a
/// file or link planted by another account is replaced (never written through, never kept with its owner and mode). The path is resolved to a full path first.
/// </summary>
public static class ReportFileWriter
{
    public enum Outcome { Written, AlreadyExists, Refused, Failed }

    public readonly record struct Result(Outcome Outcome, string? Error = null);

    public static async Task<Result> WriteAsync(string path, string text, bool overwrite, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0')) return new(Outcome.Refused);
        string full;
        try { full = Path.GetFullPath(path); } catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return new(Outcome.Refused); }
        var dir = Path.GetDirectoryName(full);
        if (dir is null || !Directory.Exists(dir) || Directory.Exists(full)) return new(Outcome.Refused);
        var content = new UTF8Encoding(false).GetBytes(text);
        ct.ThrowIfCancellationRequested();
        if (!overwrite)
        {
            try { AuditFilePermissions.CreateOwnerOnlyFile(full, content); return new(Outcome.Written); }
            catch (IOException) when (File.Exists(full) || new FileInfo(full).LinkTarget is not null) { return new(Outcome.AlreadyExists); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { TryDelete(full, created: false); return new(e is UnauthorizedAccessException ? Outcome.Refused : Outcome.Failed, e.GetType().Name + ": " + e.Message); }
        }
        var temp = Path.Combine(dir, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            AuditFilePermissions.CreateOwnerOnlyFile(temp, content);
            File.Move(temp, full, overwrite: true);                                  // rename: replaces the directory entry (a link included) and never writes through it
            return new(Outcome.Written);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            TryDelete(temp, created: true);
            return new(e is UnauthorizedAccessException ? Outcome.Refused : Outcome.Failed, e.GetType().Name + ": " + e.Message);
        }
    }

    private static void TryDelete(string path, bool created) { if (!created) return; try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
