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

    public static bool IsStrict(IConfiguration configuration, bool serviceMode) =>
        serviceMode || (bool.TryParse(configuration[StrictKey], out var strict) && strict);

    /// <summary>Returns the list of violations (empty when valid or when strict mode is off).</summary>
    public static IReadOnlyList<string> Validate(IConfiguration configuration, bool serviceMode)
    {
        if (!IsStrict(configuration, serviceMode)) return [];
        var errors = new List<string>();
        foreach (var key in RefusedOptOuts)
        {
            var text = configuration[key]?.Trim();
            // anything that is not an explicit false is treated as enabled (an unparsable value must not slip through)
            if (!string.IsNullOrEmpty(text) && !(bool.TryParse(text, out var v) && !v))
                errors.Add($"{key} must not be enabled in a production installation.");
        }
        if (!HasRestrictedHosts(configuration["AllowedHosts"]))
            errors.Add("AllowedHosts must list the exact server host names (semicolon separated); a missing value or a bare wildcard is refused in a production installation.");
        return errors;
    }

    public static void Enforce(IConfiguration configuration, bool serviceMode)
    {
        var errors = Validate(configuration, serviceMode);
        if (errors.Count > 0) throw new ProductionConfigurationException("Invalid production configuration: " + string.Join(" ", errors));
    }

    /// <summary>True when every entry names a host (a leading "*." subdomain wildcard is allowed, a bare "*" or "*:port" is not).</summary>
    public static bool HasRestrictedHosts(string? allowedHosts)
    {
        if (string.IsNullOrWhiteSpace(allowedHosts)) return false;
        var entries = allowedHosts.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (entries.Length == 0) return false;
        foreach (var e in entries)
        {
            var host = e.StartsWith('[') ? e : e.Split(':')[0];
            if (host.Length == 0 || host == "*") return false;
        }
        return true;
    }
}
