using System.Text;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Diagnostics;

namespace Hasm.Infrastructure.Alerts;

/// <summary>Where SMTP credentials come from. The ONLY way the sender obtains them. Throws <see cref="SecretSourceException"/> with a fixed code (never a path, value or inner text).</summary>
public interface ISecretSource
{
    /// <summary>Returns the secret value, or null when the name is not present.</summary>
    string? Read(string name);
}

public sealed class SecretSourceException(string code) : Exception(code) { public string Code { get; } = code; }

/// <summary>
/// Secret source backed by ONE owner-only file ("name=value" lines, # comments). Refused (fixed codes): relative path or ".." segment, missing file, link, not a regular file, over 4 KiB, group/other access (Linux mode bits via the existing
/// <see cref="AuditFilePermissions.EnsureOwnerOnly"/>, which also checks the directory; Windows ACLs there), unparsable line, duplicate name. No existing repository secret-store abstraction fits (only the MFA secret store and the installation-key wrap sources exist, for other purposes), so this small one is new.
/// </summary>
public sealed class FileSecretSource(string path) : ISecretSource
{
    private const int MaxBytes = 4096;

    public string? Read(string name)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.Split('/', '\\').Contains("..") || path.Contains('\0')) throw new SecretSourceException("secret_path_invalid");
        FileInfo fi;
        try
        {
            fi = new FileInfo(path);
            if (!fi.Exists) throw new SecretSourceException("secret_file_missing");
            if (fi.LinkTarget is not null || fi.Attributes.HasFlag(FileAttributes.ReparsePoint) || fi.Attributes.HasFlag(FileAttributes.Device)) throw new SecretSourceException("secret_file_link_refused");
            if (fi.Length > MaxBytes) throw new SecretSourceException("secret_file_too_large");
            try { AuditFilePermissions.EnsureOwnerOnly(fi.DirectoryName!, fi.FullName); }
            catch (Exception) { throw new SecretSourceException("secret_file_permissions"); }
        }
        catch (SecretSourceException) { throw; }
        catch (Exception) { throw new SecretSourceException("secret_file_unreadable"); }

        string text;
        try
        {
            using var fs = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (fs.Length > MaxBytes) throw new SecretSourceException("secret_file_too_large");
            var buf = new byte[fs.Length]; var n = 0;
            while (n < buf.Length) { var r = fs.Read(buf, n, buf.Length - n); if (r == 0) break; n += r; }
            text = new UTF8Encoding(false, true).GetString(buf, 0, n);
        }
        catch (SecretSourceException) { throw; }
        catch (Exception) { throw new SecretSourceException("secret_file_unreadable"); }

        string? found = null; var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var i = line.IndexOf('=');
            if (i <= 0) throw new SecretSourceException("secret_file_malformed");
            var k = line[..i].Trim();
            if (!seen.Add(k)) throw new SecretSourceException("secret_file_malformed");
            if (k == name) found = line[(i + 1)..];
        }
        return found;
    }
}

/// <summary>Credentials in transit to the transport. ToString never shows them.</summary>
public sealed class SmtpCredentials(string userName, string password)
{
    public string UserName { get; } = userName;
    public string Password { get; } = password;
    public override string ToString() => "SmtpCredentials([REDACTED])";
}

/// <summary>One mail, validated and ready: ASCII subject, strictly validated addresses, redacted plain-text body. No free-form header exists.</summary>
public sealed record SmtpMail(string From, IReadOnlyList<string> To, string Subject, string Body);

/// <summary>Connection facts for the transport.</summary>
public sealed record SmtpConnection(string Host, int Port, bool RequireTls, TimeSpan Timeout);

/// <summary>Transport failure with a fixed classification only (never server text).</summary>
public sealed class SmtpTransportException(bool transient) : Exception(transient ? "smtp_transient" : "smtp_permanent") { public bool Transient { get; } = transient; }

/// <summary>Socket-free abstraction over the actual SMTP client; tests use a fake. Must honour the token (the sender enforces the timeout through it) and must throw <see cref="SmtpTransportException"/> for server/network errors.</summary>
public interface ISmtpTransport
{
    Task SendAsync(SmtpMail mail, SmtpConnection connection, SmtpCredentials? credentials, CancellationToken ct);

    /// <summary>True only for a transport that can open an implicit-TLS connection (port 465, TLS from the first byte). The default is false: TLS on port 465 is then refused at construction (review L-3).</summary>
    bool SupportsImplicitTls => false;
}

public sealed record SmtpAlertOptions
{
    /// <summary>Disabled by default; a disabled sender refuses to send and validation is skipped.</summary>
    public bool Enabled { get; init; }
    public string Host { get; init; } = "";
    public int Port { get; init; } = 587;
    /// <summary>TLS is REQUIRED by default. Plaintext needs BOTH <c>UseTls=false</c> and <c>AllowPlaintext=true</c>, and a warning alert is raised.</summary>
    public bool UseTls { get; init; } = true;
    public bool AllowPlaintext { get; init; }
    public string From { get; init; } = "";
    public IReadOnlyList<string> To { get; init; } = [];
    public string SubjectPrefix { get; init; } = "[HASM]";
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(15);
    public int MaxAttempts { get; init; } = 3;
    public TimeSpan BaseDelay { get; init; } = TimeSpan.FromMilliseconds(500);
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromSeconds(8);
    /// <summary>Global cap across all codes (D-048 default 20 per hour): protects the mail server and the recipient.</summary>
    public int MaxMailsPerHour { get; init; } = 20;
    public AlertSeverity MinimumSeverity { get; init; } = AlertSeverity.Warning;
    /// <summary>Names inside the secret source. Empty user name = anonymous (credentials absent), which is allowed only when no names are set.</summary>
    public string UserSecretName { get; init; } = "smtp.username";
    public string PasswordSecretName { get; init; } = "smtp.password";
    public bool UseCredentials { get; init; } = true;
}

public enum SmtpSendStatus { Disabled, Sent, Failed, Refused, Skipped }

/// <summary>Result with a fixed code only.</summary>
public sealed record SmtpSendResult(SmtpSendStatus Status, string Code, int Attempts);

public static class SmtpAlertValidation
{
    /// <summary>Strict address: atom characters only, ONE '@', no display name, no quotes, no comments, no whitespace, no control characters, ASCII only. Total at most 254 characters.</summary>
    public static bool IsValidAddress(string? a)
    {
        if (string.IsNullOrEmpty(a) || a.Length > 254) return false;
        var at = a.IndexOf('@');
        if (at <= 0 || at != a.LastIndexOf('@')) return false;
        var local = a[..at]; var domain = a[(at + 1)..];
        if (local.Length > 64 || local[0] == '.' || local[^1] == '.' || local.Contains("..", StringComparison.Ordinal)) return false;
        foreach (var c in local) if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '_' or '%' or '+' or '-')) return false;
        return IsValidHost(domain, requireDot: true);
    }

    public static bool IsValidHost(string? host, bool requireDot = false)
    {
        if (string.IsNullOrEmpty(host) || host.Length > 253) return false;
        var labels = host.Split('.');
        if (requireDot && labels.Length < 2) return false;
        foreach (var l in labels)
        {
            if (l.Length is < 1 or > 63 || l[0] == '-' || l[^1] == '-') return false;
            foreach (var c in l) if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-')) return false;
        }
        return true;
    }

    /// <summary>Header-safe text: printable ASCII only (no CR, LF, NUL, other controls, no non-ASCII so no encoded word is ever needed), bounded.</summary>
    public static bool IsHeaderSafe(string? s, int maxLength)
    {
        if (s is null || s.Length > maxLength) return false;
        foreach (var c in s) if (c < 0x20 || c > 0x7E) return false;
        return true;
    }

    /// <summary>The implicit-TLS SMTP port (TLS from the first byte, no STARTTLS).</summary>
    public const int ImplicitTlsPort = 465;

    /// <summary>Fixed codes of every problem found (never the offending values). Empty = valid. A disabled configuration is reported valid (nothing will be sent).
    /// TLS on port 465 is refused (<c>smtp_implicit_tls_unsupported</c>) unless the transport supports implicit TLS: a STARTTLS-only transport would wait for a greeting that never comes until every attempt times out.</summary>
    public static IReadOnlyList<string> Validate(SmtpAlertOptions o, bool transportSupportsImplicitTls = false)
    {
        var p = new List<string>();
        if (!o.Enabled) return p;
        if (!IsValidHost(o.Host)) p.Add("smtp_host_invalid");
        if (o.Port is < 1 or > 65535) p.Add("smtp_port_invalid");
        if (!o.UseTls && !o.AllowPlaintext) p.Add("smtp_tls_required");
        if (o.UseTls && o.AllowPlaintext) p.Add("smtp_plaintext_setting_conflict");
        if (o.UseTls && o.Port == ImplicitTlsPort && !transportSupportsImplicitTls) p.Add("smtp_implicit_tls_unsupported");
        if (!IsValidAddress(o.From)) p.Add("smtp_from_invalid");
        if (o.To is null || o.To.Count is < 1 or > 10 || o.To.Any(a => !IsValidAddress(a)) || o.To.Distinct(StringComparer.OrdinalIgnoreCase).Count() != o.To.Count) p.Add("smtp_recipients_invalid");
        if (!IsHeaderSafe(o.SubjectPrefix, 40)) p.Add("smtp_subject_prefix_invalid");
        if (o.Timeout < TimeSpan.FromSeconds(1) || o.Timeout > TimeSpan.FromSeconds(120)) p.Add("smtp_timeout_invalid");
        if (o.MaxAttempts is < 1 or > 5) p.Add("smtp_attempts_invalid");
        if (o.BaseDelay < TimeSpan.Zero || o.MaxDelay < o.BaseDelay || o.MaxDelay > TimeSpan.FromMinutes(1)) p.Add("smtp_backoff_invalid");
        if (o.MaxMailsPerHour is < 1 or > 1000) p.Add("smtp_rate_invalid");
        if (o.UseCredentials && (!AlertChannel.IsValidToken(o.UserSecretName) || !AlertChannel.IsValidToken(o.PasswordSecretName) || o.UserSecretName == o.PasswordSecretName)) p.Add("smtp_secret_names_invalid");
        return p;
    }
}

/// <summary>Builds the mail from a delivered alert: subject = prefix + severity + code (all validated, ASCII), body = redacted text only, re-redacted here (defence in depth).</summary>
public static class AlertMailBuilder
{
    public const int MaxBodyChars = 2000;

    public static SmtpMail Build(SmtpAlertOptions o, AlertEvent e)
    {
        if (!AlertChannel.IsValidToken(e.Code)) throw new SmtpSendRefusedException("smtp_alert_code_invalid");
        var subject = $"{o.SubjectPrefix} {e.Severity.ToString().ToUpperInvariant()} {e.Code}";
        if (!SmtpAlertValidation.IsHeaderSafe(subject, 200)) throw new SmtpSendRefusedException("smtp_subject_invalid");
        var source = AlertChannel.IsValidToken(e.Source) ? e.Source : AlertChannel.InvalidSource;
        var msg = LogRedactor.RedactText(e.Message);
        if (msg.Length > MaxBodyChars) msg = msg[..MaxBodyChars] + "...[TRUNCATED]";
        var body = new StringBuilder()
            .Append("Severity: ").Append(e.Severity).Append("\r\n")
            .Append("Code: ").Append(e.Code).Append("\r\n")
            .Append("Source: ").Append(source).Append("\r\n")
            .Append("Time (UTC): ").Append(e.TimestampUtc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture)).Append("\r\n")
            .Append("Suppressed since last: ").Append(e.SuppressedSinceLast).Append("\r\n\r\n")
            .Append(msg).Append("\r\n").ToString();
        return new SmtpMail(o.From, o.To.ToArray(), subject, body);
    }
}

public sealed class SmtpSendRefusedException(string code) : Exception(code) { public string Code { get; } = code; }

/// <summary>
/// Phase 4.6 S6: SMTP alert sender, INERT (no host, DI, endpoint or scheduler uses it; no real network in tests: <see cref="ISmtpTransport"/> is faked). Disabled by default; enabled configuration is validated fail closed (the constructor throws <see cref="ArgumentException"/> with fixed codes only).
/// TLS required unless plaintext is explicitly allowed (then an alert channel is mandatory and a Warning alert is raised on it at construction); TLS on port 465 needs a transport with implicit TLS. Credentials come ONLY from <see cref="ISecretSource"/>, are read per send, handed to the transport and never stored, logged or put in an exception or result.
/// Retry: transient failures and timeouts only, exponential backoff (base * 2^(n-1), capped, no jitter so tests are deterministic). A sliding one-hour cap limits mails. Results carry fixed codes only.
/// </summary>
public sealed class SmtpAlertSender
{
    private readonly SmtpAlertOptions opt;
    private readonly ISmtpTransport transport;
    private readonly ISecretSource secrets;
    private readonly TimeProvider clock;
    private readonly Func<TimeSpan, CancellationToken, Task> delay;
    private readonly object gate = new();
    private readonly Queue<DateTimeOffset> sentTimes = new();

    public SmtpAlertSender(SmtpAlertOptions options, ISmtpTransport transport, ISecretSource secrets, TimeProvider clock, AlertChannel? channel = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        ArgumentNullException.ThrowIfNull(options); ArgumentNullException.ThrowIfNull(transport); ArgumentNullException.ThrowIfNull(secrets); ArgumentNullException.ThrowIfNull(clock);
        var problems = SmtpAlertValidation.Validate(options, transport.SupportsImplicitTls).ToList();
        // Review L-2: the plaintext warning must always be raised, so plaintext without an alert channel is refused (fail closed) instead of running silently.
        if (options.Enabled && !options.UseTls && options.AllowPlaintext && channel is null) problems.Add("smtp_plaintext_requires_alert_channel");
        if (problems.Count > 0) throw new ArgumentException(string.Join(",", problems));
        opt = options; this.transport = transport; this.secrets = secrets; this.clock = clock;
        this.delay = delay ?? ((d, ct) => Task.Delay(d, ct));
        if (opt.Enabled && !opt.UseTls) channel!.Raise(AlertSeverity.Warning, "smtp_plaintext_in_use", "SMTP alerts are configured WITHOUT TLS (plaintext explicitly allowed); mail content and credentials can be read on the network.", source: "smtp");
    }

    public async Task<SmtpSendResult> SendAsync(AlertEvent alert, CancellationToken ct = default)
    {
        if (!opt.Enabled) return new(SmtpSendStatus.Disabled, "smtp_disabled", 0);
        if (alert.Severity < opt.MinimumSeverity) return new(SmtpSendStatus.Skipped, "smtp_below_minimum_severity", 0);
        SmtpMail mail;
        try { mail = AlertMailBuilder.Build(opt, alert); }
        catch (SmtpSendRefusedException ex) { return new(SmtpSendStatus.Refused, ex.Code, 0); }
        catch (Exception) { return new(SmtpSendStatus.Refused, "smtp_mail_build_failed", 0); }
        if (!TryReserveSlot()) return new(SmtpSendStatus.Refused, "smtp_rate_limited", 0);

        SmtpCredentials? creds = null;
        if (opt.UseCredentials)
        {
            try
            {
                var u = secrets.Read(opt.UserSecretName); var p = secrets.Read(opt.PasswordSecretName);
                if (string.IsNullOrEmpty(u) || string.IsNullOrEmpty(p)) return new(SmtpSendStatus.Refused, "smtp_credentials_missing", 0);
                if (!ClearOfControl(u) || !ClearOfControl(p)) return new(SmtpSendStatus.Refused, "smtp_credentials_invalid", 0);
                creds = new SmtpCredentials(u, p);
            }
            catch (SecretSourceException ex) { return new(SmtpSendStatus.Refused, ex.Code, 0); }
            catch (Exception) { return new(SmtpSendStatus.Refused, "smtp_credentials_unavailable", 0); }
        }

        var conn = new SmtpConnection(opt.Host, opt.Port, opt.UseTls, opt.Timeout);
        for (var attempt = 1; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var transient = true;
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(opt.Timeout);
                await transport.SendAsync(mail, conn, creds, cts.Token).ConfigureAwait(false);
                return new(SmtpSendStatus.Sent, "smtp_sent", attempt);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (OperationCanceledException) { transient = true; }   // our timeout
            catch (SmtpTransportException ex) { transient = ex.Transient; }
            catch (Exception) { transient = false; }   // unknown failure: not retried, text dropped
            if (!transient) return new(SmtpSendStatus.Failed, "smtp_failed_permanent", attempt);
            if (attempt >= opt.MaxAttempts) return new(SmtpSendStatus.Failed, "smtp_failed_after_retries", attempt);
            await delay(Backoff(attempt), ct).ConfigureAwait(false);
        }
    }

    internal TimeSpan Backoff(int failedAttempt)
    {
        var ms = opt.BaseDelay.TotalMilliseconds * Math.Pow(2, Math.Min(failedAttempt - 1, 20));
        return TimeSpan.FromMilliseconds(Math.Min(ms, opt.MaxDelay.TotalMilliseconds));
    }

    private static bool ClearOfControl(string s)
    {
        if (s.Length > 512) return false;
        foreach (var c in s) if (char.IsControl(c)) return false;
        return true;
    }

    private bool TryReserveSlot()
    {
        var now = clock.GetUtcNow();
        lock (gate)
        {
            while (sentTimes.Count > 0 && now - sentTimes.Peek() >= TimeSpan.FromHours(1)) sentTimes.Dequeue();
            if (sentTimes.Count >= opt.MaxMailsPerHour) return false;
            sentTimes.Enqueue(now);
            return true;
        }
    }
}

/// <summary>
/// Real transport over System.Net.Mail.SmtpClient (STARTTLS when TLS is required; implicit TLS on port 465 is NOT supported by SmtpClient). Certificate validation is left at the platform default (never overridden). Server and exception text is dropped.
/// NOT VERIFIED: never run against a real server in this package (no network); the tests use fakes.
/// </summary>
public sealed class SystemNetSmtpTransport : ISmtpTransport
{
    public async Task SendAsync(SmtpMail mail, SmtpConnection connection, SmtpCredentials? credentials, CancellationToken ct)
    {
        try
        {
            using var client = new System.Net.Mail.SmtpClient(connection.Host, connection.Port)
            {
                EnableSsl = connection.RequireTls, Timeout = (int)Math.Min(connection.Timeout.TotalMilliseconds, int.MaxValue),
                DeliveryMethod = System.Net.Mail.SmtpDeliveryMethod.Network, UseDefaultCredentials = false
            };
            if (credentials is not null) client.Credentials = new System.Net.NetworkCredential(credentials.UserName, credentials.Password);
            using var msg = new System.Net.Mail.MailMessage { From = new System.Net.Mail.MailAddress(mail.From), Subject = mail.Subject, Body = mail.Body, BodyEncoding = Encoding.UTF8, SubjectEncoding = Encoding.ASCII, IsBodyHtml = false };
            foreach (var t in mail.To) msg.To.Add(new System.Net.Mail.MailAddress(t));
            await client.SendMailAsync(msg, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (System.Net.Mail.SmtpException ex) { throw new SmtpTransportException(ex.StatusCode is not (System.Net.Mail.SmtpStatusCode.MailboxUnavailable or System.Net.Mail.SmtpStatusCode.ClientNotPermitted or System.Net.Mail.SmtpStatusCode.MustIssueStartTlsFirst or System.Net.Mail.SmtpStatusCode.CommandNotImplemented)); }
        catch (Exception) { throw new SmtpTransportException(transient: false); }
    }
}
