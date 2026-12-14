using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Identity;

namespace Hasm.Infrastructure.Approvals;

/// <summary>
/// Audit 5.2 SA-01 and SA-03 (owner option A, D-574): the canonical payloads of the privileged access-control changes that the API performs only by consuming an Approved request of the independent-approval framework,
/// and the ONE reviewed rule that decides when a change is privileged. The administrative tool (<c>approval-request-access</c>) and the consuming service build the payload from the SAME function, so the hash the
/// approver approved is exactly the hash the service rebuilds from its own arguments (a change of any bound value is <c>payload_mismatch</c>).
///
/// Every payload names the EXECUTOR (the signed-in user who will perform the change through the API): an approval cannot be consumed by anybody else, and the claim refuses an executor who is the approver or the target.
/// The persisted operation is <see cref="ApprovalOperation.RoleGrantSensitive"/> for all of them (the database CHECK allows only the eight allocated codes; a dedicated code needs a system migration, recorded in
/// docs/security/SA-01-03-APPROVED-ACCESS-CHANGES.md); the <c>kind</c> member of the payload distinguishes them and is part of the hash.
///
/// Permission sets are bound by the SHA-256 of the sorted set (<c>set</c>) and, for the human reviewer, the privileged members are ALWAYS listed in full (<c>privileged</c>); a set whose list does not fit the 4000-byte payload is refused (ArgumentException)
/// rather than shown without the list (review H-1).
/// </summary>
public static class AccessChangeApprovals
{
    public const string KindRoleCreate = "role-create", KindRolePermissions = "role-permissions", KindMembership = "membership", KindRoleAssignment = "role-assignment", KindMfaPolicyDowngrade = "mfa-policy-downgrade",
        KindUserReactivation = "user-reactivation", KindMfaCoverageRemoval = "mfa-coverage-removal", KindMfaCoverageMembershipRemoval = "mfa-coverage-membership-removal",
        KindMfaCoverageOfflineRemoval = "mfa-coverage-offline-removal";

    // ------------------------------------------------------------------ the classification (reviewed; fail closed through PrivilegedAccess)

    /// <summary>The privileged members of a permission set, sorted (<see cref="PrivilegedAccess.IsPrivilegedPermission"/>: an unknown or unclassified code counts as privileged).</summary>
    public static IReadOnlyList<string> PrivilegedOf(IEnumerable<string> permissions) =>
        [.. permissions.Distinct(StringComparer.Ordinal).Where(PrivilegedAccess.IsPrivilegedPermission).Order(StringComparer.Ordinal)];

    /// <summary>Creating a role needs an approval when the new role is privileged (it holds any privileged permission): it can be assigned later, and the classification travels with the role.</summary>
    public static bool RoleCreateNeedsApproval(IEnumerable<string> permissions) => PrivilegedOf(permissions).Count > 0;

    /// <summary>Replacing a role's permissions needs an approval when it ADDS a privileged permission (that widens every current holder at once). Removing permissions and adding ordinary ones do not.</summary>
    public static bool RolePermissionsNeedApproval(IEnumerable<string> current, IEnumerable<string> next) => PrivilegedOf(next.Except(current, StringComparer.Ordinal)).Count > 0;

    /// <summary>Assigning a role needs an approval when the role is privileged (<see cref="PrivilegedAccess.IsPrivilegedRole"/>: the Company Administrator preset, or any privileged permission).</summary>
    public static bool AssignmentNeedsApproval(Guid roleId, IEnumerable<string> rolePermissions) => PrivilegedAccess.IsPrivilegedRole(roleId, rolePermissions);

    /// <summary>
    /// A change of the company MFA policy needs an approval when it is a DOWNGRADE: the new kind is weaker (all to roles or off, roles to off), or the kind stays "roles" and at least one listed role is removed (fewer people
    /// are covered; adding roles only raises). A raise, and storing the same policy again, stay direct (owner option A).
    /// </summary>
    public static bool MfaPolicyChangeIsDowngrade(CompanyMfaPolicyKind before, IEnumerable<Guid> beforeRoles, CompanyMfaPolicyKind after, IEnumerable<Guid> afterRoles)
    {
        if (after < before) return true;
        if (after > before) return false;
        return before == CompanyMfaPolicyKind.RequiredForRoles && beforeRoles.Except(afterRoles).Any();
    }

    // ------------------------------------------------------------------ the payloads

    public static ApprovalPayload RoleCreate(Guid companyId, Guid executorId, string normalizedName, IEnumerable<string> permissions)
    {
        var set = permissions.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        return Build(null, [("company", Id(companyId)), ("executor", Id(executorId)), ("kind", Str(KindRoleCreate)), ("name", Str(normalizedName)), .. PermissionMembers(set)]);
    }

    public static ApprovalPayload RolePermissions(Guid companyId, Guid executorId, Guid roleId, IEnumerable<string> permissions)
    {
        var set = permissions.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        return Build(null, [("company", Id(companyId)), ("executor", Id(executorId)), ("kind", Str(KindRolePermissions)), .. PermissionMembers(set), ("role", Id(roleId))]);
    }

    public static ApprovalPayload Membership(Guid companyId, Guid executorId, Guid userId) =>
        Build(userId.ToString("D"), ("company", Id(companyId)), ("executor", Id(executorId)), ("kind", Str(KindMembership)), ("user", Id(userId)));

    public static ApprovalPayload RoleAssignment(Guid companyId, Guid executorId, Guid roleId, Guid userId, ScopeKind scope, Guid? scopeId) =>
        Build(userId.ToString("D"),
            ("company", Id(companyId)), ("executor", Id(executorId)), ("kind", Str(KindRoleAssignment)), ("role", Id(roleId)), ("scope", Str(scope.ToString().ToLowerInvariant())),
            ("scopeId", scopeId is { } s ? Id(s) : "null"), ("user", Id(userId)));

    /// <summary>The downgrade binds the revision it starts from, so an approval cannot be replayed onto a policy that has changed since (the service's optimistic-concurrency revision).</summary>
    public static ApprovalPayload MfaPolicyDowngrade(Guid companyId, Guid executorId, long fromRevision, CompanyMfaPolicyKind kind, IEnumerable<Guid> roleIds)
    {
        var roles = roleIds.Distinct().Select(r => r.ToString("D")).Order(StringComparer.Ordinal).ToList();
        var policy = kind switch { CompanyMfaPolicyKind.RequiredForAll => "all", CompanyMfaPolicyKind.RequiredForRoles => "roles", _ => "off" };
        return Build(null,
            ("company", Id(companyId)), ("executor", Id(executorId)), ("fromRevision", fromRevision.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("kind", Str(KindMfaPolicyDowngrade)),
            ("policy", Str(policy)), ("roleCount", roles.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("roleIds", "[" + string.Join(",", roles.Select(Str)) + "]"), ("roles", Str(HashHex(roles))));   // review M-1: the covered role ids themselves are bound, so the approver sees which roles stay covered (a set that cannot fit the payload is refused)
    }

    /// <summary>
    /// D-596 M-2 (option A): re-activating a NON identity-administrator user whose reactivation would revive a privileged effective grant in at least one company needs an Approved request bound to the executor, the user and the EXACT set of
    /// companies that hold such a grant (sorted, listed in full: a set that cannot fit the payload is refused rather than shown truncated). A set that changed since filing is a <c>payload_mismatch</c> (fail closed).
    /// </summary>
    public static ApprovalPayload UserReactivation(Guid executorId, Guid userId, IEnumerable<Guid> companyIds)
    {
        var companies = companyIds.Distinct().Select(c => c.ToString("D")).Order(StringComparer.Ordinal).ToList();
        if (companies.Count == 0) throw new ArgumentException("A reactivation approval names at least one company.", nameof(companyIds));
        return Build(userId.ToString("D"),
            ("companies", "[" + string.Join(",", companies.Select(Str)) + "]"), ("companyCount", companies.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("executor", Id(executorId)), ("kind", Str(KindUserReactivation)), ("user", Id(userId)));
    }

    /// <summary>
    /// D-596 M-3 (option B): the revocation of the role assignment that leaves a user covered by the company MFA policy NOT covered (role substitution) is a downgrade, bound to company, executor, the exact assignment, its user and role.
    /// </summary>
    public static ApprovalPayload MfaCoverageRemoval(Guid companyId, Guid executorId, Guid assignmentId, Guid userId, Guid roleId) =>
        Build(userId.ToString("D"),
            ("assignment", Id(assignmentId)), ("company", Id(companyId)), ("executor", Id(executorId)), ("kind", Str(KindMfaCoverageRemoval)), ("role", Id(roleId)), ("user", Id(userId)));

    /// <summary>D-596 M-3 (review F-1): revoking the MEMBERSHIP of a user the company MFA policy covers revokes every assignment at once, so it removes the coverage like a role substitution would (revoke, re-grant, assign an equivalent uncovered role). Bound to company, executor and user.</summary>
    public static ApprovalPayload MfaCoverageMembershipRemoval(Guid companyId, Guid executorId, Guid userId) =>
        Build(userId.ToString("D"), ("company", Id(companyId)), ("executor", Id(executorId)), ("kind", Str(KindMfaCoverageMembershipRemoval)), ("user", Id(userId)));

    /// <summary>
    /// D-596 M-3 (review 2, G-1): the OFFLINE revocation (<c>Hasm.Admin revoke-*-approver</c>) of a preset role that leaves a user covered by the company MFA policy NOT covered. The administrative tool is the executor (an OS account, no user id),
    /// so there is no executor member; the request binds company, role and user, so it cannot be replayed onto another user, role or company.
    /// </summary>
    public static ApprovalPayload MfaCoverageOfflineRemoval(Guid companyId, Guid userId, Guid roleId) =>
        Build(userId.ToString("D"), ("company", Id(companyId)), ("kind", Str(KindMfaCoverageOfflineRemoval)), ("role", Id(roleId)), ("user", Id(userId)));

    // ------------------------------------------------------------------ canonical JSON (members in ordinal key order, no whitespace, System.Text.Json string escaping)

    private static (string, string)[] PermissionMembers(IReadOnlyList<string> sortedSet)
    {
        var privileged = PrivilegedOf(sortedSet);
        var list = "[" + string.Join(",", privileged.Select(Str)) + "]";
        return
        [
            ("privileged", list),   // audit 5.2 review H-1: ALWAYS the full list (never null); a set whose list cannot fit the payload limit is refused by ApprovalPayload.Custom (fail closed) instead of hiding permissions from the approver
            ("privilegedCount", privileged.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("set", Str(HashHex(sortedSet))),
        ];
    }

    private static ApprovalPayload Build(string? targetRef, params IEnumerable<(string Key, string Value)> members)
    {
        var ordered = members.OrderBy(m => m.Key, StringComparer.Ordinal).ToList();   // canonical: members in ordinal key order whatever order the builder lists them in
        return ApprovalPayload.Custom("{" + string.Join(",", ordered.Select(m => Str(m.Key) + ":" + m.Value)) + "}", targetRef);
    }

    private static string Id(Guid id) => "\"" + id.ToString("D") + "\"";
    private static string Str(string text) => JsonSerializer.Serialize(text);
    private static string HashHex(IEnumerable<string> sorted) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", sorted)))).ToLowerInvariant();
}
