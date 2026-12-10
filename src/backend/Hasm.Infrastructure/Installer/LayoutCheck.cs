using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hasm.Infrastructure.Installer;

/// <summary>Options of <c>Hasm.Admin layout-check</c> (all values are text; nothing is read from the OS except the optional JSON file).</summary>
public sealed record LayoutCheckOptions(string Root, string? ProgramRoot, string ServiceName, string? ServiceAccount, string? AclJsonFile, string? ServiceAccountSid = null);

/// <summary>
/// Phase 4.5 E4 slice S1: READ-ONLY layout and ACL compliance report. Validates the layout paths, and when an ACL snapshot file is given, evaluates it against <see cref="AclPolicy"/>. It makes no OS ACL call, writes nothing and
/// changes nothing; the snapshot is produced by whoever reads the real ACLs (a later slice). Exit codes: 0 compliant (or layout valid with no snapshot given), 1 refused or non-compliant.
/// </summary>
public static class LayoutCheck
{
    public const int Ok = 0, Refused = 1;
    private const long MaxJsonBytes = 1 << 20;

    public static int Run(LayoutCheckOptions options, Func<string, string?> environment, TextWriter output, TextWriter error)
    {
        // Program Files bases and the default program root come from the environment of the machine being checked; on a host without them the caller must pass --program-root.
        var bases = new List<string>();
        foreach (var name in new[] { "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432" })
            if (environment(name) is { Length: > 0 } v && !bases.Contains(v, StringComparer.OrdinalIgnoreCase)) bases.Add(v);
        var programRoot = options.ProgramRoot ?? (environment("ProgramFiles") is { Length: > 0 } pf ? pf.TrimEnd('\\') + @"\HASM" : null);

        AclInput? input = null;
        if (options.AclJsonFile is not null)
        {
            try { input = ReadInput(options.AclJsonFile); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { error.WriteLine("Refused: acl_file_unreadable. Nothing was changed."); return Refused; }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException or NotSupportedException) { error.WriteLine("Refused: acl_file_malformed. Nothing was changed."); return Refused; }
        }

        var resolution = InstallLayout.Resolve(new LayoutRequest(programRoot, options.Root, options.ServiceName, options.ServiceAccount, options.ServiceAccountSid, bases, input?.ReparsePoints));
        foreach (var w in resolution.Warnings) output.WriteLine($"Warning: {w.Code} ({w.Subject})");
        if (!resolution.Ok)
        {
            foreach (var p in resolution.Problems) output.WriteLine($"Problem: {p.Code} ({p.Subject})");
            output.WriteLine("Layout: refused. Nothing was changed.");
            return Refused;
        }
        var layout = resolution.Layout!;
        // The service SID is trusted only when derived from the service name (virtual account) or configured on the command line. The snapshot under evaluation can only restate it, never supply it.
        if (input?.ServiceAccountSid is not null && !string.Equals(input.ServiceAccountSid, layout.ServiceAccountSid, StringComparison.OrdinalIgnoreCase))
        {
            output.WriteLine("Problem: service_account_sid_mismatch (service_account)");
            output.WriteLine("Layout: refused. Nothing was changed.");
            return Refused;
        }
        output.WriteLine("Layout: valid");
        foreach (var area in InstallLayout.Areas) output.WriteLine($"Area {area.ToString().ToLowerInvariant()}: {layout.PathOf(area)}");
        output.WriteLine($"Service account: {layout.ServiceAccount}");
        output.WriteLine($"Service account SID: {layout.ServiceAccountSid ?? "(not configured: principals are matched by name only)"}");
        if (input is null)
        {
            output.WriteLine("ACLs: not checked (no --acl-json given). Nothing was changed.");
            return Ok;
        }
        var report = AclPolicy.EvaluateAll(layout, input.Areas, input.Ancestors);
        output.Write(report.Render());
        output.WriteLine("Nothing was changed.");
        return report.Compliant ? Ok : Refused;
    }

    // ---- snapshot file ----

    internal sealed record AclInput(string? ServiceAccountSid, IReadOnlyList<string> ReparsePoints, IReadOnlyDictionary<LayoutArea, DirectoryAcl> Areas, IReadOnlyDictionary<string, DirectoryAcl> Ancestors);

    private sealed class AclFileDto
    {
        [JsonPropertyName("serviceAccountSid")] public string? ServiceAccountSid { get; set; }
        [JsonPropertyName("reparsePoints")] public List<string>? ReparsePoints { get; set; }
        [JsonPropertyName("areas")] public Dictionary<string, DirDto>? Areas { get; set; }
        [JsonPropertyName("ancestors")] public Dictionary<string, DirDto>? Ancestors { get; set; }
    }
    private sealed class DirDto
    {
        [JsonPropertyName("owner")] public string? Owner { get; set; }
        [JsonPropertyName("inheritanceProtected")] public bool InheritanceProtected { get; set; }
        [JsonPropertyName("entries")] public List<EntryDto>? Entries { get; set; }
    }
    private sealed class EntryDto
    {
        [JsonPropertyName("principal")] public string? Principal { get; set; }
        [JsonPropertyName("type")] public string? Type { get; set; }
        [JsonPropertyName("rights")] public List<string>? Rights { get; set; }
        [JsonPropertyName("inheritance")] public List<string>? Inheritance { get; set; }
        [JsonPropertyName("inherited")] public bool Inherited { get; set; }
    }

    internal static AclInput ReadInput(string file)
    {
        var info = new FileInfo(file);
        if (info.Length > MaxJsonBytes) throw new InvalidDataException("too large");
        return Parse(File.ReadAllBytes(file));
    }

    internal static AclInput Parse(byte[] json)
    {
        var options = new JsonSerializerOptions { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 16, AllowDuplicateProperties = false };
        var dto = JsonSerializer.Deserialize<AclFileDto>(json, options) ?? throw new InvalidDataException("empty");
        var areas = new Dictionary<LayoutArea, DirectoryAcl>();
        foreach (var (name, d) in dto.Areas ?? [])
        {
            if (!Enum.TryParse<LayoutArea>(name, ignoreCase: true, out var area) || !Enum.IsDefined(area) || area == LayoutArea.Ancestor || areas.ContainsKey(area)) throw new InvalidDataException("area");
            areas[area] = ToAcl(d);
        }
        var ancestors = new Dictionary<string, DirectoryAcl>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, d) in dto.Ancestors ?? [])
        {
            var c = WindowsPathRules.Validate(path);
            if (!c.Ok || ancestors.ContainsKey(c.Normalized)) throw new InvalidDataException("ancestor");
            ancestors[c.Normalized] = ToAcl(d);
        }
        return new AclInput(dto.ServiceAccountSid, dto.ReparsePoints ?? [], areas, ancestors);
    }

    private static DirectoryAcl ToAcl(DirDto? d)
    {
        {
            var entries = new List<AclEntry>();
            foreach (var e in (d ?? throw new InvalidDataException("null")).Entries ?? [])
            {
                var type = e.Type?.ToLowerInvariant() switch { "allow" => AceType.Allow, "deny" => AceType.Deny, _ => throw new InvalidDataException("type") };
                var rights = AceRights.None;
                foreach (var r in e.Rights ?? throw new InvalidDataException("rights")) rights |= ParseFlag<AceRights>(r);
                var inh = AceInheritance.None;
                foreach (var r in e.Inheritance ?? throw new InvalidDataException("inheritance")) inh |= ParseFlag<AceInheritance>(r);
                entries.Add(new AclEntry(e.Principal ?? throw new InvalidDataException("principal"), type, rights, inh, e.Inherited));
            }
            return new DirectoryAcl(d.Owner, d.InheritanceProtected, entries);
        }
    }

    private static T ParseFlag<T>(string value) where T : struct, Enum
    {
        // Single names only ("read", "thisFolder"); numeric and comma-joined forms are rejected so a typo cannot silently become a different mask.
        if (value.Length == 0 || !char.IsAsciiLetter(value[0]) || !value.All(char.IsAsciiLetter)) throw new InvalidDataException("flag");
        if (!Enum.TryParse<T>(value, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed)) throw new InvalidDataException("flag");
        return parsed;
    }
}
