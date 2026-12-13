namespace Hasm.Infrastructure.Updates;

/// <summary>
/// Every database operation the update's database steps need, behind one seam: the steps own the ORDER, the journal intents and the compensation rules (unit-tested with a fault-injecting fake); the PostgreSQL implementation
/// (<see cref="NpgsqlUpdateDatabaseOps"/>) is tested on the isolated cluster. Every method is idempotent where its name says so, and refuses with an <see cref="UpdateApplyException"/> carrying a stable code. Nothing here prints a database name.
/// </summary>
public interface IUpdateDatabaseOps
{
    /// <summary>The system database and every registered company database, in registry order (the system database first).</summary>
    Task<IReadOnlyList<UpdateDbTarget>> ListTargetsAsync(CancellationToken ct);

    // ---- roles (D-175 step 2) ----
    /// <summary>The runtime roles of the targets that exist (a role that does not exist yet is absent). Throws <c>role_snapshot_unreadable</c> when the catalog cannot be read.</summary>
    Task<IReadOnlyList<RoleFacts>> ReadRolesAsync(IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct);
    /// <summary>Sets LOGIN (<paramref name="canLogin"/>) and the connection limit of ONE role; nothing else about the role is touched.</summary>
    Task SetRoleLoginAsync(string role, bool canLogin, int connectionLimit, CancellationToken ct);
    Task TerminateRoleSessionsAsync(IReadOnlyList<string> roles, CancellationToken ct);
    Task<int> CountRoleSessionsAsync(IReadOnlyList<string> roles, CancellationToken ct);

    // ---- the update's exclusive advisory lock on the system database (held until released or the process ends) ----
    Task AcquireExclusiveLockAsync(CancellationToken ct);
    Task ReleaseExclusiveLockAsync(CancellationToken ct);

    // ---- copies (D-175 step 5) ----
    Task<bool> DatabaseExistsAsync(string database, CancellationToken ct);
    /// <summary>A new database <paramref name="copy"/> with the data of <paramref name="live"/> (a company: TEMPLATE copy; the system database: streamed dump and restore WITH privileges). Refuses <c>copy_exists</c>; a failure drops the half copy.</summary>
    Task CreateCopyAsync(UpdateDbTarget live, string copy, CancellationToken ct);
    /// <summary>Marks <paramref name="database"/> as created by update <paramref name="updateId"/> (a database comment). Only a marked database is ever renamed back or dropped by the update: a database that merely carries a copy NAME is never ours.</summary>
    Task MarkOwnedByUpdateAsync(string database, string updateId, CancellationToken ct);
    Task<bool> IsOwnedByUpdateAsync(string database, string updateId, CancellationToken ct);
    /// <summary>Re-applies the database-level properties of <paramref name="live"/> to <paramref name="copy"/> (M4): owner, ACL (PUBLIC revoked), connection limit, per-database and per-role settings.</summary>
    Task ApplyDatabasePropertiesAsync(string live, string copy, CancellationToken ct);
    /// <summary>The grant facts (M4): database ACL, owner, connection limit and settings, and every schema, table, sequence, function and default-privilege ACL with the owner of every object, as sorted text lines.</summary>
    Task<IReadOnlyList<string>> ReadGrantFactsAsync(string database, CancellationToken ct);
    /// <summary>The ALLOW_CONNECTIONS setting of a database (false when it does not exist).</summary>
    Task<bool> IsConnectionAllowedAsync(string database, CancellationToken ct);
    Task SetAllowConnectionsAsync(string database, bool allow, CancellationToken ct);
    Task TerminateDatabaseSessionsAsync(string database, CancellationToken ct);
    Task RenameDatabaseAsync(string from, string to, CancellationToken ct);
    Task DropDatabaseAsync(string database, CancellationToken ct);
    /// <summary>Removes every database-level privilege of the runtime roles (CONNECT included) from <paramref name="database"/>.</summary>
    Task RevokeRuntimePrivilegesAsync(string database, IReadOnlyList<string> roles, CancellationToken ct);

    // ---- health (D-175 step 8) ----
    /// <summary>The applied migration names of the journal of <paramref name="database"/> in version order; null when the journal cannot be read.</summary>
    Task<IReadOnlyList<string>?> ReadMigrationNamesAsync(UpdateDbTarget target, CancellationToken ct);
}

/// <summary>Runs the schema migration of ONE target with the NEW administrative tool (D-175 step 7). The roles stay NOLOGIN (the caller compares the role snapshot after every call). Throws <see cref="UpdateApplyException"/> <c>migration_failed</c>.</summary>
public interface IUpdateMigrator
{
    Task MigrateAsync(UpdateRunContext context, UpdateDbTarget target, CancellationToken ct);
}

/// <summary>The named-administrator and independent-approval gate of D-232 (Q2), consumed at execution start BEFORE any change: <c>null</c> when the request was consumed, otherwise the stable refusal code.</summary>
public interface IUpdateApprovalGate
{
    Task<string?> ClaimAsync(UpdateApprovalContext context, CancellationToken ct);
}

/// <summary>What the gate is bound to: the package (SHA-256 of the file), the platform and the update id; the request id and the MFA-proven operator come from the command line and the operator proof.</summary>
public sealed record UpdateApprovalContext(string UpdateId, string PackageSha256, string Platform, string? PreviousVersion);
