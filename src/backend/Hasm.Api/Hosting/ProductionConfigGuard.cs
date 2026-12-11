namespace Hasm.Api.Hosting;


public sealed class ProductionConfigurationException(string message) : Exception(message);

/// <summary>
/// Fail-closed start-up validation of a production composition (security audit 5.2 SA-09, SA-10). Strict mode is ON in Windows Service mode
/// (the installed product) and whenever <c>Hasm:Hosting:StrictProduction</c> is true; it can NOT be switched off in service mode. Disposable
/// console/test hosts (even with <c>ASPNETCORE_ENVIRONMENT=Production</c>) keep their documented opt-outs. Only setting names are reported, never values.
/// </summary>
public static class ProductionConfigGuard
{
    public const string StrictKey = "Hasm:Hosting:StrictProduction";

    /// <summary>The configuration opt-outs that weaken a safeguard and are refused in strict mode.</summary>
    public static readonly IReadOnlyList<string> RefusedOptOuts =
    [
        "Hasm:Database:AllowOverprivilegedSystemRuntime",
        "Hasm:Database:AllowOverprivilegedCompanyRuntime",
        "Hasm:Encryption:AllowInsecureFilePermissions",
        "Hasm:Backup:AllowInsecureFilePermissions",
        "Hasm:Audit:AllowInsecureFilePermissions",
    ];

    /// <summary>Fail closed: any non-empty value that is not an explicit "false" turns strict mode on; an unparsable value is additionally reported by <see cref="Validate"/>.</summary>
    public static bool IsStrict(IConfiguration configuration, bool serviceMode)
    {
        if (serviceMode) return true;
        var text = configuration[StrictKey]?.Trim();
        return !string.IsNullOrEmpty(text) && !(bool.TryParse(text, out var v) && !v);
    }

    private static bool IsLoopbackHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;   // an unset host is not proven loopback
        host = host.Trim().Trim('[', ']');
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || (System.Net.IPAddress.TryParse(host, out var ip) && System.Net.IPAddress.IsLoopback(ip));
    }

    /// <summary>Returns the list of violations (empty when valid or when strict mode is off).</summary>
    public static IReadOnlyList<string> Validate(IConfiguration configuration, bool serviceMode)
    {
        if (!IsStrict(configuration, serviceMode)) return [];
        var errors = new List<string>();
        var strictText = configuration[StrictKey]?.Trim();
        if (!string.IsNullOrEmpty(strictText) && !bool.TryParse(strictText, out _)) errors.Add($"{StrictKey} must be true or false.");
        foreach (var key in RefusedOptOuts)
        {
            var text = configuration[key]?.Trim();
            // anything that is not an explicit false is treated as enabled (an unparsable value must not slip through)
            if (!string.IsNullOrEmpty(text) && !(bool.TryParse(text, out var v) && !v))
                errors.Add($"{key} must not be enabled in a production installation.");
        }
        // Unencrypted development backups are never acceptable in an installed service (the setting is an acknowledgement text).
        if (!string.IsNullOrWhiteSpace(configuration["Hasm:Backup:UnencryptedDevTestOnly"]))
            errors.Add("Hasm:Backup:UnencryptedDevTestOnly must not be set in a production installation.");
        // A scanner on another host sends files unencrypted over the network; not acceptable in a production installation.
        var remote = configuration["Hasm:Attachments:Scanner:AllowRemoteHost"]?.Trim();
        if (!string.IsNullOrEmpty(remote) && !(bool.TryParse(remote, out var rv) && !rv))
            errors.Add("Hasm:Attachments:Scanner:AllowRemoteHost must not be enabled in a production installation.");
        // Non-validating database transport is tolerated only when the database is on this machine (all-in-one installation).
        var insecure = configuration["Hasm:Database:AllowInsecureTransport"]?.Trim();
        if (!string.IsNullOrEmpty(insecure) && !(bool.TryParse(insecure, out var iv) && !iv) && !IsLoopbackHost(configuration["Hasm:Database:Host"]))
            errors.Add("Hasm:Database:AllowInsecureTransport is allowed in a production installation only for a loopback database host.");
        if (!HasRestrictedHosts(configuration["AllowedHosts"]))
            errors.Add("AllowedHosts must list the exact server host names (semicolon separated); a missing value or a bare wildcard is refused in a production installation.");
        return errors;
    }

    public static void Enforce(IConfiguration configuration, bool serviceMode)
    {
        var errors = Validate(configuration, serviceMode);
        if (errors.Count > 0) throw new ProductionConfigurationException("Invalid production configuration: " + string.Join(" ", errors));
    }

    /// <summary>
    /// True when every entry names a host. Entries are resolved exactly like the host-filtering middleware (<see cref="HostString.FromUriComponent(string)"/>); a leading "*." subdomain wildcard is allowed,
    /// while the top-level wildcards of the middleware ("*", "[::]", "0.0.0.0", with or without a port) are refused.
    /// </summary>
    public static bool HasRestrictedHosts(string? allowedHosts)
    {
        if (string.IsNullOrWhiteSpace(allowedHosts)) return false;
        var entries = allowedHosts.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (entries.Length == 0) return false;
        foreach (var e in entries)
        {
            var host = HostString.FromUriComponent(e).Host;
            if (string.IsNullOrEmpty(host) || host is "*" or "[::]" or "0.0.0.0" or "*.") return false;
        }
        return true;
    }
}
