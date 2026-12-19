using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Naming;

namespace Hasm.Infrastructure.Installer;

/// <summary>Operator-chosen, NON-SECRET inputs of the initial settings file (E4 sections 4 and 9, E6 external PostgreSQL). There is deliberately no password, no connection string and no key here.</summary>
public sealed record InstallSettingsRequest(
    IReadOnlyList<string> ServerHostNames, string BindHost, int HttpsPort, string? CertificateSubject, bool CertificateIsPfxFile,
    string DatabaseHost, int DatabasePort, string SystemDatabaseName, string SslMode, string? SslRootCertificate);

public sealed record InstallSettingsResult(byte[]? Bytes, string? Code)
{
    public bool Ok => Bytes is not null && Code is null;
}

/// <summary>
/// CLOUD-OPS-1 C22 (E4-SEC-1, E6): builds the content of the ONE initial settings file the installer may create (<c>config\hasm.settings.json</c>, <see cref="InstallerWritablePaths"/>) so that the installed service starts under the strict production guards:
/// <c>AllowedHosts</c> lists the exact server names plus <c>localhost</c> (never a wildcard), the Kestrel endpoint is HTTPS with an explicit port and a certificate-STORE binding, the database transport validates the server certificate
/// (<c>VerifyCA</c> or <c>VerifyFull</c>; the insecure-transport opt-out is never emitted), strict production mode is on and the log directory is the layout's. Fail closed with stable codes; pure (no I/O); the result is also checked by
/// <see cref="SettingsContentGuard"/>. A certificate in a PFX FILE needs a password, which is a secret: it is refused here until the key custody decision (E4 section 9 item 6, owner-reserved) exists. Nothing here creates or reads a secret.
/// </summary>
public static partial class InstallSettingsBuilder
{
    public const string LocalhostName = "localhost";

    [GeneratedRegex(@"^[a-z0-9](?:[a-z0-9\-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9\-]{0,61}[a-z0-9])?)*$", RegexOptions.CultureInvariant)]
    private static partial Regex HostNamePattern();

    [GeneratedRegex(@"^[A-Za-z0-9.\-+*]{1,253}$", RegexOptions.CultureInvariant)]
    private static partial Regex BindHostPattern();

    private static bool ValidHost(string h) =>
        h.Length is >= 1 and <= 253 && (HostNamePattern().IsMatch(h) || (System.Net.IPAddress.TryParse(h, out var ip) && !ip.Equals(System.Net.IPAddress.Any) && !ip.Equals(System.Net.IPAddress.IPv6Any)));

    public static InstallSettingsResult Build(InstallLayout layout, InstallSettingsRequest r)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(r);
        InstallSettingsResult Refuse(string code) => new(null, code);

        // AllowedHosts: exact names; no wildcard-only entry, no port, no scheme; localhost is added for the local health probe (E4-SEC-1)
        var hosts = new List<string>();
        foreach (var raw in r.ServerHostNames ?? [])
        {
            var h = (raw ?? "").Trim().ToLowerInvariant();
            if (h is "*" or "*." or "0.0.0.0" or "[::]" or "::" || !ValidHost(h)) return Refuse("server_host_invalid");
            if (!hosts.Contains(h, StringComparer.Ordinal)) hosts.Add(h);
        }
        if (hosts.Count == 0) return Refuse("server_host_required");
        if (hosts.Count > 32) return Refuse("server_host_invalid");
        if (!hosts.Contains(LocalhostName, StringComparer.Ordinal)) hosts.Add(LocalhostName);

        if (string.IsNullOrWhiteSpace(r.BindHost) || !BindHostPattern().IsMatch(r.BindHost)) return Refuse("bind_host_invalid");
        if (r.HttpsPort is < 1 or > 65535) return Refuse("https_port_invalid");

        if (r.CertificateIsPfxFile) return Refuse("certificate_pfx_needs_key_custody");        // a protected PFX needs a password: a secret, E5, owner-reserved
        if (string.IsNullOrWhiteSpace(r.CertificateSubject) || r.CertificateSubject.Length > 256 || r.CertificateSubject.Any(char.IsControl)) return Refuse("certificate_subject_required");

        if (!ValidHost(r.DatabaseHost?.Trim().ToLowerInvariant() ?? "") ) return Refuse("database_host_invalid");
        if (r.DatabasePort is < 1 or > 65535) return Refuse("database_port_invalid");
        if (!PhysicalIdentifier.IsValid(r.SystemDatabaseName, out _)) return Refuse("database_name_invalid");
        if (r.SslMode is not ("VerifyCA" or "VerifyFull")) return Refuse("tls_validation_required");     // never Require/Prefer/Disable, never the insecure opt-out
        if (r.SslRootCertificate is not null && (!WindowsPathRules.Validate(r.SslRootCertificate).Ok)) return Refuse("ssl_root_certificate_invalid");

        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteString("AllowedHosts", string.Join(';', hosts));
            w.WriteStartObject("Hasm");
            w.WriteStartObject("Hosting"); w.WriteBoolean("StrictProduction", true); w.WriteEndObject();
            w.WriteStartObject("Service"); w.WriteString("ServiceName", layout.ServiceName); w.WriteString("LogDirectory", layout.LogsDir); w.WriteEndObject();
            w.WriteStartObject("Database");
            w.WriteString("Host", r.DatabaseHost!.Trim().ToLowerInvariant()); w.WriteNumber("Port", r.DatabasePort); w.WriteString("SystemDatabaseName", r.SystemDatabaseName); w.WriteString("SslMode", r.SslMode);
            if (r.SslRootCertificate is not null) w.WriteString("SslRootCertificate", WindowsPathRules.Validate(r.SslRootCertificate).Normalized);
            w.WriteEndObject();
            w.WriteEndObject();
            w.WriteStartObject("Kestrel"); w.WriteStartObject("Endpoints"); w.WriteStartObject("Https");
            w.WriteString("Url", $"https://{r.BindHost}:{r.HttpsPort}");
            w.WriteStartObject("Certificate"); w.WriteString("Subject", r.CertificateSubject!.Trim()); w.WriteString("Store", "My"); w.WriteString("Location", "LocalMachine"); w.WriteEndObject();
            w.WriteEndObject(); w.WriteEndObject(); w.WriteEndObject();
            w.WriteEndObject();
        }
        var bytes = ms.ToArray();
        return SettingsContentGuard.Check(bytes) is { } code ? Refuse(code) : new(bytes, null);
    }
}

/// <summary>The file operations of the settings step; the OS slice implements them (create-NEW, delete). Tests fake them.</summary>
public interface IInstallConfigFiles
{
    bool Exists(string path);
    /// <summary>Creates the file with create-new semantics. Returns <see cref="InstallCreateOutcome.AlreadyExisted"/> (nothing written, nothing of this run) when anything exists there. Throws <see cref="InstallPartialCreateException"/> ONLY when this call created the file and then failed (partial write, disk full): the positive proof of ownership. Any other exception leaves ownership UNKNOWN.</summary>
    InstallCreateOutcome CreateNew(string path, byte[] bytes);
    byte[]? ReadAll(string path);
    void Delete(string path);
}

public enum InstallCreateOutcome { Created = 0, AlreadyExisted }

/// <summary>Thrown by <see cref="IInstallConfigFiles.CreateNew"/> when this call created the file and then failed: the only signal that allows a rollback removal.</summary>
public sealed class InstallPartialCreateException(string message) : IOException(message);

public sealed record InstallConfigResult(bool Ok, string Code, string? CreatedPath);

/// <summary>
/// CLOUD-OPS-1 C22: the settings step of a fresh install, in the contract's order: the external PostgreSQL preflight (E3) must have PASSED including a validated TLS transport; the content is built and guarded; the path must be the one the closed list allows
/// (<see cref="PreservationRules"/>, exclusive create); an existing file is never overwritten; the written bytes are read back and must equal what was built; ANY failure after the file was created removes exactly that file again (rollback of a failed
/// install may remove a listed path created by this run), so a failed run leaves no partial configuration and the next run starts clean. Applying it on Windows (real file system, ACL of config\) is NOT VERIFIED.
/// </summary>
public static class InstallConfigurator
{
    /// <summary>The E3 gate of the settings step as a code (null = open): the external PostgreSQL preflight passed AND the TLS check is a validated Pass (a Warn does not count). One definition, used by <see cref="Apply"/> and by callers that want to refuse before they change anything.</summary>
    public static string? GateCode(IReadOnlyList<PreflightCheck>? preflight)
    {
        if (preflight is null || !PostgresPreflight.Passed(preflight)) return "preflight_not_passed";
        var tls = preflight.FirstOrDefault(c => c.Id == "tls");
        return tls is null || tls.Status != PreflightStatus.Pass ? "preflight_tls_not_verified" : null;       // strict TLS: encrypted AND validated
    }

    public static InstallConfigResult Apply(InstallLayout layout, InstallSettingsRequest request, IReadOnlyList<PreflightCheck> preflight, IInstallConfigFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (GateCode(preflight) is { } gate) return new(false, gate, null);

        var built = InstallSettingsBuilder.Build(layout, request);
        if (!built.Ok) return new(false, built.Code!, null);

        var path = layout.ConfigDir + "\\" + InstallerWritablePaths.SettingsFileName;
        var decision = PreservationRules.Decide(layout, InstallOperation.FreshInstall, PathAction.Create, path, new PathFacts(IsDirectory: false, IsReparsePoint: false, CreatedByThisRun: false, IsEmptyDirectory: false, AncestorReparsePoint: false, ExclusiveCreate: true));
        if (!decision.Allowed) return new(false, "path_" + decision.Code, null);
        if (files.Exists(path)) return new(false, "settings_exists", null);          // never overwritten

        try
        {
            if (files.CreateNew(path, built.Bytes!) == InstallCreateOutcome.AlreadyExisted) return new(false, "settings_exists", null);      // lost a race: the file is someone else's and is never touched
        }
        catch (InstallPartialCreateException) { return Rollback(layout, files, path, "settings_write_failed"); }                               // positively ours
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // M1: ownership is UNKNOWN (a foreign file may have appeared between the check and the create): never delete; if something is there, name it
            bool there; try { there = files.Exists(path); } catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException) { there = true; }
            return there ? new(false, "settings_write_failed_rollback_failed", path) : new(false, "settings_write_failed", null);
        }

        try
        {
            var back = files.ReadAll(path);
            if (back is null || !back.AsSpan().SequenceEqual(built.Bytes) || SettingsContentGuard.Check(back) is not null) return Rollback(layout, files, path, "settings_verify_failed");
            return new(true, "settings_created", path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Rollback(layout, files, path, "settings_verify_failed"); }
    }

    internal static InstallConfigResult Rollback(InstallLayout layout, IInstallConfigFiles files, string path, string code)
    {
        var d = PreservationRules.Decide(layout, InstallOperation.FailedInstallRollback, PathAction.Remove, path, new PathFacts(IsDirectory: false, IsReparsePoint: false, CreatedByThisRun: true, IsEmptyDirectory: false, AncestorReparsePoint: false));
        if (d.Allowed)
        {
            try { files.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new(false, code + "_rollback_failed", path); }
        }
        else return new(false, code + "_rollback_failed", path);          // L2: a denied removal leaves the file: it is reported, never hidden
        return new(false, code, null);
    }
}
