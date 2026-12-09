using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace Hasm.Api.Hosting;

public sealed class WindowsServiceConfigurationException(string message) : Exception(message);

/// <summary>
/// Windows Service hosting (backlog A-13, plan E2). INERT unless the process was started by the Windows Service Control Manager:
/// in console mode, under tests and on other platforms nothing here runs and the host is built exactly as before.
/// Settings: section "Hasm:Service" (ServiceName, LogDirectory) plus the standard Kestrel configuration ("Kestrel:Endpoints").
/// Fails closed: a missing or insecure setting stops the service at startup. Values (paths, certificate passwords) are never echoed
/// in messages or logs. No key custody or identity decision is made here: certificate material is whatever Kestrel's own
/// configuration supplies (file or certificate store), unchanged.
/// </summary>
public static class WindowsServiceHost
{
    public const string SectionName = "Hasm:Service";
    public const string DefaultServiceName = "HASM";

    /// <summary>True only when started by the Service Control Manager (always false on non-Windows).</summary>
    public static bool IsServiceMode() => WindowsServiceHelpers.IsWindowsService();

    public static string ServiceName(IConfiguration configuration)
    {
        var name = configuration[$"{SectionName}:ServiceName"];
        return string.IsNullOrWhiteSpace(name) ? DefaultServiceName : name.Trim();
    }

    /// <summary>
    /// Returns the problems (messages never contain configured values) for a service-mode configuration; empty = valid.
    /// In console mode (<paramref name="serviceMode"/> false) nothing is checked.
    /// </summary>
    public static IReadOnlyList<string> Validate(IConfiguration configuration, bool serviceMode)
    {
        var problems = new List<string>();
        if (!serviceMode) return problems;

        // Endpoint URLs injected from outside Kestrel's section would bypass the checks below.
        if (!string.IsNullOrWhiteSpace(configuration["URLS"]) || !string.IsNullOrWhiteSpace(configuration["urls"])
            || !string.IsNullOrWhiteSpace(configuration["HTTPS_PORTS"]) || !string.IsNullOrWhiteSpace(configuration["HTTP_PORTS"]))
            problems.Add("Service mode: URLS / HTTP_PORTS / HTTPS_PORTS are not allowed; define endpoints only in Kestrel:Endpoints.");

        var endpoints = configuration.GetSection("Kestrel:Endpoints").GetChildren().ToList();
        if (endpoints.Count == 0)
            problems.Add("Service mode: at least one HTTPS endpoint must be configured in Kestrel:Endpoints.");
        var defaultCert = configuration.GetSection("Kestrel:Certificates:Default");
        foreach (var ep in endpoints)
        {
            var url = ep["Url"];
            if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"Service mode: Kestrel endpoint '{ep.Key}' must have an https:// Url (plain http is refused).");
                continue;
            }
            if (!Uri.TryCreate(url.Replace("*", "wildcard").Replace("+", "wildcard"), UriKind.Absolute, out var uri) || uri.Port <= 0)
                problems.Add($"Service mode: Kestrel endpoint '{ep.Key}' Url is not a valid https URL with a port.");
            var cert = ep.GetSection("Certificate");
            var hasCert = HasCertificate(cert)
                || HasCertificate(configuration.GetSection("Kestrel:EndpointDefaults:Certificate")) || HasCertificate(defaultCert);
            if (!hasCert)
                problems.Add($"Service mode: Kestrel endpoint '{ep.Key}' has no certificate binding (Certificate:Path or Certificate:Subject/Store).");
        }

        problems.AddRange(ValidateLogDirectory(configuration[$"{SectionName}:LogDirectory"]));
        return problems;
    }

    private static bool HasCertificate(IConfigurationSection s) =>
        !string.IsNullOrWhiteSpace(s["Path"]) || (!string.IsNullOrWhiteSpace(s["Subject"]) && !string.IsNullOrWhiteSpace(s["Store"]));

    /// <summary>Pure path rules: required, absolute, no relative segments, no device or network (UNC) path.</summary>
    public static IReadOnlyList<string> ValidateLogDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return [$"Service mode: {SectionName}:LogDirectory is required."];
        var p = path.Trim();
        if (!Path.IsPathRooted(p) || p.StartsWith(@"\\", StringComparison.Ordinal) || p.StartsWith("//", StringComparison.Ordinal)
            || p.Split('/', '\\').Contains(".."))
            return [$"Service mode: {SectionName}:LogDirectory must be a local absolute path without relative segments."];
        return [];
    }

    /// <summary>An ACL entry reduced to what the protection rule needs.</summary>
    public readonly record struct AclEntry(string Sid, bool Allow, bool Writes);

    // Everyone, Authenticated Users, Users (BUILTIN\Users), Anonymous, Guests, Interactive, Network
    private static readonly HashSet<string> BroadSids = new(StringComparer.OrdinalIgnoreCase)
        { "S-1-1-0", "S-1-5-11", "S-1-5-32-545", "S-1-5-7", "S-1-5-32-546", "S-1-5-4", "S-1-5-2" };

    /// <summary>The directory is protected when no broad principal is allowed write access.</summary>
    public static bool IsProtected(IEnumerable<AclEntry> entries) =>
        !entries.Any(e => e.Allow && e.Writes && BroadSids.Contains(e.Sid));

    private const FileSystemRights WriteRights = FileSystemRights.WriteData | FileSystemRights.AppendData
        | FileSystemRights.WriteAttributes | FileSystemRights.WriteExtendedAttributes | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles
        | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    /// <summary>Creates the directory if needed and refuses it when a broad principal may write (Windows only).</summary>
    public static void EnsureProtectedLogDirectory(string path)
    {
        Directory.CreateDirectory(path);
        if (!OperatingSystem.IsWindows()) return;
        var rules = new DirectoryInfo(path).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier));
        var entries = rules.Cast<FileSystemAccessRule>().Select(r => new AclEntry(
            r.IdentityReference.Value, r.AccessControlType == AccessControlType.Allow, (r.FileSystemRights & WriteRights) != 0));
        if (!IsProtected(entries))
            throw new WindowsServiceConfigurationException("Service mode: the log directory grants write access to a broad group (Everyone, Users or Authenticated Users); restrict its ACL to SYSTEM, Administrators and the service account.");
    }

    /// <summary>Wires the service host. Call only when <see cref="IsServiceMode"/> is true.</summary>
    public static void Configure(WebApplicationBuilder builder)
    {
        var problems = Validate(builder.Configuration, true);
        if (problems.Count > 0)
            throw new WindowsServiceConfigurationException("Invalid Windows service configuration: " + string.Join(" ", problems));
        var logDir = Path.GetFullPath(builder.Configuration[$"{SectionName}:LogDirectory"]!.Trim());
        EnsureProtectedLogDirectory(logDir);
        builder.Services.AddWindowsService(o => o.ServiceName = ServiceName(builder.Configuration));
        builder.Logging.AddProvider(new DailyFileLoggerProvider(logDir));
    }
}

/// <summary>Minimal append-only daily log file (hasm-yyyyMMdd.log) in the protected directory; Information and above.</summary>
public sealed class DailyFileLoggerProvider(string directory, TimeProvider? time = null) : ILoggerProvider
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly object _gate = new();

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);
    public void Dispose() { }

    internal void Write(string line)
    {
        var file = Path.Combine(directory, $"hasm-{_time.GetUtcNow():yyyyMMdd}.log");
        lock (_gate)
        {
            try { File.AppendAllText(file, line + Environment.NewLine); }
            catch (IOException) { /* logging must never take the service down */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    private sealed class FileLogger(DailyFileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var line = $"{owner._time.GetUtcNow():O} {logLevel} {category}: {formatter(state, exception)}";
            if (exception is not null) line += $" | {exception.GetType().FullName}";   // type only; messages may carry values
            owner.Write(line);
        }
    }
}
