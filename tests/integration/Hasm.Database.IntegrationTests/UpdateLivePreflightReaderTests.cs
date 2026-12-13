using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using Hasm.Infrastructure.Updates;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 4.4: the read-only fact readers of preflight checks 5, 6 and 7 against a real cluster (isolated test cluster only). Unreadable facts are null, never a passing default.</summary>
public class UpdateLivePreflightReaderTests : PostgresTestBase
{
    [PostgresFact]
    public async Task Role_facts_match_the_catalog_for_existing_roles_and_omit_absent_ones()
    {
        // The restricted test administrator cannot create roles, so the readers are checked against roles that already exist: the connecting account and a predefined group role.
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var admin = Options.BuildSystemConnectionString(admin: true);
        var me = Options.AdminUsername!;
        var roles = await UpdateLivePreflightReader.ReadRolesAsync(admin, [me, "pg_monitor", "hasm_test_ulp_does_not_exist"], CancellationToken.None);
        Assert.Equal(2, roles!.Count);
        var mine = roles.Single(r => r.Name == me);
        Assert.Equal(await Scalar<bool>("SELECT rolcanlogin FROM pg_roles WHERE rolname = current_user"), mine.CanLogin);
        Assert.Equal(await Scalar<int>("SELECT rolconnlimit FROM pg_roles WHERE rolname = current_user"), mine.ConnectionLimit);
        Assert.Equal(await Scalar<bool>("SELECT rolsuper FROM pg_roles WHERE rolname = current_user"), mine.Superuser);
        Assert.Equal(await Scalar<bool>("SELECT rolcreatedb FROM pg_roles WHERE rolname = current_user"), mine.CreateDatabase);
        Assert.Equal(await Scalar<bool>("SELECT rolcreaterole FROM pg_roles WHERE rolname = current_user"), mine.CreateRole);
        Assert.Equal(await Scalar<bool>("SELECT rolinherit FROM pg_roles WHERE rolname = current_user"), mine.Inherit);
        var monitor = roles.Single(r => r.Name == "pg_monitor");
        Assert.False(monitor.CanLogin);
        Assert.Contains("pg_read_all_settings", monitor.MemberOf);
        Assert.Equal(await Scalar<long>("SELECT count(*) FROM pg_auth_members m JOIN pg_roles r ON r.oid = m.member WHERE r.rolname = 'pg_monitor'"), monitor.MemberOf.Count);
        // Two reads of an unchanged catalog are equal for the snapshot check.
        Assert.True(UpdateRoleSnapshotCheck.Compare(roles, await UpdateLivePreflightReader.ReadRolesAsync(admin, [me, "pg_monitor"], CancellationToken.None)).Ok);
    }

    [PostgresFact]
    public async Task Admin_privileges_follow_the_catalog_and_an_unreachable_server_is_null()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var admin = Options.BuildSystemConnectionString(admin: true);
        var facts = await UpdateLivePreflightReader.ReadAdminPrivilegesAsync(admin, Options.BuildRoleAdminConnectionString(), CancellationToken.None);
        Assert.NotNull(facts);
        Assert.Equal(await Scalar<bool>("SELECT rolcreatedb OR rolsuper FROM pg_roles WHERE rolname = current_user"), facts!.DatabaseAdminCanCreateDatabase);
        Assert.Equal(await Scalar<bool>("SELECT rolcreaterole OR rolsuper FROM pg_roles WHERE rolname = current_user"), facts.RoleAdminCanCreateRole);

        var dead = new NpgsqlConnectionStringBuilder(admin) { Port = 1, Timeout = 2 }.ConnectionString;
        Assert.Null(await UpdateLivePreflightReader.ReadAdminPrivilegesAsync(dead, Options.BuildRoleAdminConnectionString(), CancellationToken.None));
        Assert.Null(await UpdateLivePreflightReader.ReadAdminPrivilegesAsync(admin, dead, CancellationToken.None));
        Assert.Null(await UpdateLivePreflightReader.ReadRolesAsync(dead, ["pg_monitor"], CancellationToken.None));
    }

    [PostgresFact]
    public async Task Database_sizes_are_read_and_a_missing_database_is_null_never_zero()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var registry = new CompanyRegistry(Options.BuildSystemConnectionString(admin: true));
        var sizes = await UpdateLivePreflightReader.ReadDatabaseSizesAsync(Options, registry, CancellationToken.None);
        var s = Assert.Single(sizes!);
        Assert.Equal("system", s.Tag);
        Assert.True(s.Bytes > 0);
        Assert.Equal(await Scalar<long>("SELECT pg_database_size(current_database())"), s.Bytes);

        // A registered company whose database does not exist: the size is unreadable, so no list is returned (a zero would let the space check pass).
        await registry.RegisterPendingAsync();
        Assert.Null(await UpdateLivePreflightReader.ReadDatabaseSizesAsync(Options, registry, CancellationToken.None));
        var names = await UpdateLivePreflightReader.RuntimeRoleNamesAsync(Options, registry, CancellationToken.None);
        Assert.Equal(2, names.Count);
        Assert.True(CompanyRuntimeRole.IsRuntimeRoleName(names[1]));
    }

    [PostgresFact]
    public async Task The_read_only_session_setting_used_by_the_readers_really_blocks_writes()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using (var ro = new NpgsqlCommand("SET default_transaction_read_only = on", conn)) await ro.ExecuteNonQueryAsync();
        await using var w = new NpgsqlCommand("CREATE TABLE hasm_ulp_probe (x int)", conn);
        await Assert.ThrowsAsync<PostgresException>(() => w.ExecuteNonQueryAsync());
    }
}
