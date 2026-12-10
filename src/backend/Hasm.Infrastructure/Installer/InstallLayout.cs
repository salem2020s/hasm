using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Installer;

/// <summary>The five areas of docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md section 4. Backups (Phase 4.3) are deliberately not an area here.</summary>
public enum LayoutArea { Program = 0, Config, Secrets, Data, Logs, DataRoot, Ancestor }

/// <summary>
/// Inputs of <see cref="InstallLayout.Resolve"/>. All values are plain data: the caller resolves %ProgramFiles% and %ProgramData% (this helper reads no environment). Defaults per the design:
/// <c>%ProgramFiles%\HASM</c> and <c>%ProgramData%\HASM</c>, service account <c>NT SERVICE\HASM</c>.
/// </summary>
public sealed record LayoutRequest(
    string? ProgramRoot,
    string? DataRoot,
    string ServiceName = "HASM",
    string? ServiceAccount = null,
    string? ServiceAccountSid = null,
    IReadOnlyList<string>? ProgramFilesBases = null,
    IReadOnlyCollection<string>? ReparsePointPaths = null)
{
    /// <summary>The documented defaults, built from the host's resolved %ProgramFiles% and %ProgramData% values.</summary>
    public static LayoutRequest FromDefaults(string programFiles, string programData, IReadOnlyList<string>? programFilesBases = null) =>
        new(programFiles.TrimEnd('\\') + @"\HASM", programData.TrimEnd('\\') + @"\HASM", ProgramFilesBases: programFilesBases ?? [programFiles]);
}

/// <summary>One refusal or warning. <see cref="Subject"/> names the input it concerns (program_root, data_root, service_name, service_account, layout, reparse_point).</summary>
public sealed record LayoutProblem(string Code, string Subject);

public sealed record LayoutResolution(InstallLayout? Layout, IReadOnlyList<LayoutProblem> Problems, IReadOnlyList<LayoutProblem> Warnings)
{
    public bool Ok => Layout is not null && Problems.Count == 0;
}

/// <summary>A validated installation layout. Only <see cref="InstallLayout.Resolve"/> creates one, so every instance satisfies the path and separation rules.</summary>
public sealed partial class InstallLayout
{
    public const string ConfigName = "config", SecretsName = "secrets", DataName = "data", LogsName = "logs";

    public string ProgramRoot { get; }
    public string DataRoot { get; }
    public string ServiceName { get; }
    public string ServiceAccount { get; }
    public string? ServiceAccountSid { get; }

    private InstallLayout(string programRoot, string dataRoot, string serviceName, string serviceAccount, string? sid)
    {
        ProgramRoot = programRoot; DataRoot = dataRoot; ServiceName = serviceName; ServiceAccount = serviceAccount; ServiceAccountSid = sid;
    }

    public string ConfigDir => DataRoot + "\\" + ConfigName;
    public string SecretsDir => DataRoot + "\\" + SecretsName;
    public string DataDir => DataRoot + "\\" + DataName;
    public string LogsDir => DataRoot + "\\" + LogsName;

    public string PathOf(LayoutArea area) => area switch
    {
        LayoutArea.Program => ProgramRoot,
        LayoutArea.Config => ConfigDir,
        LayoutArea.Secrets => SecretsDir,
        LayoutArea.Data => DataDir,
        LayoutArea.Logs => LogsDir,
        LayoutArea.DataRoot => DataRoot,
        _ => throw new ArgumentOutOfRangeException(nameof(area)),
    };

    /// <summary>Every ancestor of the data root below the drive root (E2 checks every ancestor of its log directory the same way).</summary>
    public IReadOnlyList<string> DataRootAncestors
    {
        get
        {
            var segs = DataRoot[3..].Split('\\');
            var list = new List<string>();
            for (var i = 1; i < segs.Length; i++) list.Add(DataRoot[..3] + string.Join('\\', segs.Take(i)));
            return list;
        }
    }

    /// <summary>
    /// The documented NT SERVICE virtual-account SID: S-1-5-80 followed by the five little-endian 32-bit words of SHA-1 over the UPPER-CASE service name in UTF-16LE.
    /// The trusted service SID is derived from the configured service name, never taken from the ACL snapshot under evaluation.
    /// </summary>
    public static string VirtualServiceSid(string serviceName)
    {
        var hash = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.Unicode.GetBytes(serviceName.ToUpperInvariant()));
        var sb = new System.Text.StringBuilder("S-1-5-80");
        for (var i = 0; i < 5; i++) sb.Append('-').Append(System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(hash.AsSpan(i * 4, 4)));
        return sb.ToString();
    }

    private const string SidInvalid = "service_account_sid_invalid", SidTooBroad = "service_account_too_broad", SidNotSpecific = "service_account_sid_not_specific";

    /// <summary>
    /// A configured SID for a NON-virtual service account must name one specific domain or machine account: S-1-5-21-a-b-c-RID with RID at least 1000 (so never Administrator -500, Domain Admins -512, Domain Users -513,
    /// Enterprise/Schema Admins, krbtgt, or any built-in or well-known SID). Returns a problem code or null.
    /// </summary>

    internal static string? ValidateConfiguredSid(string sid)
    {
        if (!AclPrincipals.IsSid(sid)) return SidInvalid;
        if (AclPrincipals.Classify(sid, "", null) != PrincipalClass.Unknown) return SidTooBroad;
        var parts = sid.Split('-');
        // S, 1, 5, 21, a, b, c, RID
        if (parts.Length != 8 || parts[2] != "5" || parts[3] != "21") return SidNotSpecific;
        if (!uint.TryParse(parts[7], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var rid) || rid < 1000) return SidNotSpecific;
        return null;
    }

    public static IReadOnlyList<LayoutArea> Areas { get; } = [LayoutArea.Program, LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data, LayoutArea.Logs];

    // Windows service names: no path separators, bounded length; kept to a conservative ASCII subset.
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_.-]{0,79}$", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceNameForm();

    private static readonly string[] ForbiddenExactNames = ["PROGRAM FILES", "PROGRAM FILES (X86)", "PROGRAMDATA", "USERS"];
    private static readonly string[] ForbiddenTreeNames = ["WINDOWS", "$RECYCLE.BIN", "SYSTEM VOLUME INFORMATION"];

    public static LayoutResolution Resolve(LayoutRequest request)
    {
        var problems = new List<LayoutProblem>();
        var warnings = new List<LayoutProblem>();

        var program = CheckRoot(request.ProgramRoot, "program_root", problems);
        var data = CheckRoot(request.DataRoot, "data_root", problems);

        var bases = new List<string>();
        foreach (var b in request.ProgramFilesBases ?? [])
        {
            var c = WindowsPathRules.Validate(b);
            if (c.Ok) bases.Add(c.Normalized); else problems.Add(new LayoutProblem("program_files_base_" + c.Code, "layout"));
        }

        if (program is not null && data is not null
            && (WindowsPathRules.IsSameOrUnderNormalized(program, data) || WindowsPathRules.IsSameOrUnderNormalized(data, program)))
            problems.Add(new LayoutProblem("roots_overlap", "layout"));
        // Keys, configuration, data and logs are never under Program Files (section 4); the well-known names are refused even when no base was supplied.
        if (data is not null && (data[3..].Split('\\')[0].Equals("Program Files", StringComparison.OrdinalIgnoreCase) || data[3..].Split('\\')[0].Equals("Program Files (x86)", StringComparison.OrdinalIgnoreCase)))
            problems.Add(new LayoutProblem("data_root_under_program_files", "data_root"));
        if (data is not null && bases.Any(b => WindowsPathRules.IsSameOrUnderNormalized(b, data)))
            problems.Add(new LayoutProblem("data_root_under_program_files", "data_root"));
        foreach (var (root, subject) in new[] { (program, "program_root"), (data, "data_root") })
        {
            if (root is null) continue;
            if (bases.Any(b => WindowsPathRules.IsSame(b, root))) problems.Add(new LayoutProblem("shared_system_root", subject));
            var segs = root[3..].Split('\\');
            if (segs.Length == 1 && ForbiddenExactNames.Contains(segs[0].ToUpperInvariant(), StringComparer.Ordinal)) problems.Add(new LayoutProblem("shared_system_root", subject));
            if (ForbiddenTreeNames.Contains(segs[0].ToUpperInvariant(), StringComparer.Ordinal)) problems.Add(new LayoutProblem("system_directory_root", subject));
            if (segs.Length >= 2 && segs[0].Equals("Users", StringComparison.OrdinalIgnoreCase))
            {
                // A profile directory's owner normally holds delete-child on its ancestor and the design is silent: refused until the owner decides (owner question 5).
                problems.Add(new LayoutProblem(segs[1].Equals("Public", StringComparison.OrdinalIgnoreCase) ? "world_writable_root" : "user_profile_root", subject));
            }
        }

        var serviceName = request.ServiceName ?? "";
        if (!ServiceNameForm().IsMatch(serviceName)) problems.Add(new LayoutProblem("service_name_invalid", "service_name"));
        var account = string.IsNullOrWhiteSpace(request.ServiceAccount) ? @"NT SERVICE\" + serviceName : request.ServiceAccount.Trim();
        if (!ValidServiceAccount(account, serviceName, out var accountCode)) problems.Add(new LayoutProblem(accountCode, "service_account"));
        var configuredSid = string.IsNullOrWhiteSpace(request.ServiceAccountSid) ? null : request.ServiceAccountSid.Trim();
        string? sid = null;
        var isVirtual = account.StartsWith(@"NT SERVICE\", StringComparison.OrdinalIgnoreCase);
        if (isVirtual)
        {
            // The trusted SID is derived from the name; a configured SID may only restate it.
            if (ServiceNameForm().IsMatch(serviceName))
            {
                sid = VirtualServiceSid(serviceName);
                if (configuredSid is not null && !string.Equals(configuredSid, sid, StringComparison.OrdinalIgnoreCase)) problems.Add(new LayoutProblem("service_account_sid_mismatch", "service_account"));
            }
        }
        else if (configuredSid is not null)
        {
            var sidCode = ValidateConfiguredSid(configuredSid);
            if (sidCode is not null) problems.Add(new LayoutProblem(sidCode, "service_account")); else sid = configuredSid;
        }

        // OS probe facts (supplied as data): a reparse point on any ancestor, on a root, or inside the layout refuses.
        if (request.ReparsePointPaths is not null && program is not null && data is not null)
        {
            foreach (var rp in request.ReparsePointPaths)
            {
                var c = WindowsPathRules.Validate(rp);
                if (!c.Ok) { problems.Add(new LayoutProblem("reparse_point_path_" + c.Code, "reparse_point")); continue; }
                foreach (var root in new[] { program, data })
                {
                    if (WindowsPathRules.IsSameOrUnderNormalized(c.Normalized, root)) problems.Add(new LayoutProblem("reparse_point_ancestor", "reparse_point"));
                    else if (WindowsPathRules.IsSameOrUnderNormalized(root, c.Normalized)) problems.Add(new LayoutProblem("reparse_point_inside", "reparse_point"));
                }
            }
        }

        var distinct = Distinct(problems);
        if (distinct.Count > 0 || program is null || data is null) return new LayoutResolution(null, distinct, Distinct(warnings));
        return new LayoutResolution(new InstallLayout(program, data, serviceName, account, sid), distinct, Distinct(warnings));
    }

    // Names that are administrative by definition; the service is "not an Administrator" (section 4). Membership of other groups needs a real SID lookup (later slice).
    private static readonly HashSet<string> PrivilegedAccountNames = new(StringComparer.OrdinalIgnoreCase)
    { "Administrator", "Administrators", "Domain Admins", "Enterprise Admins", "Schema Admins", "Account Operators", "Backup Operators", "Server Operators", "Print Operators", "krbtgt", "Guest", "DefaultAccount" };

    private static string? CheckRoot(string? path, string subject, List<LayoutProblem> problems)
    {
        var c = WindowsPathRules.Validate(path);
        if (!c.Ok) { problems.Add(new LayoutProblem(c.Code, subject)); return null; }
        return c.Normalized;
    }

    private static List<LayoutProblem> Distinct(List<LayoutProblem> list) =>
        [.. list.DistinctBy(p => (p.Code, p.Subject)).OrderBy(p => p.Subject, StringComparer.Ordinal).ThenBy(p => p.Code, StringComparer.Ordinal)];

    private static bool ValidServiceAccount(string account, string serviceName, out string code)
    {
        code = "";
        if (account.Length is 0 or > 104 || account.Any(char.IsControl)) { code = "service_account_invalid"; return false; }
        // A service identity is never a shared or administrative principal; those names are reserved for the ACL allow-list.
        if (AclPrincipals.Classify(account, "", null) != PrincipalClass.Unknown) { code = "service_account_too_broad"; return false; }
        var parts = account.Split('\\');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0 || account.IndexOfAny(['/', ':', '*', '?', '"', '<', '>', '|', '[', ']', ';', ',', '=', '+', '@']) >= 0)
        { code = "service_account_invalid"; return false; }
        if (PrivilegedAccountNames.Contains(parts[1])) { code = "service_account_privileged"; return false; }
        if (parts[0].Equals("NT AUTHORITY", StringComparison.OrdinalIgnoreCase) || parts[0].Equals("BUILTIN", StringComparison.OrdinalIgnoreCase)) { code = "service_account_too_broad"; return false; }
        // The virtual account namespace is tied to the service name; a mismatch would silently name another service's identity.
        if (parts[0].Equals("NT SERVICE", StringComparison.OrdinalIgnoreCase) && !parts[1].Equals(serviceName, StringComparison.OrdinalIgnoreCase)) { code = "service_account_name_mismatch"; return false; }
        return true;
    }
}
