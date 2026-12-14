using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Diagnostics;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 4.6 TR-4.6-BUNDLE-CONTENTS data source against real system and company databases (isolated test cluster only): numbers only, read-only, scoped per database.</summary>
public class SupportBundleDataSourceDatabaseTests : PostgresTestBase
{
    private sealed class Health(params ComponentHealthInput[] rows) : IBundleHealthSnapshot
    {
        public Task<IReadOnlyList<ComponentHealthInput>> GetAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<ComponentHealthInput>>(rows);
    }

    private async Task<CompanyRecord> NewCompany(CompanyRegistry registry)
    {
        var c = await registry.RegisterPendingAsync();
        Assert.StartsWith(PostgresTestEnvironment.DatabasePrefix, c.PhysicalDatabaseName);
        await new CompanyProvisioner(Options, registry).ProvisionAsync(c.Id);
        return c;
    }

    private async Task<long> Count(string connectionString)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}", conn);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private BundleScope Scope(string name, CompanyRecord c) => new(name, Options.BuildCompanyAdminConnectionString(c.PhysicalDatabaseName));

    [PostgresFact]
    public async Task System_scope_reports_versions_and_row_count_and_changes_nothing()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var conn = Options.BuildSystemConnectionString(admin: true);
        var before = await Count(conn);
        var source = new SupportBundleDataSource(new Health(new ComponentHealthInput("api", "ok", null, null)), conn, _ => Task.FromResult<IReadOnlyList<BundleScope>>([]));
        var data = await source.CollectAsync(CancellationToken.None);
        var system = Assert.Single(data.Schema);
        Assert.Equal("system", system.Scope); Assert.Equal((int)before, system.JournalCount); Assert.Equal((int)before, system.AppliedVersions.Count);
        Assert.Contains(data.Health, h => h.Component == "api");
        Assert.Equal(before, await Count(conn));
    }

    [PostgresFact]
    public async Task Company_scopes_are_read_from_their_own_database_and_stay_apart()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var registry = new CompanyRegistry(Options.BuildSystemConnectionString(admin: true), NewTestName);
        var a = await NewCompany(registry); var b = await NewCompany(registry);
        var countA = await Count(Options.BuildCompanyAdminConnectionString(a.PhysicalDatabaseName));
        await using (var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(b.PhysicalDatabaseName)))
        {
            await conn.OpenAsync();
            await using var del = new NpgsqlCommand($"DELETE FROM {SystemSchema.MigrationJournalTable} WHERE version = (SELECT max(version) FROM {SystemSchema.MigrationJournalTable})", conn);
            await del.ExecuteNonQueryAsync();
        }
        var source = new SupportBundleDataSource(new Health(), Options.BuildSystemConnectionString(admin: true), _ => Task.FromResult<IReadOnlyList<BundleScope>>([Scope("company:alpha", a), Scope("company:beta", b)]));
        var data = await source.CollectAsync(CancellationToken.None);
        Assert.Equal(["company:alpha", "company:beta", "system"], data.Schema.Select(s => s.Scope).OrderBy(s => s, StringComparer.Ordinal).ToArray());
        Assert.Equal((int)countA, data.Schema.Single(s => s.Scope == "company:alpha").JournalCount);
        Assert.Equal((int)countA - 1, data.Schema.Single(s => s.Scope == "company:beta").JournalCount);
    }

    [PostgresFact]
    public async Task The_rendered_bundle_sections_hold_numbers_only_no_migration_names_checksums_or_row_data()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var registry = new CompanyRegistry(Options.BuildSystemConnectionString(admin: true), NewTestName);
        var a = await NewCompany(registry);
        var source = new SupportBundleDataSource(new Health(new ComponentHealthInput("database", "ok", "reachable", null)), Options.BuildSystemConnectionString(admin: true), _ => Task.FromResult<IReadOnlyList<BundleScope>>([Scope("company:alpha", a)]));
        var entries = await source.BuildEntriesAsync(CancellationToken.None);
        Assert.Equal([SupportBundleSections.HealthEntryName, SupportBundleSections.SchemaEntryName], entries.Select(e => e.Name).ToArray());
        var text = entries.Single(e => e.Name == SupportBundleSections.SchemaEntryName).Content;
        foreach (var s in MigrationScript.LoadEmbedded().Concat(MigrationScript.LoadEmbeddedCompany()))
        {
            Assert.DoesNotContain(s.Checksum, text);
            Assert.DoesNotContain(s.Name.Length > 5 ? s.Name[5..] : s.Name, text);
        }
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(l => !l.StartsWith('#') && !l.StartsWith("scopes=")))
            Assert.Matches(@"^(system|company:[A-Za-z0-9._-]+) applied=\d+ latest=\d+ journal_rows=\d+ versions=[0-9,]*$", line);
    }

    [PostgresFact]
    public async Task An_unreadable_scope_becomes_a_health_row_without_the_error_text_and_the_other_scopes_are_still_collected()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var registry = new CompanyRegistry(Options.BuildSystemConnectionString(admin: true), NewTestName);
        var a = await NewCompany(registry);
        const string canary = "pw-canary-Zq81-never-print";
        var bad = new BundleScope("company:gone", new NpgsqlConnectionStringBuilder(Options.BuildCompanyAdminConnectionString(a.PhysicalDatabaseName)) { Database = "hasm_test_does_not_exist", Password = canary, Timeout = 3 }.ConnectionString);
        var source = new SupportBundleDataSource(new Health(), Options.BuildSystemConnectionString(admin: true), _ => Task.FromResult<IReadOnlyList<BundleScope>>([bad, Scope("company:alpha", a)]));
        var data = await source.CollectAsync(CancellationToken.None);
        Assert.Contains(data.Schema, s => s.Scope == "company:alpha"); Assert.Contains(data.Schema, s => s.Scope == "system");
        Assert.DoesNotContain(data.Schema, s => s.Scope == "company:gone");
        var row = Assert.Single(data.Health, h => h.Component == "schema-company-gone");
        Assert.Equal(("unknown", "journal_unreadable"), (row.Status, row.Detail));
        Assert.DoesNotContain(canary, string.Join("|", data.Health.Select(h => h.Component + h.Status + h.Detail)));
    }

    [PostgresFact]
    public async Task A_failing_health_snapshot_or_company_list_never_stops_the_collection()
    {
        await new SystemDatabaseInitializer(Options).InitializeAsync();
        var source = new SupportBundleDataSource(new ThrowingHealth(), Options.BuildSystemConnectionString(admin: true), _ => throw new InvalidOperationException("secret-in-exception"));
        var data = await source.CollectAsync(CancellationToken.None);
        Assert.Single(data.Schema);
        Assert.Contains(data.Health, h => h.Component == "health-snapshot" && h.Detail == "snapshot_failed");
        Assert.Contains(data.Health, h => h.Component == "company-list" && h.Detail == "company_list_failed");
        Assert.DoesNotContain("secret-in-exception", string.Join("|", data.Health.Select(h => h.Detail)));
    }

    private sealed class ThrowingHealth : IBundleHealthSnapshot
    {
        public Task<IReadOnlyList<ComponentHealthInput>> GetAsync(CancellationToken ct) => throw new IOException("secret-in-exception");
    }
}
