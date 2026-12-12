using System.Security.AccessControl;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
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
        // Kestrel does NOT read a certificate from Kestrel:EndpointDefaults (it would fall back to a development certificate),
        // so only the endpoint's own Certificate or Kestrel:Certificates:Default count as a binding.
        var defaultCert = HasCertificate(configuration.GetSection("Kestrel:Certificates:Default"));
        foreach (var ep in endpoints)
        {
            var url = ep["Url"];
            if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"Service mode: Kestrel endpoint '{ep.Key}' must have an https:// Url (plain http is refused).");
                continue;
            }
            if (!HasExplicitPort(url))
                problems.Add($"Service mode: Kestrel endpoint '{ep.Key}' Url must be an https URL with an explicit port (1-65535).");
            if (!HasCertificate(ep.GetSection("Certificate")) && !defaultCert)
                problems.Add($"Service mode: Kestrel endpoint '{ep.Key}' has no certificate binding (its own Certificate:Path or Certificate:Subject, or Kestrel:Certificates:Default).");
        }

        problems.AddRange(ValidateLogDirectory(configuration[$"{SectionName}:LogDirectory"]));
        if (!TryPositive(configuration[$"{SectionName}:LogMaxFileMegabytes"], out _))
            problems.Add($"Service mode: {SectionName}:LogMaxFileMegabytes must be a positive whole number.");
        if (!TryPositive(configuration[$"{SectionName}:LogRetainedDays"], out _))
            problems.Add($"Service mode: {SectionName}:LogRetainedDays must be a positive whole number.");
        return problems;
    }

    private static bool TryPositive(string? text, out int value)
    {
        value = 0;
        return string.IsNullOrWhiteSpace(text) || (int.TryParse(text, out value) && value > 0 && value <= 100_000);
    }

    private static bool HasCertificate(IConfigurationSection s) =>
        !string.IsNullOrWhiteSpace(s["Path"]) || !string.IsNullOrWhiteSpace(s["Subject"]);

    private static readonly Regex PortRule = new(@"^https://[^/?#@\s]+:(?<p>\d{1,5})(/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>String-level: https://host:port with a port in 1-65535 (a missing port is not accepted).</summary>
    public static bool HasExplicitPort(string url)
    {
        var m = PortRule.Match(url);
        return m.Success && int.Parse(m.Groups["p"].Value) is >= 1 and <= 65535;
    }

    /// <summary>
    /// String-level (OS independent) rules for a Windows log directory: a fully qualified local drive path (X:\ or X:/), no NT/device
    /// prefix (\\?\, \\.\, \??\), no UNC, no drive-relative (C:logs) or root-relative (\logs) form, no further colon, no ".." segment.
    /// </summary>
    public static IReadOnlyList<string> ValidateLogDirectory(string? path)
    {
        const string msg = $"Service mode: {SectionName}:LogDirectory must be a local absolute path on a drive (for example C:\\ProgramData\\HASM\\logs) without relative segments, network or device prefixes.";
        if (string.IsNullOrWhiteSpace(path))
            return [$"Service mode: {SectionName}:LogDirectory is required."];
        var p = path.Trim();
        var ok = p.Length >= 4 && char.IsAsciiLetter(p[0]) && p[1] == ':' && (p[2] == '\\' || p[2] == '/')
            && p.IndexOf(':', 2) < 0 && !p.Contains('?') && !p.Contains('*') && !p.Contains('<') && !p.Contains('>') && !p.Contains('|') && !p.Contains('"')
            && !p.Split('/', '\\').Contains("..") && !p.Split('/', '\\').Contains(".")
            && !p[2..].StartsWith("\\\\", StringComparison.Ordinal) && !p[2..].StartsWith("//", StringComparison.Ordinal)
            && p.All(c => c >= ' ')
            && !p[3..].Split('/', '\\').Any(IsUnsafeSegment);
        return ok ? [] : [msg];
    }

    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
        { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
          "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

    /// <summary>Legacy DOS device names (with or without extension, trailing spaces) and segments ending in a space or dot (Windows behaviour NOT VERIFIED).</summary>
    public static bool IsUnsafeSegment(string segment)
    {
        if (segment.Length == 0) return false;
        if (segment.EndsWith(' ') || segment.EndsWith('.')) return true;
        var dot = segment.IndexOf('.');
        var stem = (dot < 0 ? segment : segment[..dot]).TrimEnd(' ');
        return DeviceNames.Contains(stem);
    }

    /// <summary>The directory, then each ancestor up to the drive root (string-level, OS independent).</summary>
    public static IEnumerable<string> SelfAndAncestors(string path)
    {
        var p = path.Trim().TrimEnd('\\', '/');
        while (p.Length > 2)
        {
            yield return p;
            var i = p.LastIndexOfAny(['\\', '/']);
            if (i < 0) yield break;
            p = p[..i];
        }
        if (p.Length == 2) yield return p + "\\";
    }

    /// <summary>True when any of the directory or its ancestors is a reparse point (junction or symbolic link).</summary>
    public static bool HasReparsePoint(string path, Func<string, bool> isReparsePoint) =>
        SelfAndAncestors(path).Any(isReparsePoint);

    /// <summary>An ACL entry reduced to what the protection rule needs: the raw access mask (generic bits included).</summary>
    public readonly record struct AclEntry(string Sid, bool Allow, int Mask);

    private const int WriteMask = 0x2 /*WriteData*/ | 0x4 /*AppendData*/ | 0x10 /*WriteEA*/ | 0x40 /*DeleteChild*/ | 0x100 /*WriteAttributes*/
        | 0x10000 /*Delete*/ | 0x40000 /*WriteDAC*/ | 0x80000 /*WriteOwner*/ | 0x40000000 /*GENERIC_WRITE*/ | 0x10000000 /*GENERIC_ALL*/;

    /// <summary>SYSTEM, Administrators, TrustedInstaller, CREATOR OWNER (resolves to the owner, which is checked separately).</summary>
    public static readonly IReadOnlySet<string> AlwaysAllowedSids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "S-1-5-18", "S-1-5-32-544", "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", "S-1-3-0" };

    /// <summary>
    /// ALLOW-LIST rule: only SYSTEM, Administrators, TrustedInstaller and the service account (and CREATOR OWNER) may hold any write,
    /// delete, change-permission or take-ownership right (generic bits included), and the owner must be SYSTEM, Administrators or
    /// the service account. Anyone else with such a right, including a single local user, any group or an unknown SID, is refused.
    /// Deny entries are ignored (they can only narrow).
    /// </summary>
    public static bool IsProtected(IEnumerable<AclEntry> entries, string? ownerSid, string? serviceAccountSid)
    {
        bool Allowed(string sid) => AlwaysAllowedSids.Contains(sid) || (!string.IsNullOrEmpty(serviceAccountSid) && string.Equals(sid, serviceAccountSid, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(ownerSid) || !Allowed(ownerSid) || ownerSid == "S-1-3-0") return false;
        return !entries.Any(e => e.Allow && (e.Mask & WriteMask) != 0 && !Allowed(e.Sid));
    }

    private const int RemoveOrChangeMask = 0x40 /*DeleteChild*/ | 0x10000 /*Delete*/ | 0x40000 /*WriteDAC*/ | 0x80000 /*WriteOwner*/
        | 0x40000000 /*GENERIC_WRITE*/ | 0x10000000 /*GENERIC_ALL*/;

    /// <summary>
    /// Rule for every ancestor below the drive root: the owner must be allowed, and no principal outside the allow-list may be able
    /// to delete or rename children, change the permissions, take ownership or hold generic write/all. Plain create-file and
    /// create-folder rights (Users on C:\ProgramData) stay permitted because they cannot remove or replace an existing child.
    /// </summary>
    public static bool IsProtectedAncestor(IEnumerable<AclEntry> entries, string? ownerSid, string? serviceAccountSid)
    {
        bool Allowed(string sid) => AlwaysAllowedSids.Contains(sid) || (!string.IsNullOrEmpty(serviceAccountSid) && string.Equals(sid, serviceAccountSid, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(ownerSid) || !Allowed(ownerSid) || ownerSid == "S-1-3-0") return false;
        return !entries.Any(e => e.Allow && (e.Mask & RemoveOrChangeMask) != 0 && !Allowed(e.Sid));
    }

    private static bool IsReparsePointOnDisk(string d) => Directory.Exists(d) && (File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0;

    /// <summary>
    /// Refuses the directory when it, or an existing ancestor, is a reparse point (checked BEFORE anything is created, so a junctioned
    /// parent never causes a directory to be created in its target), creates it if needed, checks again, and (Windows) applies
    /// <see cref="IsProtected"/> to the leaf and <see cref="IsProtectedAncestor"/> to every ancestor below the drive root.
    /// </summary>
    public static void EnsureProtectedLogDirectory(string path, string? serviceAccountSid)
    {
        const string reparse = "Service mode: the log directory or one of its parent directories is a junction or symbolic link, which is refused.";
        if (HasReparsePoint(path, IsReparsePointOnDisk)) throw new WindowsServiceConfigurationException(reparse);
        Directory.CreateDirectory(path);
        if (HasReparsePoint(path, IsReparsePointOnDisk)) throw new WindowsServiceConfigurationException(reparse);
        if (OperatingSystem.IsWindows() && !IsProtectedOnDisk(path, serviceAccountSid))
            throw new WindowsServiceConfigurationException("Service mode: the log directory or a parent directory is not protected; only SYSTEM, Administrators and the service account may own it or be able to write to, delete from or change permissions on it.");
    }

    [SupportedOSPlatform("windows")]
    private static bool IsProtectedOnDisk(string path, string? serviceAccountSid)
    {
        foreach (var dir in SelfAndAncestors(path))
        {
            var isDriveRoot = dir.Length == 3 && dir[1] == ':';
            if (isDriveRoot) continue;
            var sec = new DirectoryInfo(dir).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
            var owner = (sec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier)?.Value;
            var entries = sec.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
                .Select(r => new AclEntry(r.IdentityReference.Value, r.AccessControlType == AccessControlType.Allow, (int)r.FileSystemRights)).ToList();
            var ok = dir == path.Trim().TrimEnd('\\', '/') ? IsProtected(entries, owner, serviceAccountSid) : IsProtectedAncestor(entries, owner, serviceAccountSid);
            if (!ok) return false;
        }
        return true;
    }

    [SupportedOSPlatform("windows")]
    private static string? CurrentSid() => WindowsIdentity.GetCurrent().User?.Value;

    /// <summary>Arguments for service mode: configuration files are not watched, so Kestrel endpoints cannot change after validation.</summary>
    public static string[] ServiceArgs(string[] args) => [.. args, "--hostBuilder:reloadConfigOnChange=false"];

    /// <summary>Wires the service host. Call only when <see cref="IsServiceMode"/> is true.</summary>
    public static void Configure(WebApplicationBuilder builder)
    {
        var problems = Validate(builder.Configuration, true);
        if (problems.Count > 0)
            throw new WindowsServiceConfigurationException("Invalid Windows service configuration: " + string.Join(" ", problems));
        var logDir = Path.GetFullPath(builder.Configuration[$"{SectionName}:LogDirectory"]!.Trim());
        var sid = OperatingSystem.IsWindows() ? CurrentSid() : null;
        EnsureProtectedLogDirectory(logDir, sid);
        builder.Services.AddWindowsService(o => o.ServiceName = ServiceName(builder.Configuration));
        // The Windows Event Log provider (added by the host and by AddWindowsService) would write full exception text to the Application
        // log. In service mode it is removed: the only provider is the protected daily file, which writes the exception TYPE only.
        var maxMb = int.TryParse(builder.Configuration[$"{SectionName}:LogMaxFileMegabytes"], out var mb) ? mb : 50;
        var days = int.TryParse(builder.Configuration[$"{SectionName}:LogRetainedDays"], out var d) ? d : 14;
        var provider = new DailyFileLoggerProvider(logDir, maxMb * 1024L * 1024L, days, revalidate: () => EnsureProtectedLogDirectory(logDir, sid));
        ConfigureLogging(builder.Logging, provider);
        // Fail closed: if the log directory stops being protected, logging stops, the reason goes to stderr and the service is stopped.
        builder.Services.AddHostedService(sp => new LogGuard(sp.GetRequiredService<IHostApplicationLifetime>(), provider));
    }

    /// <summary>Removes every logger provider (including the Windows Event Log) and installs only the protected file provider.</summary>
    public static void ConfigureLogging(ILoggingBuilder logging, DailyFileLoggerProvider provider)
    {
        logging.ClearProviders();
        logging.AddProvider(provider);
    }

    private sealed class LogGuard(IHostApplicationLifetime lifetime, DailyFileLoggerProvider provider) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            provider.OnDisabled = reason => { Console.Error.WriteLine(reason); lifetime.StopApplication(); };
            return Task.CompletedTask;
        }
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

/// <summary>
/// Append-only daily log file (hasm-yyyyMMdd.log), Information and above, in the protected directory. The directory is re-validated
/// and the file opened ONCE per day (not by path on every line): later writes use that open handle, so replacing the directory by a
/// junction afterwards does not redirect them. Residual TOCTOU: between the re-validation and the open on day rollover (and at
/// service start) a privileged-directory attacker is excluded only by the ACL/owner/reparse checks, not by an atomic open.
/// Size cap per file and day retention are enforced; control characters in messages are neutralised.
/// </summary>
public sealed class DailyFileLoggerProvider(string directory, long maxFileBytes = 50L * 1024 * 1024, int retainedDays = 14,
    TimeProvider? time = null, Action? revalidate = null) : ILoggerProvider
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly object _gate = new();
    private FileStream? _stream; private string? _day; private bool _capped, _disabled;

    /// <summary>Called once, with a fixed message (no configured values), when logging is switched off because the directory is no longer safe. Default: stderr.</summary>
    public Action<string> OnDisabled { get; set; } = reason => Console.Error.WriteLine(reason);

    private void Disable(string reason)
    {
        if (_disabled) return;
        _disabled = true;
        try { OnDisabled(reason); } catch (Exception) { /* the callback must not break logging callers */ }
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);
    public void Dispose() { lock (_gate) { _stream?.Dispose(); _stream = null; } }

    /// <summary>Control characters (CR, LF, tabs, C1, line/paragraph separators) become '_' so one event is one line.</summary>
    public static string Neutralise(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (var c in text) sb.Append(char.IsControl(c) || c is '\u2028' or '\u2029' ? '_' : c);
        return sb.ToString();
    }

    internal void Write(string line)
    {
        lock (_gate)
        {
            if (_disabled) return;
            try
            {
                var now = _time.GetUtcNow();
                var day = now.ToString("yyyyMMdd");
                if (_stream is null || _day != day)
                {
                    _stream?.Dispose(); _stream = null; _capped = false;
                    revalidate?.Invoke();
                    var file = Path.Combine(directory, $"hasm-{day}.log");
                    if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) { Disable("HASM log file is a link; logging disabled."); return; }
                    _stream = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read);
                    _day = day;
                    Prune(now);
                }
                if (_capped) return;
                var bytes = Encoding.UTF8.GetBytes(line + Environment.NewLine);
                if (_stream.Length + bytes.Length > maxFileBytes)
                {
                    _capped = true;
                    bytes = Encoding.UTF8.GetBytes($"{now:O} LogCapped: daily size limit reached, further events of this day are dropped{Environment.NewLine}");
                }
                _stream.Write(bytes); _stream.Flush();
            }
            catch (WindowsServiceConfigurationException) { Disable("HASM log directory is no longer protected; logging disabled."); }   // directory no longer protected: stop writing
            catch (IOException) { /* logging must never take the service down */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    private void Prune(DateTimeOffset now)
    {
        foreach (var f in Directory.EnumerateFiles(directory, "hasm-????????.log"))
        {
            var n = Path.GetFileNameWithoutExtension(f)[5..];
            if (DateTime.TryParseExact(n, "yyyyMMdd", null, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var d)
                && d < now.UtcDateTime.Date.AddDays(-retainedDays))
            {
                try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    private sealed class FileLogger(DailyFileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            // Phase 4.6 S2: every message goes through the central redactor (secrets, tokens, connection strings, log forging) before the file; a redactor failure yields a fixed marker, never the raw text.
            var line = $"{owner._time.GetUtcNow():O} {logLevel} {Neutralise(category)}: {Neutralise(Infrastructure.Diagnostics.LogRedactor.RedactText(formatter(state, exception)))}";
            if (exception is not null) line += $" | {Neutralise(exception.GetType().FullName)}";   // type only; messages may carry values
            owner.Write(line);
        }
    }
}
