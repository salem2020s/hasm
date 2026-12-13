using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Identity;

namespace Hasm.Infrastructure.Approvals;

/// <summary>
/// The arguments of <c>Hasm.Admin approval-request-access</c> (audit 5.2 SA-01/SA-03, D-574), parsed without any database access so the command line is tested on its own. Logins are resolved to user ids by the tool;
/// the payload is then built by <see cref="AccessChangeApprovals"/>, the same function the consuming service uses.
/// <code>
/// approval-request-access role-create          &lt;company-id&gt; --executor &lt;login&gt; --name &lt;text&gt; --permissions &lt;code,code,...&gt; --operator &lt;administrator-login&gt;
/// approval-request-access role-permissions     &lt;company-id&gt; --executor &lt;login&gt; --role &lt;role-id&gt; --permissions &lt;code,code,...&gt; --operator &lt;administrator-login&gt;
/// approval-request-access membership           &lt;company-id&gt; --executor &lt;login&gt; --user &lt;login&gt; --operator &lt;administrator-login&gt;
/// approval-request-access role-assignment      &lt;company-id&gt; --executor &lt;login&gt; --user &lt;login&gt; --role &lt;role-id&gt; --scope company|branch|warehouse|costcenter [--scope-id &lt;id&gt;] --operator &lt;administrator-login&gt;
/// approval-request-access mfa-policy-downgrade &lt;company-id&gt; --executor &lt;login&gt; --policy off|roles|all --from-revision &lt;n&gt; [--roles &lt;id,id,...&gt;] --operator &lt;administrator-login&gt;
/// </code>
/// </summary>
public sealed record AccessApprovalRequestSpec(
    string Kind, Guid CompanyId, string ExecutorLogin, string OperatorLogin, string? Name, IReadOnlyList<string>? Permissions, Guid? RoleId, string? UserLogin, ScopeKind? Scope, Guid? ScopeId,
    CompanyMfaPolicyKind? Policy, long? FromRevision, IReadOnlyList<Guid>? Roles)
{
    public const string Command = "approval-request-access";

    private static readonly Dictionary<string, string[]> Allowed = new(StringComparer.Ordinal)
    {
        [AccessChangeApprovals.KindRoleCreate] = ["--executor", "--operator", "--name", "--permissions"],
        [AccessChangeApprovals.KindRolePermissions] = ["--executor", "--operator", "--role", "--permissions"],
        [AccessChangeApprovals.KindMembership] = ["--executor", "--operator", "--user"],
        [AccessChangeApprovals.KindRoleAssignment] = ["--executor", "--operator", "--user", "--role", "--scope", "--scope-id"],
        [AccessChangeApprovals.KindMfaPolicyDowngrade] = ["--executor", "--operator", "--policy", "--from-revision", "--roles"],
    };

    /// <summary>Parses the whole argument vector (args[0] is the command). Null for any malformed, unknown, repeated or missing option: the tool then prints the usage and changes nothing.</summary>
    public static AccessApprovalRequestSpec? TryParse(IReadOnlyList<string> args)
    {
        if (args.Count < 3 || args[0] != Command || !Allowed.TryGetValue(args[1], out var allowed)) return null;
        if (!Guid.TryParse(args[2], out var company) || company == Guid.Empty) return null;
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 3; i < args.Count; i += 2)
        {
            if (i + 1 >= args.Count || !allowed.Contains(args[i]) || string.IsNullOrWhiteSpace(args[i + 1]) || !options.TryAdd(args[i], args[i + 1])) return null;
        }
        if (!options.TryGetValue("--executor", out var executor) || !options.TryGetValue("--operator", out var op)) return null;
        string? Opt(string key) => options.TryGetValue(key, out var v) ? v : null;
        static Guid? Id(string? text) => Guid.TryParse(text, out var g) && g != Guid.Empty ? g : null;
        static IReadOnlyList<string>? Codes(string? text) => text is null ? null : [.. text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

        switch (args[1])
        {
            case AccessChangeApprovals.KindRoleCreate:
            {
                var name = Opt("--name")?.Trim();
                var permissions = Codes(Opt("--permissions"));
                if (string.IsNullOrEmpty(name) || name.Length > AccessService.MaxRoleNameLength || name.Any(char.IsControl) || ApprovalDescriber.HasHiddenFormatting(name) || permissions is null || permissions.Any(p => !PermissionCatalog.Default.TryGet(p, out _))) return null;
                return new(args[1], company, executor, op, name, permissions, null, null, null, null, null, null, null);
            }
            case AccessChangeApprovals.KindRolePermissions:
            {
                var permissions = Codes(Opt("--permissions"));
                if (Id(Opt("--role")) is not { } role || permissions is null || permissions.Any(p => !PermissionCatalog.Default.TryGet(p, out _))) return null;
                return new(args[1], company, executor, op, null, permissions, role, null, null, null, null, null, null);
            }
            case AccessChangeApprovals.KindMembership:
                return Opt("--user") is { } member ? new(args[1], company, executor, op, null, null, null, member, null, null, null, null, null) : null;
            case AccessChangeApprovals.KindRoleAssignment:
            {
                ScopeKind? scope = Opt("--scope")?.ToLowerInvariant() switch { "company" => ScopeKind.Company, "branch" => ScopeKind.Branch, "warehouse" => ScopeKind.Warehouse, "costcenter" => ScopeKind.CostCenter, _ => null };
                if (Opt("--user") is not { } user || Id(Opt("--role")) is not { } role || scope is null) return null;
                var scopeId = Opt("--scope-id") is { } sid ? Id(sid) ?? Guid.Empty : (Guid?)null;
                if (scopeId == Guid.Empty || (scope == ScopeKind.Company) != (scopeId is null)) return null;   // a company assignment has no scope id; every other scope has one
                return new(args[1], company, executor, op, null, null, role, user, scope, scopeId, null, null, null);
            }
            default:   // mfa-policy-downgrade
            {
                CompanyMfaPolicyKind? policy = Opt("--policy")?.ToLowerInvariant() switch { "off" => CompanyMfaPolicyKind.Off, "roles" => CompanyMfaPolicyKind.RequiredForRoles, "all" => CompanyMfaPolicyKind.RequiredForAll, _ => null };
                if (policy is null || !long.TryParse(Opt("--from-revision"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var from) || from < 1) return null;
                var roleTexts = Codes(Opt("--roles")) ?? [];
                var roles = roleTexts.Select(Id).ToList();
                if (roles.Any(r => r is null)) return null;
                if (policy == CompanyMfaPolicyKind.RequiredForRoles ? roles.Count is 0 or > MfaPolicyService.MaxRoles : roles.Count != 0) return null;
                return new(args[1], company, executor, op, null, null, null, null, null, null, policy, from, [.. roles.Select(r => r!.Value)]);
            }
        }
    }

    /// <summary>The payload of this request once the tool has resolved the logins (the target user id is ignored by the kinds that have none).</summary>
    public ApprovalPayload Payload(Guid executorId, Guid? targetUserId) => Kind switch
    {
        AccessChangeApprovals.KindRoleCreate => AccessChangeApprovals.RoleCreate(CompanyId, executorId, Name!, Permissions!),
        AccessChangeApprovals.KindRolePermissions => AccessChangeApprovals.RolePermissions(CompanyId, executorId, RoleId!.Value, Permissions!),
        AccessChangeApprovals.KindMembership => AccessChangeApprovals.Membership(CompanyId, executorId, targetUserId!.Value),
        AccessChangeApprovals.KindRoleAssignment => AccessChangeApprovals.RoleAssignment(CompanyId, executorId, RoleId!.Value, targetUserId!.Value, Scope!.Value, ScopeId),
        _ => AccessChangeApprovals.MfaPolicyDowngrade(CompanyId, executorId, FromRevision!.Value, Policy!.Value, Roles!),
    };
}
