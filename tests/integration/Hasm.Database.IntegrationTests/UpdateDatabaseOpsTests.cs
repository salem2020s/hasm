using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.Updates;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 4.4 CT-1 on the isolated, role-capable cluster (D-175 steps 2 to 10, D-176): the real <see cref="NpgsqlUpdateDatabaseOps"/> with REAL runtime roles, a system database and two company databases. Quiesce (NOLOGIN refuses a login, the
/// update lock is exclusive), the copies and their grant equality (M4: a missing table ACL, CONNECT right, connection limit or setting is detected), the rename-switch rollback of a failure at each migration and at the role comparison (identical grants
/// by catalog comparison, data intact, runtime logins work again, retained databases sealed), no audit write between the copies and the outcome (the system audit stream still verifies), and a successful update with sealed copies. The migration is a
/// test double that creates a marker table: the real migrator is a process of the NEW tool (unit-tested separately). Copies and retained databases are dropped by the test itself (their names carry the update id, not the disposable prefix).
/// </summary>
[Collection(NonPrefixedDatabaseCollection.Name)]
public class UpdateDatabaseOpsTests : CompanyRuntimeTestBase
{
    protected override bool RolesRequired => true;

    private const string SysRolePassword = "Sys-Runtime-Pass-1";
    private string sysRole = "";
    private readonly List<string> toDrop = [];

    private sealed class Fixture
    {
        public required CompanyRecord C1, C2; public required HasmDatabaseOptions Ops; public required NpgsqlUpdateDatabaseOps Db;
        public required IReadOnlyList<UpdateDbTarget> Targets; public required Dictionary<string, IReadOnlyList<string>> Facts; public required IReadOnlyList<RoleFacts> Roles;
    }

    private static string RoleAdmin => Environment.GetEnvironmentVariable(PostgresRoleTestEnvironment.RoleAdminConnectionVar)!;

    private async Task RoleAdminExec(string sql)
    {
        await using var conn = new NpgsqlConnection(RoleAdmin);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<Fixture> Arrange()
    {
        await StartCompanies();
        sysRole = "hasm_test_sysrt_" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
        await RoleAdminExec($"CREATE ROLE {sysRole} LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT CONNECTION LIMIT 9 PASSWORD '{SysRolePassword}'");
        // GRANT ON DATABASE needs the database OWNER (the database administrator account, which created the system database); the role-administration account has CREATEROLE only and gets 42501 (hosted CI finding)
        await using (var admin = new NpgsqlConnection(Options.BuildMaintenanceConnectionString()))
        {
            await admin.OpenAsync();
            await using var grant = new NpgsqlCommand($"GRANT CONNECT ON DATABASE {Options.SystemDatabaseName} TO {sysRole}", admin);
            await grant.ExecuteNonQueryAsync();
        }
        var c1 = await ReadyCompany(); var c2 = await ReadyCompany();
        foreach (var c in new[] { c1, c2 }) await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(c.Id);
        // a probe table with data and an explicit grant in every database
        await InCompany(c1.PhysicalDatabaseName, $"CREATE TABLE public.ct1_probe (v int); INSERT INTO public.ct1_probe VALUES (42); GRANT SELECT ON public.ct1_probe TO {RoleOf(c1)}");
        await InCompany(c2.PhysicalDatabaseName, $"CREATE TABLE public.ct1_probe (v int); INSERT INTO public.ct1_probe VALUES (42); GRANT SELECT ON public.ct1_probe TO {RoleOf(c2)}");
        await using (var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true)))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"CREATE TABLE public.ct1_probe (v int); INSERT INTO public.ct1_probe VALUES (42); GRANT SELECT ON public.ct1_probe TO {sysRole}", conn);
            await cmd.ExecuteNonQueryAsync();
        }
        var roleAdmin = new NpgsqlConnectionStringBuilder(RoleAdmin);
        var ops = new HasmDatabaseOptions
        {
            Host = Options.Host, Port = Options.Port, SystemDatabaseName = Options.SystemDatabaseName, Username = sysRole, Password = SysRolePassword,
            AdminUsername = Options.AdminUsername, AdminPassword = Options.AdminPassword, MaintenanceDatabase = Options.MaintenanceDatabase, SslMode = Options.SslMode, AllowInsecureTransport = true,
            RoleAdminUsername = roleAdmin.Username, RoleAdminPassword = roleAdmin.Password, CompanyCredentialDirectory = CredentialDirectory,
        };
        var db = new NpgsqlUpdateDatabaseOps(ops, new CompanyRegistry(ops.BuildSystemConnectionString(admin: true)), new PgBackupTool(ops));
        var targets = await db.ListTargetsAsync(default);
        var facts = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var t in targets) facts[t.Tag] = await db.ReadGrantFactsAsync(t.LiveName, default);
        return new Fixture { C1 = c1, C2 = c2, Ops = ops, Db = db, Targets = targets, Facts = facts, Roles = await db.ReadRolesAsync(targets, default) };
    }

    public override async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        if (Options is not null)
        {
            await using var conn = new NpgsqlConnection(Options.BuildMaintenanceConnectionString());
            await conn.OpenAsync();
            foreach (var name in toDrop.Distinct()) { try { await DatabaseDropFor(conn, name); } catch (PostgresException) { /* reported by the leftover check of the cluster */ } }
        }
        await base.DisposeAsync();
        if (sysRole.Length > 0) { try { await RoleAdminExec($"DROP ROLE IF EXISTS {sysRole}"); } catch (PostgresException) { } }
    }

    private static async Task DatabaseDropFor(NpgsqlConnection maintenance, string name)
    {
        if (!name.StartsWith("hupd", StringComparison.Ordinal)) throw new InvalidOperationException("Refusing to drop a database that is not an update copy.");
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS {new NpgsqlCommandBuilder().QuoteIdentifier(name)} WITH (FORCE)", maintenance);
        await cmd.ExecuteNonQueryAsync();
    }

    private void Track(string updateId, Fixture f) { foreach (var t in f.Targets) { toDrop.Add(UpdateDbNaming.CopyName(updateId, t.LiveName)); toDrop.Add(UpdateDbNaming.RetainedName(updateId, t.LiveName)); } }

    private sealed class MarkerMigrator(Fixture f) : IUpdateMigrator
    {
        public string? FailTag; public string? FlipLoginForTag; public readonly List<string> Order = [];
        public async Task MigrateAsync(UpdateRunContext context, UpdateDbTarget target, CancellationToken ct)
        {
            Order.Add(target.Tag);
            await using (var conn = new NpgsqlConnection(target.Kind == UpdateTargetKind.System ? f.Ops.BuildSystemConnectionString(admin: true) : f.Ops.BuildCompanyAdminConnectionString(target.LiveName)))
            {
                await conn.OpenAsync(ct);
                await using var cmd = new NpgsqlCommand("CREATE TABLE public.ct1_migrated (v int)", conn);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            if (FlipLoginForTag == target.Tag)
            {
                await using var conn = new NpgsqlConnection(RoleAdmin);
                await conn.OpenAsync(ct);
                await using var cmd = new NpgsqlCommand($"ALTER ROLE {target.RuntimeRole} LOGIN", conn);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            if (FailTag == target.Tag) throw new UpdateApplyException(UpdateDbCodes.MigrationFailed);
        }
    }

    private sealed class NoProofs : IUpdateHealthProofs
    {
        public Task<UpdateHealthProof> CatalogPrivilegesAsync(UpdateRunContext context, IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct) => Task.FromResult(UpdateHealthProof.Pass);
        public Task<UpdateHealthProof> AuditHeadsAsync(UpdateRunContext context, IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct) => Task.FromResult(UpdateHealthProof.Pass);
        public Task<UpdateHealthProof> KeyIdsAsync(IReadOnlyList<UpdateDbTarget> targets, CancellationToken ct) => Task.FromResult(UpdateHealthProof.Pass);
        public Task<UpdateHealthProof> NewBinaryHealthAsync(UpdateRunContext context, CancellationToken ct) => Task.FromResult(UpdateHealthProof.Pass);
    }

    private sealed class NoFacts : IUpdatePreflightFacts
    {
        public Task<IReadOnlyList<LiveDatabaseFacts>> ReadLiveFactsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<AdminPrivilegeFacts?> ReadAdminPrivilegesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<RoleFacts>?> ReadRuntimeRolesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<DatabaseSize>?> ReadDatabaseSizesAsync(CancellationToken ct) => throw new NotSupportedException();
        public long? PayloadBytes(UpdateManifest manifest) => throw new NotSupportedException();
        public long? FreeBytes(string directory) => throw new NotSupportedException();
    }

    private sealed class NoLocks : IUpdateWindowLocks
    {
        private sealed class L(UpdateWindowLockKind k) : IUpdateWindowLock { public UpdateWindowLockKind Kind => k; public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
        public Task<IUpdateWindowLock?> TryAcquireAsync(UpdateWindowLockKind kind, CancellationToken ct) => Task.FromResult<IUpdateWindowLock?>(new L(kind));
    }

    private sealed class Gate : IUpdateApprovalGate { public Task<string?> ClaimAsync(UpdateApprovalContext context, CancellationToken ct) => Task.FromResult<string?>(null); }
    private sealed class Backup : IUpdatePreUpdateBackup { public Task<string> RunAsync(CancellationToken ct) => Task.FromResult("run-1"); }
    private sealed class Healthy(bool ok) : IUpdateHealthCheck { public Task<bool> CheckAsync(UpdateRunContext c, CancellationToken ct) => Task.FromResult(ok); }

    private sealed record Run(UpdateRunResult Result, string Id, string State, UpdateApplyJournal Journal);

    private async Task<Run> RunUpdate(Fixture f, MarkerMigrator migrator, bool healthy = true)
    {
        var id = Guid.NewGuid().ToString("N");
        Track(id, f);
        var state = Path.Combine(Path.GetTempPath(), "hasm-ct1-" + id);
        var audit = new SystemStreamUpdateAuditWriter(f.Ops.BuildSystemConnectionString(admin: true), Audit);
        var ports = await UpdateDatabasePorts.CreateAsync(f.Db, migrator, new Backup(), audit, new Gate(), new UpdateWindowLockHolder(new NoLocks()), new NoFacts(), new UpdateTrialPorts(null!, null!, null!), new NoProofs());
        // the database part of the plan (no package is staged here: the file steps have their own tests)
        IReadOnlyList<IUpdateStep> plan = [.. ports.Quiesce, .. ports.Copies, .. ports.Migrate, UpdateFileSteps.HealthCheck(new Healthy(healthy)), UpdateFileSteps.PointOfNoReturn(ports.OnApplied), .. ports.Reopen!];
        var journal = new UpdateApplyJournal(state);
        var ctx = new UpdateRunContext(id, state, state, "", new UpdateTrust(1, []), null, "win-x64", "1.1.0");
        var result = await new UpdateApplyEngine(journal, plan).RunAsync(ctx);
        return new Run(result, id, state, journal);
    }

    private async Task<bool> DatabaseHasTable(string database, string table)
    {
        var cs = database == Options.SystemDatabaseName ? Options.BuildSystemConnectionString(admin: true) : Options.BuildCompanyAdminConnectionString(database);
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = @t", conn);
        cmd.Parameters.AddWithValue("t", table);
        return (long)(await cmd.ExecuteScalarAsync())! == 1;
    }

    private async Task<int> ProbeAsRuntimeRole(string connectionString)
    {
        await using var conn = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT v FROM public.ct1_probe", conn);
        return (int)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<string> CompanyRuntimeConnection(CompanyRecord c)
    {
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(c.Id))!;
        return Configured().BuildCompanyRuntimeConnectionString(c.PhysicalDatabaseName, credential.Username, credential.Password);
    }

    private async Task AssertRestoredAsync(Fixture f, Run run, bool expectRetained)
    {
        foreach (var t in f.Targets)
        {
            Assert.False(await f.Db.DatabaseExistsAsync(UpdateDbNaming.CopyName(run.Id, t.LiveName), default), "a copy name is left behind: " + t.Tag);
            Assert.False(await DatabaseHasTable(t.LiveName, "ct1_migrated"), "the live database still carries the migration: " + t.Tag);
            Assert.True(await DatabaseHasTable(t.LiveName, "ct1_probe"));
            Assert.Equal(f.Facts[t.Tag], await f.Db.ReadGrantFactsAsync(t.LiveName, default));        // identical grants, owners, ACLs, limits and settings by catalog comparison
        }
        Assert.True(UpdateRoleSnapshotCheck.Compare(f.Roles, await f.Db.ReadRolesAsync(f.Targets, default)).Ok);       // attributes, memberships and limits as before
        // the runtime roles can log in again and read their data
        Assert.Equal(42, await ProbeAsRuntimeRole(await CompanyRuntimeConnection(f.C1)));
        Assert.Equal(42, await ProbeAsRuntimeRole(await CompanyRuntimeConnection(f.C2)));
        Assert.Equal(42, await ProbeAsRuntimeRole(f.Ops.BuildSystemConnectionString()));
        // the retained failed databases are sealed
        foreach (var t in f.Targets.Where(t => run.Journal.Observe().IntentSteps.Contains(UpdateDatabaseSteps.MigratePrefix + t.Tag)))
        {
            var retained = UpdateDbNaming.RetainedName(run.Id, t.LiveName);
            Assert.Equal(expectRetained, await f.Db.DatabaseExistsAsync(retained, default));
            if (!expectRetained) continue;
            await using var conn = new NpgsqlConnection(Options.BuildMaintenanceConnectionString());
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("SELECT d.datallowconn, has_database_privilege(@r, d.oid, 'CONNECT') FROM pg_database d WHERE d.datname = @n", conn);
            cmd.Parameters.AddWithValue("r", t.RuntimeRole!); cmd.Parameters.AddWithValue("n", retained);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.False(r.GetBoolean(0)); Assert.False(r.GetBoolean(1));
        }
    }

    private async Task AssertAuditStreamIntact(int expectedUpdateEvents)
    {
        var report = await new AuditVerifier(Options.BuildSystemConnectionString(admin: true), AuditKeys, AuditCheckpoints).VerifyAsync(AuditStream.System);
        Assert.True(report.Verdict == AuditVerdict.Verified, $"{report.Verdict}: {string.Join(", ", report.Findings.Select(x => $"{x.Code}@{x.Seq}"))}");   // no audit_stream_truncated after the rename-back
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {AuditTableMap.System.Table} WHERE {AuditTableMap.System.EventType} BETWEEN 2030 AND 2039", conn);
        Assert.Equal((long)expectedUpdateEvents, (long)(await cmd.ExecuteScalarAsync())!);
    }

    // ------------------------------------------------------------------ tests

    [PostgresRoleFact]
    public async Task Quiesce_blocks_the_runtime_logins_the_roles_come_back_exactly_and_the_update_lock_is_exclusive()
    {
        var f = await Arrange();
        Assert.Equal(3, f.Targets.Count);
        Assert.Equal(f.Targets.Select(t => t.RuntimeRole).Order(), f.Roles.Select(r => r.Name).Order());
        var runtime = await CompanyRuntimeConnection(f.C1);
        await using (var other = new NpgsqlUpdateDatabaseOps(f.Ops, new CompanyRegistry(f.Ops.BuildSystemConnectionString(admin: true)), new PgBackupTool(f.Ops)))
        {
            await f.Db.AcquireExclusiveLockAsync(default);
            var busy = await Assert.ThrowsAsync<UpdateApplyException>(() => other.AcquireExclusiveLockAsync(default));
            Assert.Equal(UpdateDbCodes.UpdateLockBusy, busy.Code);
            await f.Db.ReleaseExclusiveLockAsync(default);
            await other.AcquireExclusiveLockAsync(default);                                  // released: another process may take it
        }
        foreach (var r in f.Roles) await f.Db.SetRoleLoginAsync(r.Name, false, r.ConnectionLimit, default);
        await Assert.ThrowsAnyAsync<PostgresException>(() => ProbeAsRuntimeRole(runtime));    // NOLOGIN: the login is refused
        Assert.Equal(0, await f.Db.CountRoleSessionsAsync(f.Roles.Select(r => r.Name).ToList(), default));
        foreach (var r in f.Roles) await f.Db.SetRoleLoginAsync(r.Name, r.CanLogin, r.ConnectionLimit, default);
        Assert.True(UpdateRoleSnapshotCheck.Compare(f.Roles, await f.Db.ReadRolesAsync(f.Targets, default)).Ok);
        Assert.Equal(42, await ProbeAsRuntimeRole(runtime));
    }

    [PostgresRoleFact]
    public async Task A_company_copy_has_the_live_grants_only_after_the_properties_are_applied_and_the_comparison_detects_each_difference()
    {
        var f = await Arrange();
        var t = f.Targets[1];
        var id = Guid.NewGuid().ToString("N"); Track(id, f);
        var copy = UpdateDbNaming.CopyName(id, t.LiveName);
        await f.Db.CreateCopyAsync(t, copy, default);
        await f.Db.MarkOwnedByUpdateAsync(copy, id, default);
        Assert.True(await f.Db.IsOwnedByUpdateAsync(copy, id, default));
        Assert.False(await f.Db.IsOwnedByUpdateAsync(copy, Guid.NewGuid().ToString("N"), default));
        Assert.NotEqual(f.Facts[t.Tag], await f.Db.ReadGrantFactsAsync(copy, default));       // a TEMPLATE copy does not carry the database ACL: the runtime role has no CONNECT right yet (M4)
        await f.Db.ApplyDatabasePropertiesAsync(t.LiveName, copy, default);
        Assert.Equal(f.Facts[t.Tag], await f.Db.ReadGrantFactsAsync(copy, default));
        var baseline = await f.Db.ReadGrantFactsAsync(copy, default);
        // every kind of difference the comparison must see
        await InCompany(copy, $"REVOKE SELECT ON public.ct1_probe FROM {t.RuntimeRole}");                                     // a missing table ACL
        Assert.NotEqual(baseline, await f.Db.ReadGrantFactsAsync(copy, default));
        await InCompany(copy, $"GRANT SELECT ON public.ct1_probe TO {t.RuntimeRole}");
        Assert.Equal(baseline, await f.Db.ReadGrantFactsAsync(copy, default));
        foreach (var sql in new[]
        {
            $"REVOKE CONNECT ON DATABASE {copy} FROM {t.RuntimeRole}",                // a missing connect right
            $"ALTER DATABASE {copy} CONNECTION LIMIT 3",                               // a different connection limit
            $"ALTER DATABASE {copy} SET statement_timeout = '7s'",                     // a different per-database setting
        })
        {
            await using (var conn = new NpgsqlConnection(Options.BuildMaintenanceConnectionString()))
            {
                await conn.OpenAsync();
                await using var cmd = new NpgsqlCommand(sql, conn);
                await cmd.ExecuteNonQueryAsync();
            }
            Assert.NotEqual(baseline, await f.Db.ReadGrantFactsAsync(copy, default));
            await f.Db.ApplyDatabasePropertiesAsync(t.LiveName, copy, default);                  // re-applying from live repairs the connect right and the limit
            await using var reset = new NpgsqlConnection(Options.BuildMaintenanceConnectionString());
            await reset.OpenAsync();
            await using var undo = new NpgsqlCommand($"ALTER DATABASE {copy} RESET statement_timeout", reset);
            await undo.ExecuteNonQueryAsync();
            Assert.Equal(baseline, await f.Db.ReadGrantFactsAsync(copy, default));
        }
        await f.Db.DropDatabaseAsync(copy, default);
        Assert.False(await f.Db.DatabaseExistsAsync(copy, default));
    }

    [PostgresRoleFact]
    public async Task A_failed_migration_on_the_second_company_rolls_everything_back_by_rename_with_identical_grants_and_an_intact_audit_stream()
    {
        var f = await Arrange();
        var migrator = new MarkerMigrator(f) { FailTag = f.Targets[2].Tag };
        var run = await RunUpdate(f, migrator);
        Assert.Equal(UpdateRunResult.RolledBack, run.Result);
        Assert.Equal(UpdateDbCodes.MigrationFailed, run.Journal.Observe().FailureCode);
        Assert.Equal([f.Targets[0].Tag, f.Targets[1].Tag, f.Targets[2].Tag], migrator.Order);
        await AssertRestoredAsync(f, run, expectRetained: true);
        await AssertAuditStreamIntact(expectedUpdateEvents: 1);             // UpdateStarted only: nothing is written between the copies and the outcome, so the restored copy matches its checkpoints
    }

    [PostgresRoleFact]
    public async Task A_failure_at_each_other_step_rolls_back_to_the_old_databases_and_the_update_can_then_be_applied()
    {
        var f = await Arrange();
        // failure of the SYSTEM migration (the first one), of the role comparison, and of the health check, one after the other on the same installation: each rollback leaves the installation as it was
        var cases = new List<(string Name, MarkerMigrator Migrator, bool Healthy, string Code)>
        {
            ("system migration", new MarkerMigrator(f) { FailTag = f.Targets[0].Tag }, true, UpdateDbCodes.MigrationFailed),
            ("role changed by the migration", new MarkerMigrator(f) { FlipLoginForTag = f.Targets[1].Tag }, true, UpdateDbCodes.RoleChangedByUpdate),
            ("health check", new MarkerMigrator(f), false, "health_check_failed"),
        };
        var events = 0;
        foreach (var (name, migrator, healthy, code) in cases)
        {
            var run = await RunUpdate(f, migrator, healthy);
            Assert.True(run.Result == UpdateRunResult.RolledBack, $"{name}: {run.Result}");
            Assert.Equal(code, run.Journal.Observe().FailureCode);
            await AssertRestoredAsync(f, run, expectRetained: true);
            events++;
        }
        await AssertAuditStreamIntact(expectedUpdateEvents: events);
        // the installation is intact: a clean update now applies, seals the pre-update copies and reopens
        var clean = new MarkerMigrator(f);
        var applied = await RunUpdate(f, clean);
        Assert.Equal(UpdateRunResult.Applied, applied.Result);
        foreach (var t in f.Targets)
        {
            Assert.True(await DatabaseHasTable(t.LiveName, "ct1_migrated"));
            var copy = UpdateDbNaming.CopyName(applied.Id, t.LiveName);
            Assert.True(await f.Db.DatabaseExistsAsync(copy, default));
            await using var conn = new NpgsqlConnection(Options.BuildMaintenanceConnectionString());
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("SELECT d.datallowconn, has_database_privilege(@r, d.oid, 'CONNECT') FROM pg_database d WHERE d.datname = @n", conn);
            cmd.Parameters.AddWithValue("r", t.RuntimeRole!); cmd.Parameters.AddWithValue("n", copy);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.False(r.GetBoolean(0)); Assert.False(r.GetBoolean(1));
        }
        Assert.True(UpdateRoleSnapshotCheck.Compare(f.Roles, await f.Db.ReadRolesAsync(f.Targets, default)).Ok);
        Assert.Equal(42, await ProbeAsRuntimeRole(await CompanyRuntimeConnection(f.C1)));
        await AssertAuditStreamIntact(expectedUpdateEvents: events + 2);             // UpdateStarted and UpdateApplied of the clean update
    }
}
