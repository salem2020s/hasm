using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.Updates;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LB-1 (a), D-173 check 4 and the check-6 role comparison on the isolated role-capable cluster: the trial migration runs on STREAMED (<c>pg_dump | pg_restore</c>) disposable copies; the live databases are only read (an open session on a live
/// database SURVIVES the trial, no ALLOW_CONNECTIONS change), the trial copies are dropped on success and on failure, and a role changed by the migration is refused. The migration is a test double that creates a marker table.
/// </summary>
[Collection(NonPrefixedDatabaseCollection.Name)]
public class UpdateTrialMigrationDatabaseTests : CompanyRuntimeTestBase
{
    protected override bool RolesRequired => true;
    private const string SysRolePassword = "Sys-Runtime-Pass-2";
    private string sysRole = "";
    private readonly List<string> toDrop = [];
    private static string RoleAdmin => Environment.GetEnvironmentVariable(PostgresRoleTestEnvironment.RoleAdminConnectionVar)!;

    private async Task RoleAdminExec(string sql)
    {
        await using var conn = new NpgsqlConnection(RoleAdmin);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private sealed class Rig
    {
        public required HasmDatabaseOptions Ops; public required NpgsqlUpdateDatabaseOps Db; public required PgBackupTool Tool;
        public required IReadOnlyList<UpdateDbTarget> Targets; public required CompanyRecord C1;
    }

    private async Task<Rig> Arrange()
    {
        await StartCompanies();
        sysRole = "hasm_test_sysrt_" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
        await RoleAdminExec($"CREATE ROLE {sysRole} LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT CONNECTION LIMIT 9 PASSWORD '{SysRolePassword}'");
        await using (var admin = new NpgsqlConnection(Options.BuildMaintenanceConnectionString()))
        {
            await admin.OpenAsync();
            await using var grant = new NpgsqlCommand($"GRANT CONNECT ON DATABASE {Options.SystemDatabaseName} TO {sysRole}", admin);
            await grant.ExecuteNonQueryAsync();
        }
        var c1 = await ReadyCompany();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(c1.Id);
        await InCompany(c1.PhysicalDatabaseName, $"CREATE TABLE public.lb1_probe (v int); INSERT INTO public.lb1_probe VALUES (7); GRANT SELECT ON public.lb1_probe TO {RoleOf(c1)}");
        var roleAdmin = new NpgsqlConnectionStringBuilder(RoleAdmin);
        var ops = new HasmDatabaseOptions
        {
            Host = Options.Host, Port = Options.Port, SystemDatabaseName = Options.SystemDatabaseName, Username = sysRole, Password = SysRolePassword,
            AdminUsername = Options.AdminUsername, AdminPassword = Options.AdminPassword, MaintenanceDatabase = Options.MaintenanceDatabase, SslMode = Options.SslMode, AllowInsecureTransport = true,
            RoleAdminUsername = roleAdmin.Username, RoleAdminPassword = roleAdmin.Password, CompanyCredentialDirectory = CredentialDirectory,
        };
        var tool = new PgBackupTool(ops);
        var db = new NpgsqlUpdateDatabaseOps(ops, new CompanyRegistry(ops.BuildSystemConnectionString(admin: true)), tool);
        return new Rig { Ops = ops, Db = db, Tool = tool, Targets = await db.ListTargetsAsync(default), C1 = c1 };
    }

    public override async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        if (Options is not null)
        {
            await using var conn = new NpgsqlConnection(Options.BuildMaintenanceConnectionString());
            await conn.OpenAsync();
            foreach (var name in toDrop.Distinct())
            {
                if (!name.StartsWith("hupd", StringComparison.Ordinal)) continue;
                try { await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS {new NpgsqlCommandBuilder().QuoteIdentifier(name)} WITH (FORCE)", conn); await cmd.ExecuteNonQueryAsync(); } catch (PostgresException) { }
            }
        }
        await base.DisposeAsync();
        if (sysRole.Length > 0) { try { await RoleAdminExec($"DROP ROLE IF EXISTS {sysRole}"); } catch (PostgresException) { } }
    }

    private sealed class MarkerMigrator(Rig r) : IUpdateTrialMigrator
    {
        public string? FailTag, FlipLoginForTag; public readonly List<string> Names = [];
        public async Task MigrateTrialAsync(UpdateRunContext context, UpdateDbTarget target, string trialDatabase, CancellationToken ct)
        {
            Names.Add(trialDatabase);
            await using (var conn = new NpgsqlConnection(r.Ops.BuildCompanyAdminConnectionString(trialDatabase)))
            {
                await conn.OpenAsync(ct);
                await using var cmd = new NpgsqlCommand("CREATE TABLE public.lb1_migrated (v int)", conn);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            if (FlipLoginForTag == target.Tag)
            {
                await using var conn = new NpgsqlConnection(RoleAdmin);
                await conn.OpenAsync(ct);
                await using var cmd = new NpgsqlCommand($"ALTER ROLE {r.Targets.First(t => t.Tag == target.Tag).RuntimeRole} CONNECTION LIMIT 77", conn);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            if (FailTag == target.Tag) throw new UpdateApplyException(UpdateDbCodes.MigrationFailed);
        }
    }

    /// <summary>The unit tests cover the proofs (they need the signed manifest); here only the copy, migration and drop paths are exercised.</summary>
    private sealed class PassProofs : IUpdateTrialProofs
    {
        public Task<string?> SchemaGateAsync(UpdateRunContext c, UpdateDbTarget t, string trial, CancellationToken ct) => Task.FromResult<string?>(null);
        public Task<string?> AuditVerifyAsync(UpdateRunContext c, UpdateDbTarget t, string trial, CancellationToken ct) => Task.FromResult<string?>(null);
    }

    private UpdateRunContext Ctx(string id) => new(id, "/state", "/inst", "", new UpdateTrust(1, []), null, "linux-x64", "1.0.0");

    private async Task<bool> Exists(Rig r, string name) => await r.Db.DatabaseExistsAsync(name, default);

    private void Track(string id, Rig r) { foreach (var t in r.Targets) toDrop.Add(UpdateDbNaming.TrialName(id, t.LiveName)); }

    private async Task<long> CountRows(string connectionString, string table)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {table}", conn);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    [PostgresRoleFact]
    public async Task The_trial_runs_on_streamed_copies_leaves_the_live_databases_and_open_sessions_untouched_and_drops_every_copy()
    {
        var r = await Arrange(); var id = Guid.NewGuid().ToString("N"); Track(id, r);
        var m = new MarkerMigrator(r);
        // an open session on the live company database must SURVIVE the trial (no termination, no ALLOW_CONNECTIONS change)
        await using var live = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(r.C1.PhysicalDatabaseName));
        await live.OpenAsync();
        await using (var begin = new NpgsqlCommand("BEGIN; SELECT count(*) FROM public.lb1_probe", live)) await begin.ExecuteNonQueryAsync();
        var report = await UpdateTrialMigration.RunAsync(r.Db, new StreamedUpdateTrialCopier(r.Tool, r.Db), m, new PassProofs(), Ctx(id), r.Targets, default);
        Assert.True(report.Ok, string.Join(",", report.Findings.Select(f => f.Code + ":" + f.Tag)));
        Assert.Equal(r.Targets.Select(t => UpdateDbNaming.TrialName(id, t.LiveName)), m.Names);
        await using (var still = new NpgsqlCommand("SELECT count(*) FROM public.lb1_probe", live)) Assert.Equal(1L, (long)(await still.ExecuteScalarAsync())!);   // the session is alive
        await using (var end = new NpgsqlCommand("COMMIT", live)) await end.ExecuteNonQueryAsync();
        foreach (var t in r.Targets) Assert.False(await Exists(r, UpdateDbNaming.TrialName(id, t.LiveName)));
        Assert.True(await r.Db.IsConnectionAllowedAsync(r.C1.PhysicalDatabaseName, default));
        // the live company database was not migrated and keeps its data
        Assert.Equal(1L, await CountRows(Options.BuildCompanyAdminConnectionString(r.C1.PhysicalDatabaseName), "public.lb1_probe"));
        await using var probe = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(r.C1.PhysicalDatabaseName));
        await probe.OpenAsync();
        await using var reg = new NpgsqlCommand("SELECT to_regclass('public.lb1_migrated') IS NULL", probe);
        Assert.True((bool)(await reg.ExecuteScalarAsync())!);
    }

    [PostgresRoleFact]
    public async Task A_failing_trial_migration_is_refused_and_the_copies_are_still_dropped()
    {
        var r = await Arrange(); var id = Guid.NewGuid().ToString("N"); Track(id, r);
        var m = new MarkerMigrator(r) { FailTag = r.C1.Id.ToString("N") };
        var report = await UpdateTrialMigration.RunAsync(r.Db, new StreamedUpdateTrialCopier(r.Tool, r.Db), m, new PassProofs(), Ctx(id), r.Targets, default);
        Assert.False(report.Ok);
        Assert.Contains(report.Findings, f => f.Code == UpdateTrialMigration.TrialFailedCode && f.Tag == r.C1.Id.ToString("N"));
        foreach (var t in r.Targets) Assert.False(await Exists(r, UpdateDbNaming.TrialName(id, t.LiveName)));
    }

    [PostgresRoleFact]
    public async Task A_role_attribute_changed_by_the_migration_is_refused_with_role_changed_by_update()
    {
        var r = await Arrange(); var id = Guid.NewGuid().ToString("N"); Track(id, r);
        var m = new MarkerMigrator(r) { FlipLoginForTag = r.C1.Id.ToString("N") };
        var report = await UpdateTrialMigration.RunAsync(r.Db, new StreamedUpdateTrialCopier(r.Tool, r.Db), m, new PassProofs(), Ctx(id), r.Targets, default);
        Assert.False(report.Ok);
        Assert.Contains(report.Findings, f => f.Code == "role_changed_by_update");
        foreach (var t in r.Targets) Assert.False(await Exists(r, UpdateDbNaming.TrialName(id, t.LiveName)));
    }

    [PostgresRoleFact]
    public async Task A_foreign_database_with_the_trial_name_is_refused_and_never_dropped()
    {
        var r = await Arrange(); var id = Guid.NewGuid().ToString("N"); Track(id, r);
        var name = UpdateDbNaming.TrialName(id, r.C1.PhysicalDatabaseName);
        await using (var admin = new NpgsqlConnection(Options.BuildMaintenanceConnectionString()))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin);
            await create.ExecuteNonQueryAsync();
        }
        var report = await UpdateTrialMigration.RunAsync(r.Db, new StreamedUpdateTrialCopier(r.Tool, r.Db), new MarkerMigrator(r), new PassProofs(), Ctx(id), r.Targets, default);
        Assert.Contains(report.Findings, f => f.Code == UpdateDbCodes.CopyExists && f.Tag == r.C1.Id.ToString("N"));
        Assert.True(await Exists(r, name));
    }
}
