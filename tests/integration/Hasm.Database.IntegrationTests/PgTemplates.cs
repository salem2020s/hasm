using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

public enum TemplateKind { System, Company }

/// <summary>
/// Template databases for the PostgreSQL suite (docs/CI-DESIGN-PG-TEMPLATE-DATABASE.md). Only the CREATE DATABASE statement of the product's own provisioning steps is replaced by a clone of a pre-built, migrated, BLANK
/// database; the product's migration runner, identity binding, REVOKE ... FROM PUBLIC, mapping check and registry updates still run on every clone. Nothing here is reachable from a product binary (test assembly only).
/// <para>
/// Rules held by this class: (1) no session is ever opened on a published template (the clone, the rename and the comment are done from the maintenance database; every content check runs on a raw CLONE); (2) the template
/// carries the disposable prefix and is created and dropped only through the guarded paths; (3) a template whose clone differs in catalog or seed content from a fully provisioned database is never used (the build fails
/// closed and every test of the process takes the full path, loudly); (4) <c>HASM_TEST_PG_TEMPLATES=0</c> restores the path of <c>main</c> exactly; (5) a failed clone leaves no database behind and the test takes the full path.
/// </para>
/// </summary>
internal static class PgTemplates
{
    public const string KillSwitchVar = "HASM_TEST_PG_TEMPLATES";
    /// <summary>The same switch under a name the local harness keeps: <c>scripts/test-pg/common.sh</c> unsets every <c>HASM_TEST_PG_*</c> variable before a run, so <see cref="KillSwitchVar"/> cannot reach tests started through <c>run-isolated.sh</c>.</summary>
    public const string KillSwitchLocalVar = "HASM_PG_TEMPLATES";
    public const string StrictVar = "HASM_TEST_PG_TEMPLATES_STRICT";
    /// <summary>Bumped when the build, the digest or the layout of the templates changes: it is part of the key.</summary>
    public const int FormatVersion = 1;
    public const string TemplatePrefix = PostgresTestEnvironment.DatabasePrefix + "tpl_";
    public const string BuildPrefix = PostgresTestEnvironment.DatabasePrefix + "tplb_";
    public const string VerifyPrefix = PostgresTestEnvironment.DatabasePrefix + "tplv_";
    private const int NsBuild = 0x48544231;   // "HTB1": build lock namespace (maintenance database); distinct from MigrationRunner's key and the company lock namespace 0x4850524F
    private const int NsLease = 0x48544C31;   // "HTL1": lease namespace
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
    private static readonly TimeSpan StampRefresh = TimeSpan.FromHours(1);

    public static bool Enabled => Environment.GetEnvironmentVariable(KillSwitchVar) != "0" && Environment.GetEnvironmentVariable(KillSwitchLocalVar) != "0";
    private static bool Strict => Environment.GetEnvironmentVariable(StrictVar) == "1";

    /// <summary>Test-only mutation seam for the proofs of the design (section 12.2); null in the committed code path, never set by a test.</summary>
    internal static Func<TemplateKind, string, string, Task>? BuildCorruption { get; set; }

    // ------------------------------------------------------------------------------------------ pure parts (unit-tested without a database)

    public static IReadOnlyList<MigrationScript> ScriptsOf(TemplateKind kind) => kind == TemplateKind.System ? MigrationScript.LoadEmbedded() : MigrationScript.LoadEmbeddedCompany();

    /// <summary>First 12 hex characters of SHA-256 over the ordered (version, name, checksum) list, the format version, the template kind and the server major version.</summary>
    public static string ComputeKey(TemplateKind kind, IReadOnlyList<MigrationScript> scripts, int serverMajor)
    {
        var sb = new StringBuilder().Append("fmt=").Append(FormatVersion).Append("|kind=").Append(kind).Append("|pg=").Append(serverMajor);
        foreach (var s in scripts.OrderBy(s => s.Version)) sb.Append('|').Append(s.Version).Append(':').Append(s.Name).Append(':').Append(s.Checksum);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant()[..12];
    }

    public static string TemplateName(TemplateKind kind, string key) => $"{TemplatePrefix}{(kind == TemplateKind.System ? "sys" : "co")}_{key}";
    public static string ReadyComment(TemplateKind kind, string key, DateTimeOffset stamp) => $"hasm-test-template/{kind}/{key}/ready/{stamp.ToUnixTimeSeconds()}";

    /// <summary>The stamp of a ready comment for exactly this kind and key, or null when the comment is not that marker.</summary>
    public static DateTimeOffset? ParseReady(string? comment, TemplateKind kind, string key)
    {
        var prefix = $"hasm-test-template/{kind}/{key}/ready/";
        if (comment is null || !comment.StartsWith(prefix, StringComparison.Ordinal)) return null;
        return long.TryParse(comment[prefix.Length..], out var unix) ? DateTimeOffset.FromUnixTimeSeconds(unix) : null;
    }

    private static int LeaseKey(string key) => unchecked((int)Convert.ToUInt32(key[..8], 16));

    // ------------------------------------------------------------------------------------------ the two hooks given to the product seams

    /// <summary>The hook for <c>SystemDatabaseInitializer.CreateFromTemplate</c> (null when templates are off).</summary>
    public static Func<string, CancellationToken, Task<bool>>? SystemHook(HasmDatabaseOptions options) =>
        Enabled ? (name, ct) => TryCloneAsync(TemplateKind.System, options, name, ct) : null;

    /// <summary>The hook for <c>CompanyProvisioner.CreateFromTemplate</c> (null when templates are off). The caller decides whether this company may be a clone (one per test).</summary>
    public static Func<string, CancellationToken, Task<bool>>? CompanyHook(HasmDatabaseOptions options) =>
        Enabled ? (name, ct) => TryCloneAsync(TemplateKind.Company, options, name, ct) : null;

    private sealed record Built(string Key, string Name);
    private static readonly ConcurrentDictionary<(TemplateKind, string), Lazy<Task<Built>>> Libraries = new();
    /// <summary>For the mutation proofs only (never called by a committed test): forgets the per-process result so the next use builds again.</summary>
    internal static void ResetForMutationProof() => Libraries.Clear();
    private static int warned;
    private static long clones, fallbacks;
    public static long CloneCount => Interlocked.Read(ref clones);
    public static long FallbackCount => Interlocked.Read(ref fallbacks);

    /// <summary>Null when the template of this kind is built and verified in this process; otherwise the reason it is not available (the build failed).</summary>
    public static async Task<string?> UnavailableReasonAsync(TemplateKind kind, HasmDatabaseOptions options)
    {
        if (!Enabled) return "templates are switched off (" + KillSwitchVar + "=0)";
        try { await Get(kind, options); return null; }
        catch (Exception ex) { return ex.GetType().Name + ": " + ex.Message; }
    }

    /// <summary>The ready, verified template name of this kind (builds and verifies it once per process). Throws when that is impossible.</summary>
    public static async Task<string> ReadyTemplateAsync(TemplateKind kind, HasmDatabaseOptions options) => (await Get(kind, options)).Name;

    private static Task<Built> Get(TemplateKind kind, HasmDatabaseOptions options) =>
        Libraries.GetOrAdd((kind, options.BuildMaintenanceConnectionString()), _ => new Lazy<Task<Built>>(() => Task.Run(() => BuildOrReuseAsync(kind, options)))).Value;

    private static async Task<bool> TryCloneAsync(TemplateKind kind, HasmDatabaseOptions options, string name, CancellationToken ct)
    {
        if (!name.StartsWith(PostgresTestEnvironment.DatabasePrefix, StringComparison.Ordinal)) throw new InvalidOperationException("Refusing to clone into a database that is not a test database.");
        Built template;
        try { template = await Get(kind, options); }
        catch (Exception ex)
        {
            Warn($"template {kind} unavailable, full path for this run: {ex.GetType().Name}: {ex.Message}");
            if (Strict) throw;
            Interlocked.Increment(ref fallbacks);
            return false;
        }
        try
        {
            await CloneAsync(options.BuildMaintenanceConnectionString(), template.Name, name, ct);
            Interlocked.Increment(ref clones);
            return true;
        }
        catch (PostgresException ex) when (SystemDatabaseInitializerConcurrent(ex)) { throw; }   // the product treats a concurrently created database as it always did
        catch (Exception ex) when (ex is PostgresException or NpgsqlException or TimeoutException)
        {
            try { await TestDatabaseDrop.ExecuteAsync(options.BuildMaintenanceConnectionString(), name, ifExists: true); } catch (Exception) { /* the full path creates it again or fails as today */ }
            Warn($"clone of {template.Name} failed, full path for this test: {ex.GetType().Name}: {ex.Message}");
            if (Strict) throw;
            Interlocked.Increment(ref fallbacks);
            return false;
        }
    }

    private static bool SystemDatabaseInitializerConcurrent(PostgresException ex) =>
        ex.SqlState == "42P04" || (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName == "pg_database_datname_index");

    private static void Warn(string text)
    {
        if (Interlocked.Increment(ref warned) <= 10) Console.Error.WriteLine("WARNING [pg-templates] " + text);
    }

    // ------------------------------------------------------------------------------------------ clone

    /// <summary>CREATE DATABASE ... TEMPLATE with a bounded retry for 55006 (a transient session on the source, for example an autovacuum worker). No provisioning step follows here (a raw clone).</summary>
    public static async Task CloneAsync(string maintenanceConnectionString, string template, string name, CancellationToken ct = default)
    {
        if (!name.StartsWith(PostgresTestEnvironment.DatabasePrefix, StringComparison.Ordinal) || !template.StartsWith(PostgresTestEnvironment.DatabasePrefix + "tpl", StringComparison.Ordinal))
            throw new InvalidOperationException("Refusing to clone: the names must carry the disposable prefix.");
        var q = new NpgsqlCommandBuilder();
        await using var conn = new NpgsqlConnection(maintenanceConnectionString);
        await conn.OpenAsync(ct);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var cmd = new NpgsqlCommand($"CREATE DATABASE {q.QuoteIdentifier(name)} TEMPLATE {q.QuoteIdentifier(template)} STRATEGY = WAL_LOG", conn);
                await cmd.ExecuteNonQueryAsync(ct);
                return;
            }
            catch (PostgresException ex) when (ex.SqlState == "55006" && attempt < 10)
            {
                await Task.Delay(300, ct);
            }
        }
    }

    // ------------------------------------------------------------------------------------------ build / reuse (once per process, serialised across processes)

    private static string NonPooled(string connectionString) => new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString;

    private static readonly SemaphoreSlim LeaseGate = new(1, 1);
    private static NpgsqlConnection? leaseConnection;

    /// <summary>The shared lease of a template key: held on a DEDICATED non-pooled connection to the maintenance database for the life of the process (a pooled connection would be reset, and a reset releases session locks).</summary>
    private static async Task<bool> TakeLeaseAsync(HasmDatabaseOptions options, string key)
    {
        await LeaseGate.WaitAsync();
        try
        {
            if (leaseConnection is null || leaseConnection.State != System.Data.ConnectionState.Open)
            {
                leaseConnection = new NpgsqlConnection(NonPooled(options.BuildMaintenanceConnectionString()));
                await leaseConnection.OpenAsync();
            }
            await using var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock_shared(@ns, @k)", leaseConnection);
            cmd.Parameters.AddWithValue("ns", NsLease); cmd.Parameters.AddWithValue("k", LeaseKey(key));
            return (bool)(await cmd.ExecuteScalarAsync())!;
        }
        finally { LeaseGate.Release(); }
    }

    private static async Task<Built> BuildOrReuseAsync(TemplateKind kind, HasmDatabaseOptions options)
    {
        var maintenance = NonPooled(options.BuildMaintenanceConnectionString());
        var q = new NpgsqlCommandBuilder();
        await using var conn = new NpgsqlConnection(maintenance);
        await conn.OpenAsync();
        var major = Convert.ToInt32(await ScalarAsync(conn, "SHOW server_version_num")) / 10000;
        if (major != 16) throw new InvalidOperationException($"Templates are only used on PostgreSQL 16 (server major {major}).");
        var scripts = ScriptsOf(kind);
        var key = ComputeKey(kind, scripts, major);
        var final = TemplateName(kind, key);

        await ExecAsync(conn, $"SELECT pg_advisory_lock({NsBuild}, 0)");                                   // build lock: released with the connection
        if (!await TakeLeaseAsync(options, key)) throw new InvalidOperationException("The template is being dropped by another process.");

        var comment = await ScalarAsync(conn, "SELECT shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = @n", ("n", final));
        var exists = await ScalarAsync(conn, "SELECT 1 FROM pg_database WHERE datname = @n", ("n", final)) is not null;
        if (exists)
        {
            var stamp = ParseReady(comment as string, kind, key) ?? throw new InvalidOperationException($"A database named {final} exists but is not a ready template of this key; refusing to use it.");
            await VerifyAsync(kind, options, final, scripts);                                                  // a template found from another process is verified again before its first clone here
            if (DateTimeOffset.UtcNow - stamp > StampRefresh)
                await ExecAsync(conn, $"COMMENT ON DATABASE {q.QuoteIdentifier(final)} IS '{ReadyComment(kind, key, DateTimeOffset.UtcNow)}'");
        }
        else
        {
            var tmp = BuildPrefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
            try
            {
                await ExecAsync(conn, $"CREATE DATABASE {q.QuoteIdentifier(tmp)}");
                await ExecAsync(conn, $"COMMENT ON DATABASE {q.QuoteIdentifier(tmp)} IS 'hasm-test-template-build/{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}'");
                await BuildContentAsync(kind, options, tmp, scripts);
                if (BuildCorruption is { } corrupt) await corrupt(kind, tmp, maintenance);                    // test-only mutation proof seam, always null otherwise
                await VerifyAsync(kind, options, tmp, scripts);                                                // content verification BEFORE publishing: a template that differs from a fully provisioned database is never published
                await ExecAsync(conn, $"COMMENT ON DATABASE {q.QuoteIdentifier(tmp)} IS '{ReadyComment(kind, key, DateTimeOffset.UtcNow)}'");
                await ExecAsync(conn, $"ALTER DATABASE {q.QuoteIdentifier(tmp)} WITH ALLOW_CONNECTIONS false");
                for (var attempt = 1; ; attempt++)
                {
                    try { await ExecAsync(conn, $"ALTER DATABASE {q.QuoteIdentifier(tmp)} RENAME TO {q.QuoteIdentifier(final)}"); break; }
                    catch (PostgresException ex) when (ex.SqlState == "55006" && attempt < 10) { await Task.Delay(300); }
                }
            }
            catch
            {
                try { await TestDatabaseDrop.ExecuteAsync(conn, tmp, ifExists: true); } catch (Exception) { /* a leftover build database is dropped by age */ }
                throw;
            }
        }
        await SweepOldAsync(conn, maintenance, key);
        return new Built(key, final);
    }

    /// <summary>Runs the REAL product step on the build database: the system initialiser, or the company migration runner on an empty database (before any identity is bound).</summary>
    private static async Task BuildContentAsync(TemplateKind kind, HasmDatabaseOptions options, string db, IReadOnlyList<MigrationScript> scripts)
    {
        if (kind == TemplateKind.System)
        {
            var o = WithSystemDatabase(options, db);
            // The database exists (created above, empty): the initialiser finds it and runs the same migration runner and checks as on a fresh database.
            var r = await new SystemDatabaseInitializer(o).InitializeAsync();
            NpgsqlConnection.ClearPool(new NpgsqlConnection(o.BuildSystemConnectionString(admin: true)));          // no pooled session may remain on the build database (the rename needs none)
            if (r.AlreadyApplied != 0 || r.AppliedMigrations.Count != scripts.Count) throw new InvalidOperationException("The system template build applied an unexpected number of migrations.");
            return;
        }
        var cs = NonPooled(options.BuildCompanyAdminConnectionString(db));
        var result = await new MigrationRunner(cs) { AllowSuperuser = options.AllowSuperuserMigrationAccount }.ApplyAsync(scripts);
        if (result.Applied.Count != scripts.Count || result.AlreadyApplied != 0) throw new InvalidOperationException("The company template build applied an unexpected number of migrations.");
        await MigrationRunner.EnsureNoSwitchedOffAsync(cs);
    }

    internal static HasmDatabaseOptions WithSystemDatabase(HasmDatabaseOptions o, string systemDatabase) => new()
    {
        Host = o.Host, Port = o.Port, SystemDatabaseName = systemDatabase, Username = o.Username, Password = o.Password, AdminUsername = o.AdminUsername, AdminPassword = o.AdminPassword,
        MaintenanceDatabase = o.MaintenanceDatabase, SslMode = o.SslMode, AllowInsecureTransport = o.AllowInsecureTransport,
    };

    // ------------------------------------------------------------------------------------------ build-time content verification (on raw clones, never on the template)

    /// <summary>
    /// Clones the published template into a scratch database, provisions a second scratch database through the product's own steps (system: the full initialiser; company: CREATE DATABASE and the migration runner, which is
    /// everything the full path does before the identity bind and the ACL step), and compares ONLY the catalog digest and the seed digests (minus the registered per-database generated values). The database-level facts
    /// and the identity table differ by design and are asserted separately by the canary on their own terms.
    /// </summary>
    private static async Task VerifyAsync(TemplateKind kind, HasmDatabaseOptions options, string template, IReadOnlyList<MigrationScript> scripts)
    {
        var maintenance = options.BuildMaintenanceConnectionString();
        var scratchClone = VerifyPrefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        var scratchFull = VerifyPrefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        try
        {
            await CloneAsync(maintenance, template, scratchClone);
            string fullConnection;
            if (kind == TemplateKind.System)
            {
                var o = WithSystemDatabase(options, scratchFull);
                await new SystemDatabaseInitializer(o).InitializeAsync();
                fullConnection = o.BuildSystemConnectionString(admin: true);
            }
            else
            {
                await using (var c = new NpgsqlConnection(maintenance))
                {
                    await c.OpenAsync();
                    await ExecAsync(c, $"CREATE DATABASE {new NpgsqlCommandBuilder().QuoteIdentifier(scratchFull)}");
                }
                fullConnection = options.BuildCompanyAdminConnectionString(scratchFull);
                await new MigrationRunner(fullConnection) { AllowSuperuser = options.AllowSuperuserMigrationAccount }.ApplyAsync(scripts);
            }
            var cloneConnection = kind == TemplateKind.System ? WithSystemDatabase(options, scratchClone).BuildSystemConnectionString(admin: true) : options.BuildCompanyAdminConnectionString(scratchClone);
            var diff = await PgCatalogDigest.DifferenceAsync(kind, cloneConnection, fullConnection);
            NpgsqlConnection.ClearPool(new NpgsqlConnection(fullConnection)); NpgsqlConnection.ClearPool(new NpgsqlConnection(cloneConnection));
            if (diff is not null) throw new TemplateContentMismatchException($"The {kind} template {template} differs from a fully provisioned database: {diff}");
        }
        finally
        {
            foreach (var db in new[] { scratchClone, scratchFull })
                try { await TestDatabaseDrop.ExecuteAsync(maintenance, db, ifExists: true); } catch (Exception) { /* dropped by age */ }
        }
    }

    // ------------------------------------------------------------------------------------------ age rule (never dropped because of an older key)

    private static async Task SweepOldAsync(NpgsqlConnection conn, string maintenance, string currentKey)
    {
        var names = new List<(string Name, string? Comment)>();
        await using (var cmd = new NpgsqlCommand("SELECT datname, shobj_description(oid, 'pg_database') FROM pg_database WHERE datname LIKE 'hasm\\_test\\_tpl%'", conn))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) names.Add((r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1)));
        foreach (var (name, comment) in names)
        {
            if (name.EndsWith("_" + currentKey, StringComparison.Ordinal)) continue;
            var stamp = StampOf(comment);
            if (stamp is null || DateTimeOffset.UtcNow - stamp.Value <= MaxAge) continue;
            if (name.StartsWith(TemplatePrefix, StringComparison.Ordinal))
            {
                var key = name[^12..];
                // exclusive lease: only when no process holds the template (the shared lease of every user blocks this)
                await using var probe = new NpgsqlConnection(maintenance);
                await probe.OpenAsync();
                if (!(bool)(await ScalarAsync(probe, $"SELECT pg_try_advisory_lock({NsLease}, {LeaseKey(key)})"))!) continue;
                try { await TestDatabaseDrop.ExecuteAsync(conn, name, ifExists: true); } catch (Exception) { /* best effort */ }
            }
            else if (name.StartsWith(BuildPrefix, StringComparison.Ordinal) || name.StartsWith(VerifyPrefix, StringComparison.Ordinal))
                try { await TestDatabaseDrop.ExecuteAsync(conn, name, ifExists: true); } catch (Exception) { /* best effort */ }
        }
    }

    private static DateTimeOffset? StampOf(string? comment)
    {
        if (comment is null) return null;
        var last = comment[(comment.LastIndexOf('/') + 1)..];
        return long.TryParse(last, out var unix) && (comment.StartsWith("hasm-test-template", StringComparison.Ordinal)) ? DateTimeOffset.FromUnixTimeSeconds(unix) : null;
    }

    private static async Task ExecAsync(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<object?> ScalarAsync(NpgsqlConnection conn, string sql, params (string, object)[] ps)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (n, v) in ps) cmd.Parameters.AddWithValue(n, v);
        var v2 = await cmd.ExecuteScalarAsync();
        return v2 is DBNull ? null : v2;
    }
}

/// <summary>A published template differs in content from a fully provisioned database: the template is never used.</summary>
public sealed class TemplateContentMismatchException(string message) : Exception(message);
