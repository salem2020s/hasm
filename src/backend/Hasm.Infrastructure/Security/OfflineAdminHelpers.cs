using System.Text;

namespace Hasm.Infrastructure.Security;

/// <summary>
/// Operator identity recorded in the audit detail of the offline administrative grants and revocations (finding F-392). The audit event has no actor USER
/// (offline commands act through the privileged database account), so the operating-system account that ran the tool is recorded in the detail text.
/// It is a forensic hint taken from the environment, NOT authentication. The value is reduced to a safe, bounded character set so it can never inject
/// extra text into the audited detail.
/// </summary>
public static class OfflineOperator
{
    public const int MaxLength = 64;

    /// <summary>Keeps letters, digits and . _ - @ \ (at most 64 characters); anything else becomes '_'. Empty or unreadable becomes "unknown".</summary>
    public static string Sanitize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "unknown";
        var sb = new StringBuilder(Math.Min(raw.Length, MaxLength));
        foreach (var ch in raw.Trim())
        {
            if (sb.Length >= MaxLength) break;
            sb.Append(char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '-' or '@' or '\\' ? ch : '_');
        }
        return sb.Length == 0 ? "unknown" : sb.ToString();
    }

    public static string Current()
    {
        try { return Sanitize(Environment.UserName); }
        catch (InvalidOperationException) { return "unknown"; }
    }

    /// <summary>The audit detail with the operator appended, or the detail unchanged when no operator is configured.</summary>
    public static string Append(string detail, string? operatorName) => operatorName is null ? detail : $"{detail}; operator: {Sanitize(operatorName)}";
}

/// <summary>
/// Writes an operator-requested report file (finding F-393): owner-only permissions on Unix, never follows or replaces a symbolic link, and refuses to
/// overwrite an existing file unless the caller passes overwrite explicitly.
/// </summary>
public static class ReportFileWriter
{
    public enum Outcome { Written, AlreadyExists, Refused }

    public static async Task<Outcome> WriteAsync(string path, string text, bool overwrite, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0')) return Outcome.Refused;
        FileInfo info;
        try { info = new FileInfo(path); } catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return Outcome.Refused; }
        if (info.Directory is null || !info.Directory.Exists) return Outcome.Refused;
        if (Directory.Exists(info.FullName)) return Outcome.Refused;
        if (info.LinkTarget is not null) return Outcome.Refused;                    // never write through a symbolic link
        if (info.Exists && !overwrite) return Outcome.AlreadyExists;
        var options = new FileStreamOptions { Mode = overwrite ? FileMode.OpenOrCreate : FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        try
        {
            await using var stream = new FileStream(info.FullName, options);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(info.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite);   // also tightens an existing file that is overwritten
            stream.SetLength(0);
            await stream.WriteAsync(new UTF8Encoding(false).GetBytes(text), ct);
            return Outcome.Written;
        }
        catch (IOException) when (!overwrite) { return Outcome.AlreadyExists; }
        catch (UnauthorizedAccessException) { return Outcome.Refused; }
    }
}
