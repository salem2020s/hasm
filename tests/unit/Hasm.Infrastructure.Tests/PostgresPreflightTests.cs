using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.5 slice E3: the pure, table-driven decisions of the read-only PostgreSQL preflight (fail closed) and its bilingual messages.</summary>
public sealed class PostgresPreflightTests
{
    private static readonly IReadOnlyList<MigrationScript> Shipped = MigrationScript.LoadEmbedded();

    private static readonly AccountFacts GoodAdmin = new(false, true, false, false, false);
    private static readonly AccountFacts GoodRoleAdmin = new(false, false, true, false, false);

    private static PreflightFacts Good() => new()
    {
        Reachable = true, ServerVersionNum = 160004, ConnectionEncrypted = true, Admin = GoodAdmin, RoleAdminConfigured = true, RoleAdmin = GoodRoleAdmin,
        SystemDatabase = SystemDatabaseState.Absent,
    };

    private static List<JournalEntry> Prefix(int n) => [.. Shipped.Take(n).Select(s => new JournalEntry(s.Version, s.Checksum))];

    private static string Code(IReadOnlyList<PreflightCheck> r, string id) => r.Single(c => c.Id == id).Code;
    private static PreflightStatus Status(IReadOnlyList<PreflightCheck> r, string id) => r.Single(c => c.Id == id).Status;

    private static PreflightFacts Db(params JournalEntry[] journal) => Good() with { SystemDatabase = SystemDatabaseState.HasJournal, Journal = journal };

    public static TheoryData<string, PreflightFacts, string, string, PreflightStatus> Cases() => new()
    {
        { "good", Good(), "configuration", "configuration_valid", PreflightStatus.Pass },
        { "config invalid", new PreflightFacts { ConfigurationProblems = ["x"] }, "configuration", "configuration_invalid", PreflightStatus.Fail },
        { "config invalid skips reachability", new PreflightFacts { ConfigurationProblems = ["x"], Reachable = true }, "reachability", "not_checked", PreflightStatus.Skipped },
        { "unreachable", Good() with { Reachable = false }, "reachability", "unreachable", PreflightStatus.Fail },
        { "unreachable skips admin", Good() with { Reachable = false }, "admin_privileges", "not_checked", PreflightStatus.Skipped },
        { "version 14 ok", Good() with { ServerVersionNum = 140000 }, "server_version", "version_ok", PreflightStatus.Pass },
        { "version 18 ok", Good() with { ServerVersionNum = 180006 }, "server_version", "version_ok", PreflightStatus.Pass },
        { "version 13 too old", Good() with { ServerVersionNum = 139999 }, "server_version", "version_too_old", PreflightStatus.Fail },
        { "version unknown", Good() with { ServerVersionNum = null }, "server_version", "version_unknown", PreflightStatus.Fail },
        { "tls on", Good(), "tls", "tls_encrypted", PreflightStatus.Pass },
        { "tls off", Good() with { ConnectionEncrypted = false }, "tls", "tls_not_encrypted", PreflightStatus.Fail },
        { "tls unknown", Good() with { ConnectionEncrypted = null }, "tls", "tls_unknown", PreflightStatus.Fail },
        { "admin ok", Good(), "admin_privileges", "admin_ok", PreflightStatus.Pass },
        { "admin unreadable", Good() with { Admin = null }, "admin_privileges", "privileges_unknown", PreflightStatus.Fail },
        { "admin partly unknown", Good() with { Admin = GoodAdmin with { BypassRls = null } }, "admin_privileges", "privileges_unknown", PreflightStatus.Fail },
        { "admin superuser", Good() with { Admin = GoodAdmin with { IsSuperuser = true } }, "admin_privileges", "admin_superuser", PreflightStatus.Fail },
        { "admin no createdb", Good() with { Admin = GoodAdmin with { CanCreateDb = false } }, "admin_privileges", "admin_lacks_createdb", PreflightStatus.Fail },
        { "admin replication", Good() with { Admin = GoodAdmin with { Replication = true } }, "admin_privileges", "admin_replication", PreflightStatus.Fail },
        { "admin bypassrls", Good() with { Admin = GoodAdmin with { BypassRls = true } }, "admin_privileges", "admin_bypassrls", PreflightStatus.Fail },
        { "admin createrole warns", Good() with { Admin = GoodAdmin with { CanCreateRole = true } }, "admin_privileges", "admin_has_createrole", PreflightStatus.Warn },
        { "role admin ok", Good(), "role_admin_privileges", "role_admin_ok", PreflightStatus.Pass },
        { "role admin not configured warns", Good() with { RoleAdminConfigured = false, RoleAdmin = null }, "role_admin_privileges", "role_admin_not_configured", PreflightStatus.Warn },
        { "role admin unreadable", Good() with { RoleAdmin = null }, "role_admin_privileges", "privileges_unknown", PreflightStatus.Fail },
        { "role admin superuser", Good() with { RoleAdmin = GoodRoleAdmin with { IsSuperuser = true } }, "role_admin_privileges", "role_admin_superuser", PreflightStatus.Fail },
        { "role admin no createrole", Good() with { RoleAdmin = GoodRoleAdmin with { CanCreateRole = false } }, "role_admin_privileges", "role_admin_lacks_createrole", PreflightStatus.Fail },
        { "db absent", Good(), "system_database", "database_absent", PreflightStatus.Pass },
        { "db empty", Good() with { SystemDatabase = SystemDatabaseState.EmptyDatabase }, "system_database", "database_empty", PreflightStatus.Pass },
        { "db unknown state", Good() with { SystemDatabase = SystemDatabaseState.Unknown }, "system_database", "database_unreadable", PreflightStatus.Fail },
        { "db foreign content", Good() with { SystemDatabase = SystemDatabaseState.NonEmptyWithoutJournal }, "system_database", "database_foreign_content", PreflightStatus.Fail },
        { "db journal empty", Db(), "system_database", "database_journal_empty_but_present", PreflightStatus.Fail },
        { "db prefix 1", Db([.. Prefix(1)]), "system_database", "database_upgrade_pending", PreflightStatus.Pass },
        { "db full set", Db([.. Prefix(Shipped.Count)]), "system_database", "database_up_to_date", PreflightStatus.Pass },
        { "db gap", Db(Prefix(3)[0], Prefix(3)[2]), "system_database", "database_not_a_prefix", PreflightStatus.Fail },
        { "db does not start at 1", Db(Prefix(3)[1], Prefix(3)[2]), "system_database", "database_not_a_prefix", PreflightStatus.Fail },
        { "db duplicate version", Db(Prefix(1)[0], Prefix(1)[0]), "system_database", "database_journal_invalid", PreflightStatus.Fail },
        { "db checksum mismatch", Db(new JournalEntry(1, "deadbeef")), "system_database", "database_checksum_mismatch", PreflightStatus.Fail },
        { "db newer than build", Db([.. Prefix(Shipped.Count), new JournalEntry(Shipped.Count + 1, "x")]), "system_database", "database_newer_than_build", PreflightStatus.Fail },
        { "db unknown far version", Db(new JournalEntry(Shipped.Count + 5, "x")), "system_database", "database_newer_than_build", PreflightStatus.Fail },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Each_fact_set_gives_the_documented_check_result(string name, PreflightFacts facts, string check, string code, PreflightStatus status)
    {
        var r = PostgresPreflight.Evaluate(facts, Shipped);
        Assert.True(code == Code(r, check), $"{name}: expected {code} but was {Code(r, check)}");
        Assert.Equal(status, Status(r, check));
        Assert.Equal(7, r.Count);
        // Fail closed: any Fail or Skipped result is never "passed".
        Assert.Equal(!r.Any(c => c.Status is PreflightStatus.Fail or PreflightStatus.Skipped), PostgresPreflight.Passed(r));
    }

    [Fact]
    public void The_good_baseline_passes_and_a_warning_alone_does_not_fail()
    {
        Assert.True(PostgresPreflight.Passed(PostgresPreflight.Evaluate(Good(), Shipped)));
        Assert.True(PostgresPreflight.Passed(PostgresPreflight.Evaluate(Good() with { RoleAdminConfigured = false, RoleAdmin = null }, Shipped)));
        Assert.False(PostgresPreflight.Passed([]));
    }

    [Fact]
    public void The_default_fact_set_fails_closed()
    {
        Assert.False(PostgresPreflight.Passed(PostgresPreflight.Evaluate(new PreflightFacts(), Shipped)));
    }

    [Fact]
    public void Every_code_has_an_english_and_a_distinct_arabic_message_and_no_code_is_orphaned()
    {
        var emitted = Cases().Select(c => (PreflightFacts)c[1]).SelectMany(f => PostgresPreflight.Evaluate(f, Shipped)).Select(c => c.Code).ToHashSet();
        foreach (var code in emitted)
        {
            var en = PreflightMessages.For(code, arabic: false);
            var ar = PreflightMessages.For(code, arabic: true);
            Assert.NotEqual(code, en);
            Assert.NotEqual(en, ar);
            Assert.Contains(ar, c => c is >= '؀' and <= 'ۿ');
        }
        foreach (var code in PreflightMessages.Codes) Assert.Contains(code, emitted);
        foreach (var s in Enum.GetValues<PreflightStatus>()) Assert.NotEqual(PreflightMessages.StatusLabel(s, false), PreflightMessages.StatusLabel(s, true));
    }

    [Fact]
    public async Task An_incomplete_configuration_is_reported_without_connecting_and_never_echoes_secrets()
    {
        var incomplete = new HasmDatabaseOptions { Host = "db.example.invalid", AdminUsername = "adm", AdminPassword = "S3cret-Value!" };   // no system database name
        var facts = await PostgresPreflight.ProbeAsync(incomplete);
        Assert.NotEmpty(facts.ConfigurationProblems);
        Assert.False(facts.Reachable);
        var r = PostgresPreflight.Evaluate(facts, Shipped);
        Assert.Equal(PreflightStatus.Fail, Status(r, "configuration"));
        Assert.DoesNotContain(r, c => c.Id != "configuration" && c.Status != PreflightStatus.Skipped);
        var text = string.Join("\n", r.Select(c => PreflightMessages.For(c.Code, false) + PreflightMessages.For(c.Code, true)));
        Assert.DoesNotContain("S3cret", text);
        Assert.DoesNotContain("db.example", text);
    }

    [Fact]
    public async Task An_insecure_transport_setting_without_the_explicit_opt_in_is_a_configuration_failure()
    {
        var o = new HasmDatabaseOptions { Host = "h", SystemDatabaseName = "opaque_sys_db", AdminUsername = "a", AdminPassword = "p", SslMode = Npgsql.SslMode.Disable };
        Assert.NotEmpty((await PostgresPreflight.ProbeAsync(o)).ConfigurationProblems);
    }

    [Fact]
    public async Task A_half_configured_role_admin_is_a_configuration_failure()
    {
        var o = new HasmDatabaseOptions { Host = "h", SystemDatabaseName = "opaque_sys_db", AdminUsername = "a", AdminPassword = "p", RoleAdminUsername = "r" };
        Assert.NotEmpty((await PostgresPreflight.ProbeAsync(o)).ConfigurationProblems);
    }

    [Fact]
    public async Task An_unreachable_server_is_reported_as_unreachable_without_throwing()
    {
        var o = new HasmDatabaseOptions { Host = "127.0.0.1", Port = 1, SystemDatabaseName = "opaque_sys_db", AdminUsername = "a", AdminPassword = "p-Unique-9", SslMode = Npgsql.SslMode.VerifyFull };
        var facts = await PostgresPreflight.ProbeAsync(o);
        Assert.Empty(facts.ConfigurationProblems);
        Assert.False(facts.Reachable);
        var r = PostgresPreflight.Evaluate(facts, Shipped);
        Assert.Equal("unreachable", Code(r, "reachability"));
        Assert.False(PostgresPreflight.Passed(r));
    }

    [Fact]
    public void The_probe_source_contains_no_statement_that_writes_and_prints_nothing()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "src", "backend", "Hasm.Infrastructure", "Installer", "PostgresPreflight.cs"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var src = File.ReadAllText(Path.Combine(dir!, "src", "backend", "Hasm.Infrastructure", "Installer", "PostgresPreflight.cs"));
        var sql = System.Text.RegularExpressions.Regex.Matches(src, "new NpgsqlCommand\\(\\$?\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.True(sql.Count >= 5);
        foreach (var s in sql)
            Assert.DoesNotMatch(@"(?i)\b(insert|update|delete|create|drop|alter|grant|revoke|truncate|copy)\b", s);
        Assert.Contains("default_transaction_read_only=on", src);
        Assert.DoesNotContain("Console.", src);
    }
}
