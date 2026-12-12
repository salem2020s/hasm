namespace Hasm.Infrastructure.Updates;

/// <summary>Attributes of one database role as read from the catalog (plain data; no password hash, no secret).</summary>
public sealed record RoleFacts(string Name, bool CanLogin, int ConnectionLimit, bool Superuser, bool CreateDatabase, bool CreateRole, bool Inherit, bool Replication, bool BypassRls, IReadOnlyList<string> MemberOf);

/// <summary>
/// Phase 4.4 preflight check 6 (D-173, review L3 of #152), pure: the runtime roles' attributes, memberships and connection limit are snapshotted before the trial
/// migration and compared after it. A difference, a missing role or an extra role refuses with <c>role_changed_by_update</c>. No database access; the later reader supplies the facts.
/// Fails closed: a null, blank or duplicate role name, or a missing snapshot, is itself a refusal.
/// </summary>
public static class UpdateRoleSnapshotCheck
{
    public static UpdatePreflightReport Compare(IReadOnlyList<RoleFacts>? before, IReadOnlyList<RoleFacts>? after)
    {
        var findings = new List<UpdatePreflightFinding>();
        if (before is null || after is null || before.Any(r => r is null) || after.Any(r => r is null)) return SingleFinding("role_snapshot_invalid", "roles");
        if (!Names(before, out var b) || !Names(after, out var a)) return SingleFinding("role_snapshot_invalid", "roles");
        foreach (var (name, role) in b)
        {
            if (!a.TryGetValue(name, out var now) || !Same(role, now)) findings.Add(new("role_changed_by_update", name));
        }
        foreach (var name in a.Keys.Where(n => !b.ContainsKey(n))) findings.Add(new("role_changed_by_update", name));
        return new(findings.Count == 0, findings);
    }

    private static UpdatePreflightReport SingleFinding(string code, string tag) => new(false, [new(code, tag)]);

    private static bool Names(IReadOnlyList<RoleFacts> roles, out Dictionary<string, RoleFacts> map)
    {
        map = new(StringComparer.Ordinal);
        foreach (var r in roles)
        {
            if (string.IsNullOrWhiteSpace(r.Name) || r.MemberOf is null || r.MemberOf.Any(string.IsNullOrWhiteSpace) || !map.TryAdd(r.Name, r)) return false;
        }
        return true;
    }

    private static bool Same(RoleFacts x, RoleFacts y) =>
        x.CanLogin == y.CanLogin && x.ConnectionLimit == y.ConnectionLimit && x.Superuser == y.Superuser && x.CreateDatabase == y.CreateDatabase && x.CreateRole == y.CreateRole
        && x.Inherit == y.Inherit && x.Replication == y.Replication && x.BypassRls == y.BypassRls
        && x.MemberOf.Order(StringComparer.Ordinal).SequenceEqual(y.MemberOf.Order(StringComparer.Ordinal), StringComparer.Ordinal);
}

/// <summary>What the database administration accounts of the installation may do, read by a later read-only reader (<c>rolcreatedb</c>, <c>rolcreaterole</c>, superuser).</summary>
public sealed record AdminPrivilegeFacts(bool DatabaseAdminCanCreateDatabase, bool RoleAdminCanCreateRole);

/// <summary>
/// Phase 4.4 preflight check 5, database part (D-173), pure: the database admin account must be able to create databases (the copies) and the role-admin account
/// must be able to switch every runtime role to NOLOGIN and back. The named-administrator/MFA, directory and service-account parts of check 5 are NOT evaluated here
/// (they need the D-099 login and operating-system probes). Codes: <c>admin_cannot_create_database</c>, <c>admin_cannot_create_role</c>.
/// </summary>
public static class UpdateAdminPrivilegeCheck
{
    public static UpdatePreflightReport Evaluate(AdminPrivilegeFacts? facts)
    {
        if (facts is null) return new(false, [new("admin_privileges_unknown", "admin")]);
        var f = new List<UpdatePreflightFinding>();
        if (!facts.DatabaseAdminCanCreateDatabase) f.Add(new("admin_cannot_create_database", "admin"));
        if (!facts.RoleAdminCanCreateRole) f.Add(new("admin_cannot_create_role", "admin"));
        return new(f.Count == 0, f);
    }
}

/// <summary>Sizes and free space in bytes. <c>DatabaseHostFreeBytes</c> null means the updater cannot see the database host's free space (split model).</summary>
public sealed record SpaceFacts(IReadOnlyList<DatabaseSize> Databases, long PayloadBytes, long InstallVolumeFreeBytes, long? DatabaseHostFreeBytes, string? DatabaseSpaceAcknowledgement);

public sealed record DatabaseSize(string Tag, long Bytes);

/// <summary>
/// Phase 4.4 preflight check 7 (D-173), pure. The pre-update copies need about the size of every database (sum of <c>pg_database_size</c>) and the new version needs its
/// payload size, each measured where the updater can see it. This evaluator requires free space of AT LEAST that amount (no safety margin is invented here). When the free
/// space of the database host is not visible, a non-blank typed acknowledgement is required (<c>db_space_unconfirmed</c> without it); the acknowledgement never overrides a
/// VISIBLE shortfall. Negative or inconsistent facts are refused (<c>space_facts_invalid</c>); sums are overflow-checked and an overflow is a refusal, never a pass.
/// Codes of the insufficient cases (<c>install_space_insufficient</c>, <c>db_space_insufficient</c>) are this implementation's names; the plan names only <c>db_space_unconfirmed</c>.
/// </summary>
public static class UpdateSpaceCheck
{
    public static UpdatePreflightReport Evaluate(SpaceFacts? facts)
    {
        if (facts is null || facts.Databases is null || facts.Databases.Any(d => d is null || string.IsNullOrWhiteSpace(d.Tag) || d.Bytes < 0)
            || facts.Databases.Select(d => d.Tag).Distinct(StringComparer.Ordinal).Count() != facts.Databases.Count
            || facts.PayloadBytes < 0 || facts.InstallVolumeFreeBytes < 0 || facts.DatabaseHostFreeBytes < 0)
            return new(false, [new("space_facts_invalid", "space")]);
        long copies;
        try { copies = facts.Databases.Aggregate(0L, (s, d) => checked(s + d.Bytes)); }
        catch (OverflowException) { return new(false, [new("space_facts_invalid", "space")]); }
        var f = new List<UpdatePreflightFinding>();
        if (facts.InstallVolumeFreeBytes < facts.PayloadBytes) f.Add(new("install_space_insufficient", "install"));
        if (facts.DatabaseHostFreeBytes is { } free)
        {
            if (free < copies) f.Add(new("db_space_insufficient", "database"));
        }
        else if (string.IsNullOrWhiteSpace(facts.DatabaseSpaceAcknowledgement)) f.Add(new("db_space_unconfirmed", "database"));
        return new(f.Count == 0, f);
    }
}
