using System.Text;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Installer;

/// <summary>Principal groups the allow-list reasons about. Everything not positively recognised is <see cref="Unknown"/>, which no area allows.</summary>
public enum PrincipalClass { Unknown = 0, System, Administrators, TrustedInstaller, ServiceAccount, Users, AuthenticatedUsers, Everyone, OtherBroad, CreatorOwner }

/// <summary>Maps a principal name or SID to a <see cref="PrincipalClass"/>. Pure; no account lookup.</summary>
public static partial class AclPrincipals
{
    [GeneratedRegex(@"^S-1-\d+(-\d+){1,15}$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex SidForm();

    public static bool IsSid(string value) => SidForm().IsMatch(value.Trim());

    private static readonly Dictionary<string, PrincipalClass> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["S-1-5-18"] = PrincipalClass.System, ["SYSTEM"] = PrincipalClass.System, ["NT AUTHORITY\\SYSTEM"] = PrincipalClass.System, ["LOCALSYSTEM"] = PrincipalClass.System,
        ["S-1-5-32-544"] = PrincipalClass.Administrators, ["ADMINISTRATORS"] = PrincipalClass.Administrators, ["BUILTIN\\ADMINISTRATORS"] = PrincipalClass.Administrators,
        ["S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"] = PrincipalClass.TrustedInstaller,
        ["TRUSTEDINSTALLER"] = PrincipalClass.TrustedInstaller, ["NT SERVICE\\TRUSTEDINSTALLER"] = PrincipalClass.TrustedInstaller,
        ["S-1-5-32-545"] = PrincipalClass.Users, ["USERS"] = PrincipalClass.Users, ["BUILTIN\\USERS"] = PrincipalClass.Users,
        ["S-1-5-11"] = PrincipalClass.AuthenticatedUsers, ["AUTHENTICATED USERS"] = PrincipalClass.AuthenticatedUsers, ["NT AUTHORITY\\AUTHENTICATED USERS"] = PrincipalClass.AuthenticatedUsers,
        ["S-1-1-0"] = PrincipalClass.Everyone, ["EVERYONE"] = PrincipalClass.Everyone,
        ["S-1-3-0"] = PrincipalClass.CreatorOwner, ["CREATOR OWNER"] = PrincipalClass.CreatorOwner,
        ["S-1-5-32-546"] = PrincipalClass.OtherBroad, ["GUESTS"] = PrincipalClass.OtherBroad, ["BUILTIN\\GUESTS"] = PrincipalClass.OtherBroad,
        ["S-1-5-32-547"] = PrincipalClass.OtherBroad, ["POWER USERS"] = PrincipalClass.OtherBroad, ["BUILTIN\\POWER USERS"] = PrincipalClass.OtherBroad,
        ["S-1-5-7"] = PrincipalClass.OtherBroad, ["NT AUTHORITY\\ANONYMOUS LOGON"] = PrincipalClass.OtherBroad, ["ANONYMOUS LOGON"] = PrincipalClass.OtherBroad,
        ["S-1-5-4"] = PrincipalClass.OtherBroad, ["NT AUTHORITY\\INTERACTIVE"] = PrincipalClass.OtherBroad, ["INTERACTIVE"] = PrincipalClass.OtherBroad,
        ["S-1-5-2"] = PrincipalClass.OtherBroad, ["NT AUTHORITY\\NETWORK"] = PrincipalClass.OtherBroad, ["NETWORK"] = PrincipalClass.OtherBroad,
        ["S-1-5-3"] = PrincipalClass.OtherBroad, ["NT AUTHORITY\\BATCH"] = PrincipalClass.OtherBroad,
        ["S-1-2-0"] = PrincipalClass.OtherBroad, ["LOCAL"] = PrincipalClass.OtherBroad,
        ["S-1-15-2-1"] = PrincipalClass.OtherBroad, ["ALL APPLICATION PACKAGES"] = PrincipalClass.OtherBroad, ["APPLICATION PACKAGE AUTHORITY\\ALL APPLICATION PACKAGES"] = PrincipalClass.OtherBroad,
        ["S-1-15-2-2"] = PrincipalClass.OtherBroad, ["ALL RESTRICTED APP PACKAGES"] = PrincipalClass.OtherBroad, ["APPLICATION PACKAGE AUTHORITY\\ALL RESTRICTED APP PACKAGES"] = PrincipalClass.OtherBroad,
    };

    /// <summary>
    /// Classifies a principal. The configured service account (name, or SID when supplied) is matched first. Domain-wide groups (name ends with a backslash and Domain Users, Domain Computers or Domain Guests) count as broad.
    /// </summary>
    public static PrincipalClass Classify(string? principal, string serviceAccount, string? serviceAccountSid)
    {
        if (string.IsNullOrWhiteSpace(principal)) return PrincipalClass.Unknown;
        var p = principal.Trim();
        if (serviceAccount.Length > 0 && string.Equals(p, serviceAccount, StringComparison.OrdinalIgnoreCase)) return PrincipalClass.ServiceAccount;
        if (serviceAccountSid is not null && string.Equals(p, serviceAccountSid, StringComparison.OrdinalIgnoreCase)) return PrincipalClass.ServiceAccount;
        if (Known.TryGetValue(p, out var c)) return c;
        var slash = p.LastIndexOf('\\');
        if (slash >= 0)
        {
            var tail = p[(slash + 1)..];
            if (tail.Equals("Domain Users", StringComparison.OrdinalIgnoreCase) || tail.Equals("Domain Computers", StringComparison.OrdinalIgnoreCase) || tail.Equals("Domain Guests", StringComparison.OrdinalIgnoreCase))
                return PrincipalClass.OtherBroad;
        }
        return PrincipalClass.Unknown;
    }
}

public enum AceType { Allow = 0, Deny }

/// <summary>Simplified access-right bits. CreateChild (Q9) = the non-destructive directory writes: add file, add subdirectory, write extended attributes, write attributes; it never covers delete-child, delete, WRITE_DAC, WRITE_OWNER or generic write/all (those map to Delete, ChangePermissions, TakeOwnership, Write). The caller maps the OS access mask: Read = list/read data, attributes, read permissions; Write = write data of existing files, generic write and everything else that modifies content (delete-child and delete are Delete); ChangePermissions = WRITE_DAC; TakeOwnership = WRITE_OWNER.</summary>
[Flags]
public enum AceRights { None = 0, Read = 1, Execute = 2, Write = 4, Delete = 8, ChangePermissions = 16, TakeOwnership = 32, CreateChild = 64 }

/// <summary>Where an ACE applies. <c>All</c> = this folder, subfolders and files; an inherit-only ACE omits <see cref="ThisFolder"/>.</summary>
[Flags]
public enum AceInheritance { None = 0, ThisFolder = 1, Subfolders = 2, Files = 4, All = 7 }

public enum AclLevel { None = 0, Read = 1, Modify = 2, Full = 3 }

public sealed record AclEntry(string Principal, AceType Type, AceRights Rights, AceInheritance Inheritance, bool Inherited = false)
{
    /// <summary>Full when the ACE can change the ACL or the owner; Modify when it can write or delete; Read for read/execute only.</summary>
    public AclLevel Level =>
        (Rights & (AceRights.ChangePermissions | AceRights.TakeOwnership)) != 0 ? AclLevel.Full
        : (Rights & (AceRights.Write | AceRights.Delete)) != 0 ? AclLevel.Modify
        : (Rights & (AceRights.Read | AceRights.Execute)) != 0 ? AclLevel.Read
        : AclLevel.None;
}

/// <summary>The DACL snapshot of one directory, as plain data (no OS call). <see cref="Owner"/> null means unknown and fails closed.</summary>
public sealed record DirectoryAcl(string? Owner, bool InheritanceProtected, IReadOnlyList<AclEntry> Entries);

/// <summary><see cref="Subject"/> is the directory path for ancestor findings (several ancestors can exist); empty otherwise.</summary>
public sealed record AclFinding(LayoutArea Area, string Code, string Principal, string Subject = "");

public sealed record AclReport(bool Compliant, IReadOnlyList<AclFinding> Findings)
{
    /// <summary>Deterministic text: one line per finding, ordered; no timestamp, no host data.</summary>
    public string Render()
    {
        var sb = new StringBuilder();
        foreach (var f in Findings) sb.Append("Finding: area=").Append(f.Area.ToString().ToLowerInvariant()).Append(" code=").Append(f.Code).Append(" principal=").Append(f.Principal.Length == 0 ? "-" : f.Principal).Append(f.Subject.Length == 0 ? "" : " path=" + f.Subject).Append('\n');
        sb.Append(Compliant ? "ACL result: compliant\n" : "ACL result: NOT compliant\n");
        return sb.ToString();
    }
}

/// <summary>One allow-list row: <paramref name="Min"/> must be granted (propagating to this folder, subfolders and files), nothing above <paramref name="Max"/> may be granted.</summary>
public sealed record PrincipalRule(PrincipalClass Who, AclLevel Min, AclLevel Max);

/// <summary>
/// The least-privilege allow-list of docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md section 4, as data. A principal that is not listed for an area has no access there.
/// Derived (not stated verbatim in the design) and recorded as owner questions in the design document: minimum levels for SYSTEM and Administrators on Program; service account maximum on Secrets and Data;
/// the owner rule outside Logs; refusal of CREATOR OWNER and the app-package groups inherited from Program Files.
/// </summary>
public static class AclPolicy
{
    private static readonly PrincipalRule[] Program =
    [
        new(PrincipalClass.System, AclLevel.Modify, AclLevel.Full),
        new(PrincipalClass.Administrators, AclLevel.Modify, AclLevel.Full),
        new(PrincipalClass.TrustedInstaller, AclLevel.None, AclLevel.Full),
        new(PrincipalClass.ServiceAccount, AclLevel.Read, AclLevel.Read),
        new(PrincipalClass.Users, AclLevel.None, AclLevel.Read),
    ];
    private static readonly PrincipalRule[] Config =
    [
        new(PrincipalClass.System, AclLevel.Full, AclLevel.Full),
        new(PrincipalClass.Administrators, AclLevel.Full, AclLevel.Full),
        new(PrincipalClass.ServiceAccount, AclLevel.Read, AclLevel.Read),
    ];
    private static readonly PrincipalRule[] Secrets =
    [
        new(PrincipalClass.System, AclLevel.Full, AclLevel.Full),
        new(PrincipalClass.Administrators, AclLevel.Full, AclLevel.Full),
        new(PrincipalClass.ServiceAccount, AclLevel.Read, AclLevel.Modify),
    ];
    private static readonly PrincipalRule[] Data =
    [
        new(PrincipalClass.System, AclLevel.Full, AclLevel.Full),
        new(PrincipalClass.Administrators, AclLevel.Full, AclLevel.Full),
        new(PrincipalClass.ServiceAccount, AclLevel.Modify, AclLevel.Modify),
    ];
    private static readonly PrincipalRule[] Logs =
    [
        new(PrincipalClass.System, AclLevel.Full, AclLevel.Full),
        new(PrincipalClass.Administrators, AclLevel.Full, AclLevel.Full),
        new(PrincipalClass.TrustedInstaller, AclLevel.None, AclLevel.Full),
        new(PrincipalClass.ServiceAccount, AclLevel.Modify, AclLevel.Modify),
    ];

    // The data root (parent of config, secrets, data, logs): whoever can delete or rename a child here can swap a protected directory. The design says "the same allow-list check as E2" (every ancestor);
    // exact rights are not stated, so the same allow-list principle is applied (PENDING owner question 9).
    private static readonly PrincipalRule[] DataRoot =
    [
        new(PrincipalClass.System, AclLevel.Full, AclLevel.Full),
        new(PrincipalClass.Administrators, AclLevel.Full, AclLevel.Full),
        new(PrincipalClass.ServiceAccount, AclLevel.None, AclLevel.Read),
        new(PrincipalClass.Users, AclLevel.None, AclLevel.Read),
        new(PrincipalClass.AuthenticatedUsers, AclLevel.None, AclLevel.Read),
    ];
    // Ancestors of the data root (for example %ProgramData%): the E2 rule, only SYSTEM, Administrators, TrustedInstaller and the service account may write; ordinary users at most read. Only ACEs that apply to the folder itself count.
    private static readonly PrincipalRule[] Ancestor =
    [
        new(PrincipalClass.System, AclLevel.None, AclLevel.Full),
        new(PrincipalClass.Administrators, AclLevel.None, AclLevel.Full),
        new(PrincipalClass.TrustedInstaller, AclLevel.None, AclLevel.Full),
        new(PrincipalClass.ServiceAccount, AclLevel.None, AclLevel.Read),
        new(PrincipalClass.Users, AclLevel.None, AclLevel.Read),
        new(PrincipalClass.AuthenticatedUsers, AclLevel.None, AclLevel.Read),
    ];

    public static IReadOnlyList<PrincipalRule> RulesFor(LayoutArea area) => area switch
    {
        LayoutArea.Program => Program,
        LayoutArea.Config => Config,
        LayoutArea.Secrets => Secrets,
        LayoutArea.Data => Data,
        LayoutArea.Logs => Logs,
        LayoutArea.DataRoot => DataRoot,
        LayoutArea.Ancestor => Ancestor,
        _ => throw new ArgumentOutOfRangeException(nameof(area)),
    };

    /// <summary>Owners that may hold WRITE_DAC implicitly. The design states the owner rule for Logs (SYSTEM or Administrators); applied to every area because an owner can rewrite the ACL (derived, owner question).</summary>
    public static bool OwnerAllowed(LayoutArea area, PrincipalClass owner) =>
        owner is PrincipalClass.System or PrincipalClass.Administrators || ((area == LayoutArea.Program || area == LayoutArea.Ancestor) && owner == PrincipalClass.TrustedInstaller);

    private static bool IsBroad(PrincipalClass c) => c is PrincipalClass.Users or PrincipalClass.AuthenticatedUsers or PrincipalClass.Everyone or PrincipalClass.OtherBroad;

    /// <summary>A minimum is met only by real bits: Read needs the Read bit (Execute alone is traverse only), Modify needs Read and Write (Delete alone is not enough), Full needs every bit including WRITE_DAC and WRITE_OWNER.</summary>
    private static bool Meets(AceRights rights, AclLevel min) => min switch
    {
        AclLevel.None => true,
        AclLevel.Read => (rights & AceRights.Read) != 0,
        AclLevel.Modify => (rights & AceRights.Read) != 0 && (rights & AceRights.Write) != 0,
        _ => (rights & (AceRights.Read | AceRights.Write | AceRights.Delete | AceRights.ChangePermissions | AceRights.TakeOwnership)) == (AceRights.Read | AceRights.Write | AceRights.Delete | AceRights.ChangePermissions | AceRights.TakeOwnership),
    };

    public static AclReport Evaluate(LayoutArea area, DirectoryAcl acl, InstallLayout layout, string subject = "")
    {
        var found = new List<AclFinding>();
        var findings = new FindingSink(found, subject);
        var rules = RulesFor(area);
        string Label(string? p) => string.IsNullOrWhiteSpace(p) ? "-" : p.Trim();
        PrincipalClass Cls(string? p) => AclPrincipals.Classify(p, layout.ServiceAccount, layout.ServiceAccountSid);

        // Program inherits from Program Files by default; every other area must have inheritance broken (design: create, break inheritance, set ACLs).
        // Q4: the program tree breaks inheritance too, so nothing (CREATOR OWNER, ALL APPLICATION PACKAGES) flows in from Program Files.
        if (area != LayoutArea.Ancestor && !acl.InheritanceProtected) findings.Add(new AclFinding(area, "inheritance_not_protected", ""));

        var ownerClass = Cls(acl.Owner);
        if (acl.Owner is null || !OwnerAllowed(area, ownerClass)) findings.Add(new AclFinding(area, acl.Owner is null ? "owner_unknown" : "owner_not_trusted", Label(acl.Owner)));

        var fullyPropagating = new Dictionary<PrincipalClass, AceRights>();
        foreach (var ace in acl.Entries)
        {
            var cls = Cls(ace.Principal);
            // An ACE that does not apply to the ancestor itself only describes its children (the data root breaks inheritance): it grants nothing on the ancestor.
            if (area == LayoutArea.Ancestor && ace.Inheritance != AceInheritance.None && (ace.Inheritance & AceInheritance.ThisFolder) == 0) continue; // an empty or absent list means this folder only (fail closed)
            // A data root CREATOR OWNER ACE that is inherit-only (stock %ProgramData% style) never applies to the folder itself.
            if (area == LayoutArea.DataRoot && cls == PrincipalClass.CreatorOwner && ace.Inheritance != AceInheritance.None && (ace.Inheritance & AceInheritance.ThisFolder) == 0) continue;
            if (ace.Type == AceType.Deny)
            {
                // A deny can only narrow access, so it never makes an area less safe; a deny on a principal the area needs would break the service or the administrators.
                if (cls is PrincipalClass.System or PrincipalClass.Administrators or PrincipalClass.ServiceAccount && ace.Level != AclLevel.None)
                    findings.Add(new AclFinding(area, "required_principal_denied", Label(ace.Principal)));
                continue;
            }
            var createChild = (ace.Rights & AceRights.CreateChild) != 0;
            if (ace.Level == AclLevel.None && !createChild) continue;
            var rule = rules.FirstOrDefault(r => r.Who == cls);
            // Q9 (E2 parity, IsProtectedAncestor): on an ancestor, ANY principal may hold read and plain create rights, because they cannot remove or replace an existing child; nothing stronger is accepted.
            if (area == LayoutArea.Ancestor && ace.Level <= AclLevel.Read && (rule is null || rule.Max >= AclLevel.Read)) continue;
            if (rule is null)
            {
                findings.Add(new AclFinding(area, IsBroad(cls) ? "broad_principal_not_allowed" : "principal_not_allowed", Label(ace.Principal)));
                continue;
            }
            if (ace.Level > rule.Max || (createChild && ace.Level < AclLevel.Modify && rule.Max < AclLevel.Modify)) findings.Add(new AclFinding(area, "rights_exceed_allowed", Label(ace.Principal)));
            if ((ace.Inheritance & AceInheritance.All) == AceInheritance.All)
                fullyPropagating[cls] = fullyPropagating.GetValueOrDefault(cls) | ace.Rights;
        }

        foreach (var rule in rules.Where(r => r.Min > AclLevel.None))
        {
            fullyPropagating.TryGetValue(rule.Who, out var rights);
            if (!Meets(rights, rule.Min))
            {
                var anyRights = acl.Entries.Where(e => e.Type == AceType.Allow && Cls(e.Principal) == rule.Who).Aggregate(AceRights.None, (acc, e) => acc | e.Rights);
                var anyGrant = Meets(anyRights, rule.Min);
                findings.Add(new AclFinding(area, anyGrant ? "required_grant_not_inherited" : "required_grant_missing", PrincipalLabel(rule.Who, layout)));
            }
        }

        var ordered = found.Distinct()
            .OrderBy(f => f.Area).ThenBy(f => f.Code, StringComparer.Ordinal).ThenBy(f => f.Principal, StringComparer.Ordinal).ThenBy(f => f.Subject, StringComparer.Ordinal).ToList();
        return new AclReport(ordered.Count == 0, ordered);
    }

    /// <summary>Areas whose snapshot is required: the five areas, the data root and every ancestor of the data root.</summary>
    public static IReadOnlyList<LayoutArea> RequiredAreas { get; } = [.. InstallLayout.Areas, LayoutArea.DataRoot];

    public static AclReport EvaluateAll(InstallLayout layout, IReadOnlyDictionary<LayoutArea, DirectoryAcl> acls, IReadOnlyDictionary<string, DirectoryAcl>? ancestors = null)
    {
        var findings = new List<AclFinding>();
        foreach (var area in RequiredAreas)
        {
            // An area without a snapshot is unverified: that is a finding, never a pass.
            if (!acls.TryGetValue(area, out var acl)) findings.Add(new AclFinding(area, "acl_snapshot_missing", ""));
            else findings.AddRange(Evaluate(area, acl, layout).Findings);
        }
        var byPath = new Dictionary<string, DirectoryAcl>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in ancestors ?? new Dictionary<string, DirectoryAcl>()) byPath[k] = v;
        foreach (var path in layout.DataRootAncestors)
        {
            if (!byPath.TryGetValue(path, out var acl)) findings.Add(new AclFinding(LayoutArea.Ancestor, "acl_snapshot_missing", "", path));
            else findings.AddRange(Evaluate(LayoutArea.Ancestor, acl, layout, path).Findings);
        }
        return new AclReport(findings.Count == 0, findings);
    }

    private sealed class FindingSink(List<AclFinding> list, string subject)
    {
        public void Add(AclFinding f) => list.Add(subject.Length == 0 ? f : f with { Subject = subject });
    }

    private static string PrincipalLabel(PrincipalClass c, InstallLayout layout) => c switch
    {
        PrincipalClass.System => "SYSTEM",
        PrincipalClass.Administrators => "Administrators",
        PrincipalClass.ServiceAccount => layout.ServiceAccount,
        PrincipalClass.TrustedInstaller => "TrustedInstaller",
        _ => c.ToString(),
    };
}
