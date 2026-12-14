using System.Globalization;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Configuration;
using Npgsql;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// The PostgreSQL implementation of <see cref="IUpdateDatabaseOps"/> (Phase 4.4, D-175 steps 2 to 10, D-176). Uses the privileged accounts only (the database administrator for databases, the role administrator for roles, the maintenance database for renames):
/// the API runtime never runs it. Holds the update's exclusive advisory lock on ONE dedicated connection to the system database. No connection string, physical name or password is ever put in an exception or a message; failures carry stable codes.
/// </summary>
public sealed partial class NpgsqlUpdateDatabaseOps(HasmDatabaseOptions options, CompanyRegistry registry, PgBackupTool tool) : IUpdateDatabaseOps, IAsyncDisposable
{
    private const string LockKey = "hasm.update.exclusive.v1";
    private NpgsqlConnection? lockConnection;

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_.]*$", RegexOptions.CultureInvariant)] private static partial Regex SettingName();

    /// <summary>
    /// A failure of a database operation as a stable code PLUS a diagnostic that makes a hosted failure readable: the operation, the exception type and the PostgreSQL SqlState, routine, position and server text (scrubbed of configured secrets, bounded).
    /// The same line goes to the tool's standard error. Never a connection string, password or file path.
    /// </summary>
    private UpdateApplyException Diagnose(string code, string operation, Exception ex)
    {
        var diagnostic = $"op={operation}; type={ex.GetType().Name}";
        if (ex is PostgresException pg)
        {
            var text = options.Scrub(pg.MessageText) ?? "";
            diagnostic += $"; sqlstate={pg.SqlState}; routine={pg.Routine}; position={pg.Position}; text={(text.Length > 200 ? text[..200] : text)}";
        }
        else if (ex is BackupException be) diagnostic += $"; backup_code={be.Code}; backup_cause={be.Cause}";
        else if (ex is NpgsqlException { SqlState: { } state }) diagnostic += $"; sqlstate={state}";
        else if (ex.InnerException is { } inner) diagnostic += $"; inner={inner.GetType().Name}";
        Console.Error.WriteLine($"update-db diagnostic: {diagnostic}");
        return new UpdateApplyException(code, diagnostic, ex);
    }

    private static string Q(string identifier) => new NpgsqlCommandBuilder().QuoteIdentifier(identifier);
    private static string Lit(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private string AdminConnectionFor(string database) => database == options.SystemDatabaseName ? options.BuildSystemConnectionString(admin: true) : options.BuildCompanyAdminConnectionString(database);

    private static async Task<NpgsqlConnection> OpenAsync(string connectionString, CancellationToken ct)
    {
        var conn = new NpgsqlConnection(connectionString);
        try { await conn.OpenAsync(ct); return conn; }
        catch { await conn.DisposeAsync(); throw; }
    }

    private static async Task ExecAsync(NpgsqlConnection conn, string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (n, v) in parameters) cmd.Parameters.AddWithValue(n, v);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<UpdateDbTarget>> ListTargetsAsync(CancellationToken ct)
    {
        try
        {
            var targets = new List<UpdateDbTarget> { new(UpdateDbTarget.SystemTag, UpdateTargetKind.System, options.SystemDatabaseName!, null, options.Username) };
            foreach (var c in await registry.ListAsync(ct))
            {
                if (c.State != ProvisioningState.Ready) throw new UpdateApplyException(UpdateDbCodes.TargetsUnreadable);   // preflight check 5 refuses this first; fail closed again
                targets.Add(new(c.Id.ToString("N"), UpdateTargetKind.Company, c.PhysicalDatabaseName, c.Id, CompanyRuntimeRole.NameFor(c.PhysicalDatabaseName)));
            }
            return targets;
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { throw Diagnose(UpdateDbCodes.TargetsUnreadable, "ListTargetsAsync", ex); }
    }

    // ------------------------------------------------------------------ roles

    public async Task<IReadOnlyList<RoleFacts>> ReadRolesAsync(IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct)
    {
        var names = targets.Where(t => t.RuntimeRole is not null).Select(t => t.RuntimeRole!).Distinct(StringComparer.Ordinal).ToList();
        return await UpdateLivePreflightReader.ReadRolesAsync(options.BuildMaintenanceConnectionString(), names, ct) ?? throw new UpdateApplyException(UpdateDbCodes.RoleSnapshotUnreadable);
    }

    public async Task SetRoleLoginAsync(string role, bool canLogin, int connectionLimit, CancellationToken ct)
    {
        try
        {
            await using var conn = await OpenAsync(options.BuildRoleAdminConnectionString(), ct);
            await ExecAsync(conn, $"ALTER ROLE {Q(role)} {(canLogin ? "LOGIN" : "NOLOGIN")} CONNECTION LIMIT {connectionLimit.ToString(CultureInfo.InvariantCulture)}", ct);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { throw Diagnose("role_change_failed", "SetRoleLoginAsync", ex); }
    }

    public async Task TerminateRoleSessionsAsync(IReadOnlyList<string> roles, CancellationToken ct)
    {
        await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
        // a role the account may not signal stays connected; the caller counts the sessions and refuses (quiesce_sessions_remain)
        try { await ExecAsync(conn, "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE usename = ANY(@r) AND pid <> pg_backend_pid()", ct, ("r", roles.ToArray())); }
        catch (PostgresException) { /* counted below */ }
    }

    public async Task<int> CountRoleSessionsAsync(IReadOnlyList<string> roles, CancellationToken ct)
    {
        await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE usename = ANY(@r) AND pid <> pg_backend_pid()", conn);
        cmd.Parameters.AddWithValue("r", roles.ToArray());
        return (int)(long)(await cmd.ExecuteScalarAsync(ct))!;
    }

    // ------------------------------------------------------------------ lock

    public async Task AcquireExclusiveLockAsync(CancellationToken ct)
    {
        if (lockConnection is not null) return;
        var conn = await OpenAsync(options.BuildSystemConnectionString(admin: true), ct);
        await using (var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtextextended(@k, 9))", conn))
        {
            cmd.Parameters.AddWithValue("k", LockKey);
            if (await cmd.ExecuteScalarAsync(ct) is not true) { await conn.DisposeAsync(); throw new UpdateApplyException(UpdateDbCodes.UpdateLockBusy); }
        }
        lockConnection = conn;
    }

    public async Task ReleaseExclusiveLockAsync(CancellationToken ct)
    {
        var conn = lockConnection;
        lockConnection = null;
        if (conn is null) return;                 // already released, or lost with its session when the system database was renamed (the file lock still serializes the commands)
        try { await conn.DisposeAsync(); } catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { /* the session ends with the connection */ }
    }

    public async ValueTask DisposeAsync() => await ReleaseExclusiveLockAsync(CancellationToken.None);

    // ------------------------------------------------------------------ copies

    public async Task<bool> DatabaseExistsAsync(string database, CancellationToken ct)
    {
        await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM pg_database WHERE datname = @n", conn);
        cmd.Parameters.AddWithValue("n", database);
        return (long)(await cmd.ExecuteScalarAsync(ct))! != 0;
    }

    // Only client sessions are signalled: a background worker attached to the database (an autovacuum or analyze worker started on a freshly migrated database) is owned by the superuser,
    // so pg_terminate_backend by the database administrator fails with 42501 "permission denied to terminate process" (hosted CI flake). Such a worker ends by itself and is waited for below.
    internal const string TerminateClientBackendsSql = "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @d AND backend_type = 'client backend' AND pid <> pg_backend_pid()";
    internal const string CountOtherSessionsSql = "SELECT count(*) FROM pg_stat_activity WHERE datname = @d AND pid <> pg_backend_pid()";

    private static async Task WaitForBackgroundSessionsAsync(NpgsqlConnection conn, string database, CancellationToken ct)
    {
        // CREATE DATABASE ... TEMPLATE needs no other session on the source: wait (bounded) for the condition instead of failing on a worker that is about to exit; a session that stays is reported by CREATE DATABASE itself
        var clock = System.Diagnostics.Stopwatch.StartNew();                  // monotonic: immune to wall-clock adjustments (Low of the update-ops flake review)
        var limit = TimeSpan.FromSeconds(30);   // NOTE: also covers an autovacuum worker, which CREATE DATABASE would itself signal within its own retry; a long autovacuum can therefore add up to 30 s of ALLOW_CONNECTIONS-false time (accepted for an offline update; review Low)
        while (true)
        {
            await using var cmd = new NpgsqlCommand(CountOtherSessionsSql, conn);
            cmd.Parameters.AddWithValue("d", database);
            if ((long)(await cmd.ExecuteScalarAsync(ct))! == 0 || clock.Elapsed >= limit) return;
            await Task.Delay(100, ct);
        }
    }

    public async Task CreateCopyAsync(UpdateDbTarget live, string copy, CancellationToken ct)
    {
        if (await DatabaseExistsAsync(copy, ct)) throw new UpdateApplyException(UpdateDbCodes.CopyExists);
        try
        {
            if (live.Kind == UpdateTargetKind.System)
            {
                await tool.CopySystemWithPrivilegesAsync(copy, ct);       // a failure drops the half copy itself
                return;
            }
            await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
            await ExecAsync(conn, $"ALTER DATABASE {Q(live.LiveName)} WITH ALLOW_CONNECTIONS false", ct);
            try
            {
                await ExecAsync(conn, TerminateClientBackendsSql, ct, ("d", live.LiveName));
                await WaitForBackgroundSessionsAsync(conn, live.LiveName, ct);
                try { await ExecAsync(conn, $"CREATE DATABASE {Q(copy)} TEMPLATE {Q(live.LiveName)}", ct); }
                catch
                {
                    try { await DatabaseDrop.ExecuteAsync(conn, copy, ifExists: true, CancellationToken.None); } catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { /* reported by the original failure; the copy step's compensation drops it again */ }
                    throw;
                }
            }
            finally { await ExecAsync(conn, $"ALTER DATABASE {Q(live.LiveName)} WITH ALLOW_CONNECTIONS true", CancellationToken.None); }
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or BackupException) { throw Diagnose(UpdateDbCodes.CopyFailed, "CreateCopyAsync", ex); }
    }

    private static string OwnerMarker(string updateId) => "hasm-update:" + updateId;

    public async Task MarkOwnedByUpdateAsync(string database, string updateId, CancellationToken ct)
    {
        if (!UpdateWorkspace.IsSafeId(updateId)) throw new UpdateApplyException("update_id_invalid");
        try
        {
            await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
            await ExecAsync(conn, $"COMMENT ON DATABASE {Q(database)} IS {Lit(OwnerMarker(updateId))}", ct);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { throw Diagnose(UpdateDbCodes.CopyFailed, "MarkOwnedByUpdateAsync", ex); }
    }

    public async Task<bool> IsOwnedByUpdateAsync(string database, string updateId, CancellationToken ct)
    {
        await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
        await using var cmd = new NpgsqlCommand("SELECT shobj_description(d.oid, 'pg_database') FROM pg_database d WHERE d.datname = @n", conn);
        cmd.Parameters.AddWithValue("n", database);
        return await cmd.ExecuteScalarAsync(ct) is string text && string.Equals(text, OwnerMarker(updateId), StringComparison.Ordinal);
    }

    public async Task ApplyDatabasePropertiesAsync(string live, string copy, CancellationToken ct)
    {
        try
        {
            await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
            string owner; int limit;
            await using (var cmd = new NpgsqlCommand("SELECT pg_get_userbyid(datdba), datconnlimit FROM pg_database WHERE datname = @n", conn))
            {
                cmd.Parameters.AddWithValue("n", live);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct)) throw new UpdateApplyException(UpdateDbCodes.CopyFailed);
                owner = r.GetString(0); limit = r.GetInt32(1);
            }
            var acl = new List<(string Grantee, string Privilege, bool Grantable)>();
            await using (var cmd = new NpgsqlCommand(
                "SELECT CASE a.grantee WHEN 0::oid THEN 'PUBLIC' ELSE pg_get_userbyid(a.grantee) END, a.privilege_type, a.is_grantable FROM pg_database d, aclexplode(COALESCE(d.datacl, acldefault('d', d.datdba))) a WHERE d.datname = @n", conn))
            {
                cmd.Parameters.AddWithValue("n", live);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) acl.Add((r.GetString(0), r.GetString(1), r.GetBoolean(2)));
            }
            var settings = new List<(string? Role, string Config)>();
            await using (var cmd = new NpgsqlCommand(
                "SELECT CASE WHEN s.setrole = 0::oid THEN NULL ELSE pg_get_userbyid(s.setrole) END, c FROM pg_db_role_setting s JOIN pg_database d ON d.oid = s.setdatabase, unnest(s.setconfig) c WHERE d.datname = @n", conn))
            {
                cmd.Parameters.AddWithValue("n", live);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) settings.Add((r.IsDBNull(0) ? null : r.GetString(0), r.GetString(1)));
            }
            var qc = Q(copy);
            await ExecAsync(conn, $"ALTER DATABASE {qc} OWNER TO {Q(owner)}", ct);
            await ExecAsync(conn, $"ALTER DATABASE {qc} WITH CONNECTION LIMIT {limit.ToString(CultureInfo.InvariantCulture)}", ct);
            await ExecAsync(conn, $"REVOKE ALL ON DATABASE {qc} FROM PUBLIC", ct);
            foreach (var (grantee, privilege, grantable) in acl)
            {
                if (privilege is not ("CONNECT" or "CREATE" or "TEMPORARY")) throw new UpdateApplyException(UpdateDbCodes.CopyGrantsDiffer);
                await ExecAsync(conn, $"GRANT {privilege} ON DATABASE {qc} TO {(grantee == "PUBLIC" ? "PUBLIC" : Q(grantee))}{(grantable ? " WITH GRANT OPTION" : "")}", ct);
            }
            foreach (var (role, config) in settings)
            {
                var eq = config.IndexOf('=', StringComparison.Ordinal);
                if (eq <= 0 || !SettingName().IsMatch(config[..eq])) throw new UpdateApplyException(UpdateDbCodes.CopyGrantsDiffer);
                var sql = role is null ? $"ALTER DATABASE {qc} SET {config[..eq]} TO {Lit(config[(eq + 1)..])}" : $"ALTER ROLE {Q(role)} IN DATABASE {qc} SET {config[..eq]} TO {Lit(config[(eq + 1)..])}";
                await ExecAsync(conn, sql, ct);
            }
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { throw Diagnose(UpdateDbCodes.CopyFailed, "ApplyDatabasePropertiesAsync", ex); }
    }

    private const string AclText = "(SELECT string_agg(t, ',' ORDER BY t) FROM (SELECT (CASE a.grantee WHEN 0::oid THEN 'PUBLIC' ELSE pg_get_userbyid(a.grantee) END) || '/' || pg_get_userbyid(a.grantor) || ':' || a.privilege_type || (CASE WHEN a.is_grantable THEN '*' ELSE '' END) AS t FROM aclexplode({0}) a) q)";
    private static string Acl(string expression) => string.Format(CultureInfo.InvariantCulture, AclText, expression);

    public async Task<IReadOnlyList<string>> ReadGrantFactsAsync(string database, CancellationToken ct)
    {
        var lines = new List<string>();
        try
        {
            await using (var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct))
            {
                await AddAsync(conn, lines, ct, "db.owner", "SELECT 'db.owner=' || pg_get_userbyid(d.datdba) FROM pg_database d WHERE d.datname = @n");
                await AddAsync(conn, lines, ct, "db.connlimit", "SELECT 'db.connlimit=' || d.datconnlimit::text FROM pg_database d WHERE d.datname = @n");
                await AddAsync(conn, lines, ct, "db.acl", $"SELECT 'db.acl=' || COALESCE({Acl("COALESCE(d.datacl, acldefault('d', d.datdba))")}, '') FROM pg_database d WHERE d.datname = @n");
                await AddAsync(conn, lines, ct, "db.setting", "SELECT 'db.setting=' || COALESCE(pg_get_userbyid(NULLIF(s.setrole, 0::oid)), '*') || ':' || c::text FROM pg_db_role_setting s JOIN pg_database d ON d.oid = s.setdatabase, unnest(s.setconfig) c WHERE d.datname = @n");
            }
            await using var db = await OpenAsync(AdminConnectionFor(database), ct);
            const string userSchema = "n.nspname NOT LIKE 'pg\\_%' AND n.nspname <> 'information_schema'";
            await AddAsync(db, lines, ct, "schema", $"SELECT 'schema.' || n.nspname || '|owner=' || pg_get_userbyid(n.nspowner) || '|acl=' || COALESCE({Acl("COALESCE(n.nspacl, acldefault('n', n.nspowner))")}, '') FROM pg_namespace n WHERE {userSchema}");
            await AddAsync(db, lines, ct, "class", $"SELECT 'class.' || n.nspname || '.' || c.relname || '|kind=' || c.relkind::text || '|owner=' || pg_get_userbyid(c.relowner) || '|acl=' || COALESCE({Acl("COALESCE(c.relacl, acldefault(CASE c.relkind WHEN 'S' THEN 's' ELSE 'r' END::\"char\", c.relowner))")}, '') FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE c.relkind IN ('r','p','v','m','S','f') AND {userSchema}");
            await AddAsync(db, lines, ct, "proc", $"SELECT 'proc.' || n.nspname || '.' || p.proname || '(' || pg_get_function_identity_arguments(p.oid) || ')|owner=' || pg_get_userbyid(p.proowner) || '|acl=' || COALESCE({Acl("COALESCE(p.proacl, acldefault('f', p.proowner))")}, '') FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE {userSchema}");
            await AddAsync(db, lines, ct, "defacl", $"SELECT 'defacl.' || pg_get_userbyid(d.defaclrole) || '.' || COALESCE(n.nspname, '*') || '|type=' || d.defaclobjtype::text || '|acl=' || COALESCE({Acl("d.defaclacl")}, '') FROM pg_default_acl d LEFT JOIN pg_namespace n ON n.oid = d.defaclnamespace");
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { throw Diagnose(UpdateDbCodes.CopyFailed, "ReadGrantFactsAsync", ex); }
        lines.Sort(StringComparer.Ordinal);
        return lines;

        async Task AddAsync(NpgsqlConnection conn, List<string> into, CancellationToken token, string label, string sql)
        {
            try
            {
                await using var cmd = new NpgsqlCommand(sql, conn);
                if (sql.Contains("@n", StringComparison.Ordinal)) cmd.Parameters.AddWithValue("n", database);
                await using var r = await cmd.ExecuteReaderAsync(token);
                while (await r.ReadAsync(token)) into.Add(r.GetString(0));
            }
            catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { throw Diagnose(UpdateDbCodes.CopyFailed, "ReadGrantFactsAsync/" + label, ex); }       // which of the eight statements failed
        }
    }

    public async Task<bool> IsConnectionAllowedAsync(string database, CancellationToken ct)
    {
        await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
        await using var cmd = new NpgsqlCommand("SELECT datallowconn FROM pg_database WHERE datname = @n", conn);
        cmd.Parameters.AddWithValue("n", database);
        return await cmd.ExecuteScalarAsync(ct) is true;
    }

    public async Task SetAllowConnectionsAsync(string database, bool allow, CancellationToken ct)
    {
        try
        {
            await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
            await ExecAsync(conn, $"ALTER DATABASE {Q(database)} WITH ALLOW_CONNECTIONS {(allow ? "true" : "false")}", ct);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { throw Diagnose(UpdateDbCodes.RenameFailed, "SetAllowConnectionsAsync", ex); }
    }

    public async Task TerminateDatabaseSessionsAsync(string database, CancellationToken ct)
    {
        await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
        try { await ExecAsync(conn, TerminateClientBackendsSql, ct, ("d", database)); }      // client sessions only, as on the copy path (a superuser-owned worker would raise 42501 and abort the whole statement)
        catch (PostgresException) { /* a session the account may not signal blocks the rename, which then refuses */ }
        if (database == options.SystemDatabaseName) lockConnection = null;      // its session was just ended with the others: the advisory lock went with it
        NpgsqlConnection.ClearAllPools();
    }

    public async Task RenameDatabaseAsync(string from, string to, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
                await ExecAsync(conn, $"ALTER DATABASE {Q(from)} RENAME TO {Q(to)}", ct);
                NpgsqlConnection.ClearAllPools();
                return;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ObjectInUse && attempt < 5)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(300), ct);
                await TerminateDatabaseSessionsAsync(from, ct);
            }
            catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { throw Diagnose(UpdateDbCodes.RenameFailed, "RenameDatabaseAsync", ex); }
        }
    }

    public async Task DropDatabaseAsync(string database, CancellationToken ct)
    {
        try
        {
            await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
            await DatabaseDrop.ExecuteAsync(conn, database, ifExists: true, ct);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { throw Diagnose("drop_failed", "DropDatabaseAsync", ex); }
    }

    public async Task RevokeRuntimePrivilegesAsync(string database, IReadOnlyList<string> roles, CancellationToken ct)
    {
        try
        {
            await using var conn = await OpenAsync(options.BuildMaintenanceConnectionString(), ct);
            foreach (var role in roles)
            {
                await using var exists = new NpgsqlCommand("SELECT count(*) FROM pg_roles WHERE rolname = @r", conn);
                exists.Parameters.AddWithValue("r", role);
                if ((long)(await exists.ExecuteScalarAsync(ct))! == 0) continue;
                await ExecAsync(conn, $"REVOKE ALL ON DATABASE {Q(database)} FROM {Q(role)}", ct);
            }
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { throw Diagnose(UpdateDbCodes.RollbackGrantsFailed, "RevokeRuntimePrivilegesAsync", ex); }
    }

    public async Task<IReadOnlyList<string>?> ReadMigrationNamesAsync(UpdateDbTarget target, CancellationToken ct)
    {
        var journal = await UpdateLiveFactsReader.ReadJournalAsync(AdminConnectionFor(target.LiveName), ct);
        return journal?.Select(j => j.Name).ToList();
    }
}
