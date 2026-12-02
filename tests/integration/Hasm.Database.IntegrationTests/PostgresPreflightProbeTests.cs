using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 4.5 E3 (D-329): the REAL read-only probe against the isolated disposable cluster: its real SQL (pg_stat_ssl, pg_roles, aclexplode, to_regclass, the emptiness query),
/// every database state, and proof that a write on the probe's own connection is refused by the server.
/// </summary>
public class PostgresPreflightProbeTests : PostgresTestBase
{
    private static string Q(string identifier) => new NpgsqlCommandBuilder().QuoteIdentifier(identifier);

    private async Task CreateEmptyDatabaseAsync(bool revokePublic)
    {
        await using var conn = new NpgsqlConnection(Options.BuildMaintenanceConnectionString());
        await conn.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE {Q(DatabaseName)}", conn)) await create.ExecuteNonQueryAsync();
        if (revokePublic) await using (var revoke = new NpgsqlCommand($"REVOKE ALL ON DATABASE {Q(DatabaseName)} FROM PUBLIC", conn)) await revoke.ExecuteNonQueryAsync();
    }

    [PostgresFact]
    public async Task An_absent_database_and_the_real_server_facts_are_read()
    {
        var facts = await PostgresPreflight.ProbeAsync(Options);
        Assert.Empty(facts.ConfigurationProblems);
        Assert.True(facts.Reachable);
        Assert.True(facts.ServerVersionNum / 10000 >= PostgresPreflight.MinimumMajorVersion);
        Assert.NotNull(facts.ConnectionEncrypted);          // read from pg_stat_ssl (the disposable cluster has no TLS, so false)
        Assert.NotNull(facts.Admin);
        Assert.Equal(false, facts.Admin!.IsSuperuser);       // the disposable cluster has no superuser login
        Assert.Equal(true, facts.Admin.CanCreateDb);
        Assert.Equal(false, facts.Admin.ElevatedRoleMember);
        Assert.Equal(false, facts.Admin.CanCreateRole);      // Q3: no CREATEROLE on the administrative account
        Assert.Equal(false, facts.Admin.Replication);
        Assert.Equal(false, facts.Admin.BypassRls);
        Assert.Equal(SystemDatabaseState.Absent, facts.SystemDatabase);
        var checks = PostgresPreflight.Evaluate(facts, MigrationScript.LoadEmbedded());
        Assert.Equal("database_absent", checks.Single(c => c.Id == "system_database").Code);
        // the disposable cluster is plain TCP without certificate validation: the preflight must NOT call that ready
        Assert.False(facts.TransportVerified);
        Assert.NotEqual(PreflightStatus.Pass, checks.Single(c => c.Id == "tls").Status);
        Assert.False(PostgresPreflight.Passed(checks));
    }

    [PostgresFact]
    public async Task An_empty_database_owned_by_the_admin_is_recognised_and_foreign_content_is_not()
    {
        await CreateEmptyDatabaseAsync(revokePublic: true);
        var empty = await PostgresPreflight.ProbeAsync(Options);
        Assert.Equal(SystemDatabaseState.EmptyDatabase, empty.SystemDatabase);
        Assert.Equal(true, empty.SystemDatabaseOwnedByAdmin);
        Assert.Equal(false, empty.SystemDatabasePublicAccess);
        Assert.Equal("database_empty", PostgresPreflight.Evaluate(empty, MigrationScript.LoadEmbedded()).Single(c => c.Id == "system_database").Code);

        await Exec("CREATE FUNCTION public.hasm_probe_foreign() RETURNS int LANGUAGE sql AS 'SELECT 1'");   // a function alone is foreign content (L4)
        var withFunction = await PostgresPreflight.ProbeAsync(Options);
        Assert.Equal(SystemDatabaseState.NonEmptyWithoutJournal, withFunction.SystemDatabase);
        await Exec("DROP FUNCTION public.hasm_probe_foreign()");
        await Exec("CREATE TABLE public.hasm_probe_foreign (id int)");
        Assert.Equal(SystemDatabaseState.NonEmptyWithoutJournal, (await PostgresPreflight.ProbeAsync(Options)).SystemDatabase);
    }

    [PostgresFact]
    public async Task Owning_the_maintenance_database_is_not_an_elevated_role_membership()
    {
        // the owner of the CURRENT database is implicitly a member of pg_database_owner; Q3 requires ownership, so that membership must not fail the account
        await CreateEmptyDatabaseAsync(revokePublic: true);
        var options = new Hasm.Infrastructure.Configuration.HasmDatabaseOptions
        {
            Host = Options.Host, Port = Options.Port, SystemDatabaseName = NewTestName(), MaintenanceDatabase = DatabaseName, SslMode = Options.SslMode,
            AllowInsecureTransport = true, AdminUsername = Options.AdminUsername, AdminPassword = Options.AdminPassword,
        };
        var facts = await PostgresPreflight.ProbeAsync(options);
        Assert.True(facts.Reachable);
        Assert.Equal(false, facts.Admin!.ElevatedRoleMember);
    }

    [PostgresFact]
    public async Task A_database_PUBLIC_can_still_reach_is_reported()
    {
        await CreateEmptyDatabaseAsync(revokePublic: false);
        var facts = await PostgresPreflight.ProbeAsync(Options);
        Assert.Equal(true, facts.SystemDatabasePublicAccess);
        var db = PostgresPreflight.Evaluate(facts, MigrationScript.LoadEmbedded()).Single(c => c.Id == "system_database");
        Assert.Equal(("database_public_access", PreflightStatus.Warn), (db.Code, db.Status));
    }

    [PostgresFact]
    public async Task An_initialized_database_and_a_migration_prefix_are_recognised_and_an_empty_journal_is_not()
    {
        var scripts = MigrationScript.LoadEmbedded();
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var full = await PostgresPreflight.ProbeAsync(Options);
        Assert.Equal(SystemDatabaseState.HasJournal, full.SystemDatabase);
        Assert.Equal(scripts.Count, full.Journal.Count);
        Assert.Equal(true, full.SystemDatabaseOwnedByAdmin);
        Assert.Equal(false, full.SystemDatabasePublicAccess);
        Assert.Equal("database_up_to_date", PostgresPreflight.Evaluate(full, scripts).Single(c => c.Id == "system_database").Code);

        await Exec($"DELETE FROM {SystemSchema.MigrationJournalTable} WHERE version > 3");   // a prefix of the shipped set (the test database is disposable)
        var prefix = await PostgresPreflight.ProbeAsync(Options);
        Assert.Equal(3, prefix.Journal.Count);
        Assert.Equal("database_upgrade_pending", PostgresPreflight.Evaluate(prefix, scripts).Single(c => c.Id == "system_database").Code);

        await Exec($"UPDATE {SystemSchema.MigrationJournalTable} SET checksum = 'tampered' WHERE version = 2");
        Assert.Equal("database_checksum_mismatch", PostgresPreflight.Evaluate(await PostgresPreflight.ProbeAsync(Options), scripts).Single(c => c.Id == "system_database").Code);

        await Exec($"DELETE FROM {SystemSchema.MigrationJournalTable}");
        var emptyJournal = await PostgresPreflight.ProbeAsync(Options);
        Assert.Equal("database_journal_empty_but_present", PostgresPreflight.Evaluate(emptyJournal, scripts).Single(c => c.Id == "system_database").Code);
    }

    [PostgresFact]
    public async Task A_write_on_the_probes_own_connection_is_refused_by_the_server()
    {
        await using var conn = await PostgresPreflight.OpenReadOnlyAsync(Options.BuildMaintenanceConnectionString(), CancellationToken.None);
        await using (var show = new NpgsqlCommand("SHOW default_transaction_read_only", conn)) Assert.Equal("on", (string?)await show.ExecuteScalarAsync());
        await using var write = new NpgsqlCommand("CREATE TEMPORARY TABLE hasm_probe_write_attempt (id int)", conn);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => write.ExecuteNonQueryAsync());
        Assert.Equal("25006", ex.SqlState);                  // read_only_sql_transaction
    }

    [PostgresFact]
    public async Task A_refused_login_is_reported_as_unreachable_without_leaking_the_credentials()
    {
        var wrong = new Hasm.Infrastructure.Configuration.HasmDatabaseOptions
        {
            Host = Options.Host, Port = Options.Port, SystemDatabaseName = DatabaseName, MaintenanceDatabase = Options.MaintenanceDatabase, SslMode = Options.SslMode,
            AllowInsecureTransport = true, AdminUsername = Options.AdminUsername, AdminPassword = "definitely-wrong-" + Guid.NewGuid().ToString("N"),
        };
        var facts = await PostgresPreflight.ProbeAsync(wrong);
        Assert.False(facts.Reachable);
        var text = string.Join("\n", PostgresPreflight.Evaluate(facts, MigrationScript.LoadEmbedded()).Select(c => PreflightMessages.For(c.Code, false)));
        Assert.DoesNotContain(wrong.AdminPassword!, text);
        Assert.DoesNotContain(Options.AdminUsername!, text);
    }
}
