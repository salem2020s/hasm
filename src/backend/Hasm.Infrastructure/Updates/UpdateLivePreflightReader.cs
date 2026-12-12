using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Configuration;
using Npgsql;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// Phase 4.4 read-only readers that fill the facts of the pure preflight checks 5 (database part), 6 and 7 (D-173). Every connection runs a READ ONLY transaction; nothing is
/// written. A fact that cannot be read is returned as <c>null</c> (never as a default that could pass), and the caller turns it into a refusal. No connection string, host, physical
/// database name, role password or password hash is ever part of a fact; only the role names the caller passes in (derived role names carry no business meaning).
/// </summary>
public static class UpdateLivePreflightReader
{
    /// <summary>The runtime roles whose attributes the update must leave unchanged: the system runtime role and the derived runtime role of every registered company.</summary>
    public static async Task<IReadOnlyList<string>> RuntimeRoleNamesAsync(HasmDatabaseOptions options, CompanyRegistry registry, CancellationToken ct)
    {
        var names = new List<string> { options.Username! };
        foreach (var c in await registry.ListAsync(ct)) names.Add(CompanyRuntimeRole.NameFor(c.PhysicalDatabaseName));
        return names;
    }

    /// <summary>Attributes and memberships of the named roles that exist (a role that does not exist yet is simply absent). Null when the catalog cannot be read.</summary>
    public static async Task<IReadOnlyList<RoleFacts>?> ReadRolesAsync(string adminConnectionString, IReadOnlyList<string> roleNames, CancellationToken ct)
    {
        try
        {
            await using var conn = await OpenReadOnlyAsync(adminConnectionString, ct);
            var result = new List<RoleFacts>();
            await using var cmd = new NpgsqlCommand(
                "SELECT r.rolname, r.rolcanlogin, r.rolconnlimit, r.rolsuper, r.rolcreatedb, r.rolcreaterole, r.rolinherit, r.rolreplication, r.rolbypassrls, " +
                "COALESCE((SELECT array_agg(g.rolname ORDER BY g.rolname) FROM pg_auth_members m JOIN pg_roles g ON g.oid = m.roleid WHERE m.member = r.oid), ARRAY[]::name[])::text[] " +
                "FROM pg_roles r WHERE r.rolname = ANY(@names) ORDER BY r.rolname", conn);
            cmd.Parameters.Add(new NpgsqlParameter("names", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = roleNames.ToArray() });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                result.Add(new RoleFacts(r.GetString(0), r.GetBoolean(1), r.GetInt32(2), r.GetBoolean(3), r.GetBoolean(4), r.GetBoolean(5), r.GetBoolean(6), r.GetBoolean(7), r.GetBoolean(8), r.GetFieldValue<string[]>(9)));
            return result;
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or InvalidCastException) { return null; }
    }

    /// <summary>Whether the database admin account may create databases and the role-admin account may create roles (a superuser may do both). Null when either cannot be read.</summary>
    public static async Task<AdminPrivilegeFacts?> ReadAdminPrivilegesAsync(string databaseAdminConnectionString, string roleAdminConnectionString, CancellationToken ct)
    {
        var db = await ReadCurrentRoleAsync(databaseAdminConnectionString, ct);
        var role = await ReadCurrentRoleAsync(roleAdminConnectionString, ct);
        if (db is null || role is null) return null;
        return new AdminPrivilegeFacts(db.Value.CreateDb || db.Value.Super, role.Value.CreateRole || role.Value.Super);
    }

    private static async Task<(bool Super, bool CreateDb, bool CreateRole)?> ReadCurrentRoleAsync(string connectionString, CancellationToken ct)
    {
        try
        {
            await using var conn = await OpenReadOnlyAsync(connectionString, ct);
            await using var cmd = new NpgsqlCommand("SELECT rolsuper, rolcreatedb, rolcreaterole FROM pg_roles WHERE rolname = current_user", conn);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            return (r.GetBoolean(0), r.GetBoolean(1), r.GetBoolean(2));
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or InvalidCastException) { return null; }
    }

    /// <summary>The system database and every registered company database with <c>pg_database_size</c>, tagged as the journal preflight tags them. Null when any size cannot be read.</summary>
    public static async Task<IReadOnlyList<DatabaseSize>?> ReadDatabaseSizesAsync(HasmDatabaseOptions options, CompanyRegistry registry, CancellationToken ct)
    {
        try
        {
            var targets = new List<(string Tag, string Database)> { ("system", options.SystemDatabaseName!) };
            foreach (var c in await registry.ListAsync(ct)) targets.Add((c.Id.ToString("D"), c.PhysicalDatabaseName));
            await using var conn = await OpenReadOnlyAsync(options.BuildMaintenanceConnectionString(), ct);
            var sizes = new List<DatabaseSize>();
            foreach (var (tag, database) in targets)
            {
                await using var cmd = new NpgsqlCommand("SELECT pg_database_size(d.oid) FROM pg_database d WHERE d.datname = @n", conn);
                cmd.Parameters.AddWithValue("n", database);
                if (await cmd.ExecuteScalarAsync(ct) is not long bytes) return null;
                sizes.Add(new DatabaseSize(tag, bytes));
            }
            return sizes;
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or InvalidCastException) { return null; }
    }

    /// <summary>Free bytes available to the updater on the volume of an existing absolute directory. Null when the directory does not exist or the volume cannot be read.</summary>
    public static long? FreeBytes(string directory)
    {
        try
        {
            if (!Path.IsPathFullyQualified(directory) || !Directory.Exists(directory)) return null;
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(directory))!).AvailableFreeSpace;
            return free < 0 ? null : free;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>Total payload bytes of the verified manifest (overflow-checked). Null on overflow.</summary>
    public static long? PayloadBytes(UpdateManifest manifest)
    {
        try { return manifest.Entries.Aggregate(0L, (s, e) => checked(s + e.Size)); }
        catch (OverflowException) { return null; }
    }

    private static async Task<NpgsqlConnection> OpenReadOnlyAsync(string connectionString, CancellationToken ct)
    {
        var conn = new NpgsqlConnection(connectionString);
        try
        {
            await conn.OpenAsync(ct);
            await using var ro = new NpgsqlCommand("SET default_transaction_read_only = on", conn);
            await ro.ExecuteNonQueryAsync(ct);
            return conn;
        }
        catch { await conn.DisposeAsync(); throw; }
    }
}
