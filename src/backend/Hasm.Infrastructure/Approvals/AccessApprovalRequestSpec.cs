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
/// approval-request-access mfa-coverage-removal &lt;company-id&gt; --executor &lt;login&gt; --assignment &lt;assignment-id&gt; --user &lt;login&gt; --role &lt;role-id&gt; --operator &lt;administrator-login&gt;      (D-596 M-3)
/// approval-request-access mfa-coverage-membership-removal &lt;company-id&gt; --executor &lt;login&gt; --user &lt;login&gt; --operator &lt;administrator-login&gt;      (D-596 M-3: revoking the membership of a covered user)
/// approval-request-access mfa-coverage-offline-removal &lt;company-id&gt; --user &lt;login&gt; --role &lt;role-id&gt; --operator &lt;administrator-login&gt;      (D-596 M-3, review 2 G-1: the OFFLINE revoke-*-approver command; NO --executor, the administrative tool executes with --approval)
/// approval-request-access user-reactivation    &lt;user-login&gt; --executor &lt;login&gt; --companies &lt;id,id,...&gt; --operator &lt;administrator-login&gt;      (D-596 M-2: the companies where the user holds a privileged grant; the third argument is the user, not a company)
/// </code>
/// </summary>
public sealed record AccessApprovalRequestSpec(
    string Kind, Guid CompanyId, string ExecutorLogin, string OperatorLogin, string? Name, IReadOnlyList<string>? Permissions, Guid? RoleId, string? UserLogin, ScopeKind? Scope, Guid? ScopeId,
    CompanyMfaPolicyKind? Policy, long? FromRevision, IReadOnlyList<Guid>? Roles, Guid? AssignmentId = null, IReadOnlyList<Guid>? Companies = null)
{
    public const string Command = "approval-request-access";

    private static readonly Dictionary<string, string[]> Allowed = new(StringComparer.Ordinal)
    {
        [AccessChangeApprovals.KindRoleCreate] = ["--executor", "--operator", "--name", "--permissions"],
        [AccessChangeApprovals.KindRolePermissions] = ["--executor", "--operator", "--role", "--permissions"],
        [AccessChangeApprovals.KindMembership] = ["--executor", "--operator", "--user"],
        [AccessChangeApprovals.KindRoleAssignment] = ["--executor", "--operator", "--user", "--role", "--scope", "--scope-id"],
        [AccessChangeApprovals.KindMfaPolicyDowngrade] = ["--executor", "--operator", "--policy", "--from-revision", "--roles"],
        [AccessChangeApprovals.KindMfaCoverageRemoval] = ["--executor", "--operator", "--assignment", "--user", "--role"],
        [AccessChangeApprovals.KindMfaCoverageMembershipRemoval] = ["--executor", "--operator", "--user"],
        [AccessChangeApprovals.KindUserReactivation] = ["--executor", "--operator", "--companies"],
        [AccessChangeApprovals.KindMfaCoverageOfflineRemoval] = ["--operator", "--user", "--role"],
    };

    /// <summary>Parses the whole argument vector (args[0] is the command). Null for any malformed, unknown, repeated or missing option: the tool then prints the usage and changes nothing.</summary>
    public static AccessApprovalRequestSpec? TryParse(IReadOnlyList<string> args)
    {
        if (args.Count < 3 || args[0] != Command || !Allowed.TryGetValue(args[1], out var allowed)) return null;
        var reactivation = args[1] == AccessChangeApprovals.KindUserReactivation;   // the third argument is the USER login of a reactivation (the request names a set of companies instead of one)
        Guid company = Guid.Empty;
        if (reactivation ? string.IsNullOrWhiteSpace(args[2]) : !Guid.TryParse(args[2], out company) || company == Guid.Empty) return null;
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 3; i < args.Count; i += 2)
        {
            if (i + 1 >= args.Count || !allowed.Contains(args[i]) || string.IsNullOrWhiteSpace(args[i + 1]) || !options.TryAdd(args[i], args[i + 1])) return null;
        }
        var offline = args[1] == AccessChangeApprovals.KindMfaCoverageOfflineRemoval;   // the administrative tool is the executor: no --executor (and one given is refused by the allowed list)
        var executor = "";
        if ((!offline && !options.TryGetValue("--executor", out executor)) || !options.TryGetValue("--operator", out var op)) return null;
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
            case AccessChangeApprovals.KindUserReactivation:
            {
                var companies = Codes(Opt("--companies"))?.Select(Id).ToList();
                if (companies is null || companies.Count is 0 or > 50 || companies.Any(c => c is null) || companies.Select(c => c!.Value).Distinct().Count() != companies.Count) return null;
                return new(args[1], Guid.Empty, executor, op, null, null, null, args[2], null, null, null, null, null, null, [.. companies.Select(c => c!.Value)]);
            }
            case AccessChangeApprovals.KindMfaCoverageOfflineRemoval:
            {
                if (Id(Opt("--role")) is not { } offlineRole || Opt("--user") is not { } offlineUser) return null;
                return new(args[1], company, executor!, op, null, null, offlineRole, offlineUser, null, null, null, null, null);
            }
            case AccessChangeApprovals.KindMfaCoverageMembershipRemoval:
                return Opt("--user") is { } removedUser ? new(args[1], company, executor, op, null, null, null, removedUser, null, null, null, null, null) : null;
            case AccessChangeApprovals.KindMfaCoverageRemoval:
            {
                if (Id(Opt("--assignment")) is not { } assignment || Id(Opt("--role")) is not { } coveredRole || Opt("--user") is not { } coveredUser) return null;
                return new(args[1], company, executor, op, null, null, coveredRole, coveredUser, null, null, null, null, null, assignment);
            }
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
        AccessChangeApprovals.KindMfaCoverageRemoval => AccessChangeApprovals.MfaCoverageRemoval(CompanyId, executorId, AssignmentId!.Value, targetUserId!.Value, RoleId!.Value),
        AccessChangeApprovals.KindMfaCoverageMembershipRemoval => AccessChangeApprovals.MfaCoverageMembershipRemoval(CompanyId, executorId, targetUserId!.Value),
        AccessChangeApprovals.KindMfaCoverageOfflineRemoval => AccessChangeApprovals.MfaCoverageOfflineRemoval(CompanyId, targetUserId!.Value, RoleId!.Value),
        AccessChangeApprovals.KindUserReactivation => AccessChangeApprovals.UserReactivation(executorId, targetUserId!.Value, Companies!),
        _ => AccessChangeApprovals.MfaPolicyDowngrade(CompanyId, executorId, FromRevision!.Value, Policy!.Value, Roles!),
    };
}
