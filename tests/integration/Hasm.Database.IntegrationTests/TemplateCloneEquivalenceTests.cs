using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Identity;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// The canary of the template databases (docs/CI-DESIGN-PG-TEMPLATE-DATABASE.md section 12.1): a company provisioned through the template path is compared with one provisioned through the full product path in the same
/// test (journal, normalised catalog, seed rows minus the registered generated values, database-level facts, identity); the content of the blank templates is asserted on RAW clones (no session is ever opened on a template);
/// the generated-value register fails on any new seeded table or generated default; and a burst of concurrent clones must not fail. With HASM_TEST_PG_TEMPLATES=0 the equivalence assertions still run (both companies take
/// the full path), the template-only ones are skipped.
/// </summary>
public class TemplateCloneEquivalenceTests : CompanyRuntimeTestBase
{
    private async Task<(string Owner, int Encoding, string Collate, string Ctype, bool AllowConn, string Acl, string? Comment, long PublicGrants)> Facts(string db)
    {
        await using var conn = new NpgsqlConnection(Options.BuildMaintenanceConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT pg_get_userbyid(datdba), encoding, datcollate, datctype, datallowconn, coalesce(datacl::text,''), shobj_description(oid,'pg_database'), (SELECT count(*) FROM aclexplode(coalesce(datacl, acldefault('d', datdba))) x WHERE x.grantee = 0) FROM pg_database WHERE datname=@n", conn);
        cmd.Parameters.AddWithValue("n", db);
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync());
        return (r.GetString(0), r.GetInt32(1), r.GetString(2), r.GetString(3), r.GetBoolean(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6), r.GetInt64(7));
    }

    private async Task<List<string>> Journal(string connection)
    {
        await using var conn = new NpgsqlConnection(connection);
        await conn.OpenAsync();
        var l = new List<string>();
        await using var cmd = new NpgsqlCommand($"SELECT version||'|'||name||'|'||checksum FROM {SystemSchema.MigrationJournalTable} ORDER BY version", conn);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) l.Add(r.GetString(0));
        return l;
    }

    private string CompanyConnection(string db) => new NpgsqlConnectionStringBuilder(Options.BuildCompanyAdminConnectionString(db)) { Pooling = false }.ConnectionString;
    private string SystemConnection(string db) => new NpgsqlConnectionStringBuilder(PgTemplates.WithSystemDatabase(Options, db).BuildSystemConnectionString(admin: true)) { Pooling = false }.ConnectionString;

    private async Task<string> RawClone(TemplateKind kind)
    {
        var template = await PgTemplates.ReadyTemplateAsync(kind, Options);
        var name = NewTestName();
        await PgTemplates.CloneAsync(Options.BuildMaintenanceConnectionString(), template, name);
        return name;
    }

    private async Task AssertTemplatesAvailable()
    {
        if (!PgTemplates.Enabled) return;
        foreach (var kind in new[] { TemplateKind.System, TemplateKind.Company })
        {
            var reason = await PgTemplates.UnavailableReasonAsync(kind, Options);
            Assert.True(reason is null, $"{kind} template unavailable: {reason}");   // a template build that failed would silently hide the clone path: the canary fails instead
        }
    }

    [PostgresFact]
    public async Task A_template_clone_company_equals_a_fully_provisioned_company_and_a_second_company_of_the_test_is_not_a_clone()
    {
        await StartCompanies();
        await AssertTemplatesAvailable();
        var before = PgTemplates.CloneCount;
        var a = await ReadyCompany();                                                    // the one clone of this test (when templates are on)
        var b = await ReadyCompany();                                                    // every further company: the full product path
        if (PgTemplates.Enabled) Assert.True(PgTemplates.CloneCount > before, "the first company of the test was not created from the template");

        // identity: each carries its own company id and nothing else
        Assert.Equal(a.Id, await InCompany<Guid>(a.PhysicalDatabaseName, $"SELECT {I.CompanyId} FROM {I.Table}"));
        Assert.Equal(b.Id, await InCompany<Guid>(b.PhysicalDatabaseName, $"SELECT {I.CompanyId} FROM {I.Table}"));
        Assert.Equal(1L, await InCompany<long>(a.PhysicalDatabaseName, $"SELECT count(*) FROM {I.Table}"));
        // journal (version, name, checksum; applied_at is excluded)
        var journal = await Journal(CompanyConnection(a.PhysicalDatabaseName));
        Assert.Equal(journal, await Journal(CompanyConnection(b.PhysicalDatabaseName)));
        Assert.Equal(MigrationScript.LoadEmbeddedCompany().Count, journal.Count);
        // catalog and seed rows (minus the registered generated values), then the register itself
        var diffCompany = await PgCatalogDigest.DifferenceAsync(TemplateKind.Company, CompanyConnection(a.PhysicalDatabaseName), CompanyConnection(b.PhysicalDatabaseName), I.Table);        // the identity row (own company id) differs by design and is asserted above
        Assert.True(diffCompany is null, diffCompany);
        Assert.Empty(await PgCatalogDigest.RegisterProblemsAsync(TemplateKind.Company, CompanyConnection(a.PhysicalDatabaseName), I.Table));
        // database-level facts of the PROVISIONED databases: same owner/encoding/collation, connectable, no PUBLIC grant (REVOKE ran on the clone), no comment
        var fa = await Facts(a.PhysicalDatabaseName); var fb = await Facts(b.PhysicalDatabaseName);
        Assert.Equal(fb, fa);
        Assert.True(fa.AllowConn);
        Assert.Null(fa.Comment);
        Assert.Equal(0L, fa.PublicGrants);                                               // REVOKE ... FROM PUBLIC ran on the clone (a NULL datacl would still grant CONNECT to PUBLIC: acldefault is counted)
        // two companies of one test never share the generated main-branch id (company 1 clone, company 2 full path)
        var mainA = await InCompany<Guid>(a.PhysicalDatabaseName, $"SELECT {Br.Id} FROM {Br.Table} WHERE {Br.IsMain}");
        var mainB = await InCompany<Guid>(b.PhysicalDatabaseName, $"SELECT {Br.Id} FROM {Br.Table} WHERE {Br.IsMain}");
        Assert.NotEqual(mainA, mainB);
    }

    [PostgresFact]
    public async Task A_template_clone_system_database_equals_a_fully_provisioned_one()
    {
        await Start();                                                                   // the system database of this test: a clone when templates are on
        await AssertTemplatesAvailable();
        var fullName = NewTestName();
        var full = PgTemplates.WithSystemDatabase(Options, fullName);
        await new SystemDatabaseInitializer(full).InitializeAsync();                     // the full product path, no hook
        var mine = SystemConnection(Options.SystemDatabaseName!); var theirs = SystemConnection(fullName);
        Assert.Equal(await Journal(theirs), await Journal(mine));
        Assert.Equal(MigrationScript.LoadEmbedded().Count, (await Journal(mine)).Count);
        var diffSystem = await PgCatalogDigest.DifferenceAsync(TemplateKind.System, mine, theirs);
        Assert.True(diffSystem is null, diffSystem);
        var fm = await Facts(Options.SystemDatabaseName!); var ff = await Facts(fullName);
        Assert.Equal(ff, fm);
        Assert.True(fm.AllowConn);
        Assert.Null(fm.Comment);
        Assert.Equal(0L, fm.PublicGrants);                                               // REVOKE ... FROM PUBLIC ran on the clone too
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {SystemSchema.Company.Table}"));   // the registry of a new system database is empty
    }

    [PostgresTheory]
    [InlineData(TemplateKind.Company)]
    [InlineData(TemplateKind.System)]
    public async Task A_raw_clone_of_a_blank_template_holds_only_the_registered_seed_and_no_identity(TemplateKind kind)
    {
        await Start();
        if (!PgTemplates.Enabled) return;
        await AssertTemplatesAvailable();
        var raw = await RawClone(kind);
        var connection = kind == TemplateKind.Company ? CompanyConnection(raw) : SystemConnection(raw);
        Assert.Empty(await PgCatalogDigest.RegisterProblemsAsync(kind, connection));      // no table with rows outside the register, no unregistered generated default in a seeded table
        var facts = await Facts(raw);
        Assert.True(facts.AllowConn, "a clone must be connectable (ALLOW_CONNECTIONS false of the template is not inherited)");
        Assert.Null(facts.Comment);                                                       // the ready comment is not inherited
        Assert.Equal((await Facts(await PgTemplates.ReadyTemplateAsync(kind, Options))).Owner, facts.Owner);
        if (kind == TemplateKind.Company)
        {
            await using var conn = new NpgsqlConnection(connection);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"SELECT (SELECT count(*) FROM {I.Table}) || '|' || (SELECT count(*) FROM {Br.Table})", conn);
            Assert.Equal("0|1", (string)(await cmd.ExecuteScalarAsync())!);                // empty identity table (the bind is per test), one seeded main branch
            // the register's documented consequence: a second clone of the same template carries the SAME main-branch id as the first
            var other = await RawClone(kind);
            await using var conn2 = new NpgsqlConnection(CompanyConnection(other));
            await conn2.OpenAsync();
            await using var q1 = new NpgsqlCommand($"SELECT {Br.Id} FROM {Br.Table}", conn); await using var q2 = new NpgsqlCommand($"SELECT {Br.Id} FROM {Br.Table}", conn2);
            Assert.Equal((Guid)(await q1.ExecuteScalarAsync())!, (Guid)(await q2.ExecuteScalarAsync())!);
        }
    }

    [PostgresFact]
    public async Task Concurrent_clones_of_one_template_all_succeed()
    {
        await Start();
        if (!PgTemplates.Enabled) return;
        await AssertTemplatesAvailable();
        var template = await PgTemplates.ReadyTemplateAsync(TemplateKind.Company, Options);
        var count = int.TryParse(Environment.GetEnvironmentVariable("HASM_TEST_PG_TEMPLATE_STRESS"), out var n) && n > 0 ? n : 24;
        var names = Enumerable.Range(0, count).Select(_ => NewTestName()).ToList();
        var gate = new SemaphoreSlim(8);
        await Task.WhenAll(names.Select(async name =>
        {
            await gate.WaitAsync();
            try { await PgTemplates.CloneAsync(Options.BuildMaintenanceConnectionString(), template, name); }
            finally { gate.Release(); }
        }));
        var jr = Journal(CompanyConnection(names[0]));
        Assert.Equal(MigrationScript.LoadEmbeddedCompany().Count, (await jr).Count);
    }
}

/// <summary>The pure part of the template library: the key (no database).</summary>
public class PgTemplateKeyTests
{
    private static readonly IReadOnlyList<MigrationScript> Scripts = MigrationScript.LoadEmbeddedCompany();

    [Fact]
    public void The_key_is_stable_and_twelve_hex_characters()
    {
        var k = PgTemplates.ComputeKey(TemplateKind.Company, Scripts, 16);
        Assert.Matches("^[0-9a-f]{12}$", k);
        Assert.Equal(k, PgTemplates.ComputeKey(TemplateKind.Company, [.. Scripts.Reverse()], 16));
    }

    [Fact]
    public void A_dropped_edited_or_added_migration_a_different_kind_or_a_different_server_major_changes_the_key()
    {
        var k = PgTemplates.ComputeKey(TemplateKind.Company, Scripts, 16);
        Assert.NotEqual(k, PgTemplates.ComputeKey(TemplateKind.Company, [.. Scripts.Take(Scripts.Count - 1)], 16));                      // mutation proof (b): a migration dropped from the key input
        Assert.NotEqual(k, PgTemplates.ComputeKey(TemplateKind.Company, [.. Scripts.Take(Scripts.Count - 1), Scripts[^1] with { Sql = Scripts[^1].Sql + "\n-- edited" }], 16));
        Assert.NotEqual(k, PgTemplates.ComputeKey(TemplateKind.Company, [.. Scripts, new MigrationScript(Scripts.Count + 1, $"{Scripts.Count + 1:0000}_extra.sql", "SELECT 1;")], 16));
        Assert.NotEqual(k, PgTemplates.ComputeKey(TemplateKind.System, Scripts, 16));
        Assert.NotEqual(k, PgTemplates.ComputeKey(TemplateKind.Company, Scripts, 17));
    }

    [Fact]
    public void Template_names_carry_the_disposable_prefix_and_fit_an_identifier()
    {
        var n = PgTemplates.TemplateName(TemplateKind.Company, "0123456789ab");
        Assert.StartsWith(PostgresTestEnvironment.DatabasePrefix, n);
        Assert.True(Hasm.Infrastructure.Naming.PhysicalIdentifier.IsValid(n));
        Assert.StartsWith(PostgresTestEnvironment.DatabasePrefix, PgTemplates.BuildPrefix);
        Assert.StartsWith(PostgresTestEnvironment.DatabasePrefix, PgTemplates.VerifyPrefix);
    }

    [Fact]
    public void Only_the_exact_ready_comment_of_this_kind_and_key_is_accepted()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var c = PgTemplates.ReadyComment(TemplateKind.Company, "0123456789ab", now);
        Assert.Equal(now, PgTemplates.ParseReady(c, TemplateKind.Company, "0123456789ab"));
        Assert.Null(PgTemplates.ParseReady(c, TemplateKind.System, "0123456789ab"));
        Assert.Null(PgTemplates.ParseReady(c, TemplateKind.Company, "ba9876543210"));
        Assert.Null(PgTemplates.ParseReady("hasm-test-template-build/1", TemplateKind.Company, "0123456789ab"));
        Assert.Null(PgTemplates.ParseReady(null, TemplateKind.Company, "0123456789ab"));
    }
}
