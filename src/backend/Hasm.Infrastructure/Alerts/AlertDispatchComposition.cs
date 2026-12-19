namespace Hasm.Infrastructure.Alerts;

/// <summary>CLOUD-OPS-1 C18: composes the existing alert channel, SMTP sender (retry, redaction, rate cap) and dispatch worker from configuration.
/// Gated: the key <c>Hasm:Alerts:Smtp:Enabled</c> must be exactly "true"; otherwise nothing is built (inert). When enabled, an incomplete or invalid configuration
/// refuses with fixed codes only (never a value, never a secret). Credentials come only from an owner-only secret file (<c>Hasm:Alerts:SecretFile</c>), never from configuration values.
/// The host calls this explicitly; it is not wired by default and starts no thread (StartAsync is the host's decision).</summary>
public static class AlertDispatchComposition
{
    public const string Prefix = "Hasm:Alerts:Smtp:";
    public const string SecretFileKey = "Hasm:Alerts:SecretFile";

    public sealed record Composed(SmtpAlertSender Sender, AlertDispatchWorker Worker);

    /// <summary>Returns null when alerting is not enabled. Throws <see cref="ArgumentException"/> with fixed codes when enabled but not safely configured.</summary>
    public static Composed? TryCompose(Func<string, string?> config, AlertChannel channel, ISmtpTransport transport, TimeProvider clock, Func<TimeSpan, CancellationToken, Task>? delay = null, ISecretSource? secretsOverride = null)
    {
        ArgumentNullException.ThrowIfNull(config); ArgumentNullException.ThrowIfNull(channel); ArgumentNullException.ThrowIfNull(transport); ArgumentNullException.ThrowIfNull(clock);
        if (!string.Equals(config(Prefix + "Enabled"), "true", StringComparison.Ordinal)) return null;
        var p = new List<string>();
        int Int(string k, int d) { var v = config(Prefix + k); if (v is null) return d; if (int.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var i)) return i; p.Add("smtp_config_" + k.ToLowerInvariant() + "_invalid"); return d; }
        bool Bool(string k, bool d) { var v = config(Prefix + k); if (v is null) return d; if (v is "true") return true; if (v is "false") return false; p.Add("smtp_config_" + k.ToLowerInvariant() + "_invalid"); return d; }
        var to = (config(Prefix + "To") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var useCred = Bool("UseCredentials", true);
        var secretFile = config(SecretFileKey);
        if (useCred && secretsOverride is null && string.IsNullOrWhiteSpace(secretFile)) p.Add("alert_secret_file_not_configured");
        var opt = new SmtpAlertOptions
        {
            Enabled = true,
            Host = config(Prefix + "Host") ?? "",
            Port = Int("Port", 587),
            UseTls = Bool("UseTls", true),
            AllowPlaintext = Bool("AllowPlaintext", false),
            From = config(Prefix + "From") ?? "",
            To = to,
            MaxAttempts = Int("MaxAttempts", 3),
            MaxMailsPerHour = Int("MaxMailsPerHour", 20),
            UseCredentials = useCred,
        };
        p.AddRange(SmtpAlertValidation.Validate(opt, transport.SupportsImplicitTls));
        if (p.Count > 0) throw new ArgumentException(string.Join(",", p.Distinct()));
        var secrets = secretsOverride ?? new FileSecretSource(secretFile ?? "");
        var sender = new SmtpAlertSender(opt, transport, secrets, clock, channel, delay);
        return new Composed(sender, new AlertDispatchWorker(channel, sender));
    }
}
