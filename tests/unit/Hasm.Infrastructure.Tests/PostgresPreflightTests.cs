using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.5 slice E3: the pure, table-driven decisions of the read-only PostgreSQL preflight (fail closed) and its bilingual messages.</summary>
public sealed class PostgresPreflightTests
{
    private static readonly IReadOnlyList<MigrationScript> Shipped = MigrationScript.LoadEmbedded();

    private static readonly AccountFacts GoodAdmin = new(false, true, false, false, false, false);
    private static readonly AccountFacts GoodRoleAdmin = new(false, false, true, false, false, false);

    private static PreflightFacts Good() => new()
    {
        Reachable = true, ServerVersionNum = 160004, ConnectionEncrypted = true, Admin = GoodAdmin, RoleAdminConfigured = true, RoleAdmin = GoodRoleAdmin,
        SystemDatabase = SystemDatabaseState.Absent, TransportVerified = true, SystemDatabaseOwnedByAdmin = true, SystemDatabasePublicAccess = false,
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
        { "admin createrole fails (Q3)", Good() with { Admin = GoodAdmin with { CanCreateRole = true } }, "admin_privileges", "admin_has_createrole", PreflightStatus.Fail },
        { "admin predefined role member", Good() with { Admin = GoodAdmin with { ElevatedRoleMember = true } }, "admin_privileges", "admin_elevated_role", PreflightStatus.Fail },
        { "admin membership unknown", Good() with { Admin = GoodAdmin with { ElevatedRoleMember = null } }, "admin_privileges", "privileges_unknown", PreflightStatus.Fail },
        { "tls encrypted but unverified", Good() with { TransportVerified = false }, "tls", "tls_unverified", PreflightStatus.Fail },
        { "tls unverified and not encrypted", Good() with { TransportVerified = false, ConnectionEncrypted = false }, "tls", "tls_not_encrypted", PreflightStatus.Fail },
        { "role admin has createdb", Good() with { RoleAdmin = GoodRoleAdmin with { CanCreateDb = true } }, "role_admin_privileges", "role_admin_too_privileged", PreflightStatus.Fail },
        { "role admin has replication", Good() with { RoleAdmin = GoodRoleAdmin with { Replication = true } }, "role_admin_privileges", "role_admin_too_privileged", PreflightStatus.Fail },
        { "role admin has bypassrls", Good() with { RoleAdmin = GoodRoleAdmin with { BypassRls = true } }, "role_admin_privileges", "role_admin_too_privileged", PreflightStatus.Fail },
        { "role admin predefined role member", Good() with { RoleAdmin = GoodRoleAdmin with { ElevatedRoleMember = true } }, "role_admin_privileges", "role_admin_too_privileged", PreflightStatus.Fail },
        { "role admin fact unknown", Good() with { RoleAdmin = GoodRoleAdmin with { CanCreateDb = null } }, "role_admin_privileges", "privileges_unknown", PreflightStatus.Fail },
        { "empty db owned by someone else", Good() with { SystemDatabase = SystemDatabaseState.EmptyDatabase, SystemDatabaseOwnedByAdmin = false }, "system_database", "database_not_owned", PreflightStatus.Fail },
        { "journaled db owned by someone else", Db(Prefix(1)[0]) with { SystemDatabaseOwnedByAdmin = false }, "system_database", "database_not_owned", PreflightStatus.Fail },
        { "existing db owner unknown", Good() with { SystemDatabase = SystemDatabaseState.EmptyDatabase, SystemDatabaseOwnedByAdmin = null }, "system_database", "database_unreadable", PreflightStatus.Fail },
        { "existing db public access warns", Good() with { SystemDatabase = SystemDatabaseState.EmptyDatabase, SystemDatabasePublicAccess = true }, "system_database", "database_public_access", PreflightStatus.Warn },
        { "existing db public access unknown", Good() with { SystemDatabase = SystemDatabaseState.EmptyDatabase, SystemDatabasePublicAccess = null }, "system_database", "database_unreadable", PreflightStatus.Fail },
        { "foreign content outranks public access", Good() with { SystemDatabase = SystemDatabaseState.NonEmptyWithoutJournal, SystemDatabasePublicAccess = true }, "system_database", "database_foreign_content", PreflightStatus.Fail },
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
    public void A_warning_alone_does_not_fail_but_every_failure_does_and_the_exit_code_distinguishes_configuration()
    {
        var warn = PostgresPreflight.Evaluate(Good() with { SystemDatabase = SystemDatabaseState.EmptyDatabase, SystemDatabasePublicAccess = true }, Shipped);
        Assert.Equal(0, PostgresPreflight.ExitCode(warn));
        Assert.Equal(0, PostgresPreflight.ExitCode(PostgresPreflight.Evaluate(Good(), Shipped)));
        Assert.Equal(3, PostgresPreflight.ExitCode(PostgresPreflight.Evaluate(new PreflightFacts { ConfigurationProblems = ["x"] }, Shipped)));
        Assert.Equal(1, PostgresPreflight.ExitCode(PostgresPreflight.Evaluate(Good() with { Reachable = false }, Shipped)));
        Assert.Equal(1, PostgresPreflight.ExitCode(PostgresPreflight.Evaluate(Good() with { TransportVerified = false }, Shipped)));
        Assert.Equal(1, PostgresPreflight.ExitCode([]));
    }

    [Fact]
    public void The_console_is_switched_to_utf8_for_arabic_output()
    {
        var before = Console.OutputEncoding;
        try
        {
            Console.OutputEncoding = System.Text.Encoding.ASCII;
            PreflightConsole.EnsureUtf8();
            Assert.Equal(65001, Console.OutputEncoding.CodePage);
        }
        finally { Console.OutputEncoding = before; }
    }

    private static string ProbeSource()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "src", "backend", "Hasm.Infrastructure", "Installer", "PostgresPreflight.cs"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!, "src", "backend", "Hasm.Infrastructure", "Installer", "PostgresPreflight.cs"));
    }

    [Fact]
    public void The_probe_source_passes_the_read_only_guard_and_the_guard_catches_each_known_mutation()
    {
        var src = ProbeSource();
        Assert.Empty(ReadOnlyProbeGuard.Violations(src));

        string Mutate(string from, string to) { Assert.Contains(from, src); return src.Replace(from, to); }
        var mutations = new Dictionary<string, string>
        {
            ["DROP inside the concatenated multi-line query"] = Mutate("\"+ (SELECT count(*) FROM pg_catalog.pg_proc p", "\"DROP TABLE x; \" + \"+ (SELECT count(*) FROM pg_catalog.pg_proc p"),
            ["CommandText assignment"] = Mutate("await using var cmd = new NpgsqlCommand(\"SELECT ssl", "await using var cmd = new NpgsqlCommand(\"SELECT ssl"
                + " FROM pg_catalog.pg_stat_ssl WHERE pid = pg_catalog.pg_backend_pid()\", conn); cmd.CommandText = \"DROP TABLE x\"; var unused = new NpgsqlCommand(\"SELECT 1"),
            ["read-only option only in a comment"] = Mutate("Options = \"-c default_transaction_read_only=on\", ", "/* Options = \"-c default_transaction_read_only=on\" */ "),
            ["read-only option switched off"] = Mutate("default_transaction_read_only=on", "default_transaction_read_only=off"),
            ["set_config"] = Mutate("SELECT ssl FROM", "SELECT set_config('default_transaction_read_only','off',false), ssl FROM"),
            ["a second connection outside OpenReadOnlyAsync"] = Mutate("private static async Task<bool?> ReadEncryptedAsync", "private static NpgsqlConnection Other() => new NpgsqlConnection(\"\");\n    private static async Task<bool?> ReadEncryptedAsync"),
            ["NpgsqlBatch"] = Mutate("private static async Task<bool?> ReadEncryptedAsync", "private static object B() => new NpgsqlBatch();\n    private static async Task<bool?> ReadEncryptedAsync"),
            ["ExecuteNonQuery"] = Mutate("return await cmd.ExecuteScalarAsync(ct) is bool b", "await cmd.ExecuteNonQueryAsync(ct); return await cmd.ExecuteScalarAsync(ct) is bool b"),
            ["BEGIN READ WRITE"] = Mutate("SELECT ssl FROM", "BEGIN READ WRITE; SELECT ssl FROM"),
            ["START TRANSACTION READ WRITE"] = Mutate("SELECT ssl FROM", "START TRANSACTION READ WRITE"),
            ["SELECT INTO"] = Mutate("SELECT ssl FROM", "SELECT ssl INTO hasm_x FROM"),
            ["dblink"] = Mutate("SELECT ssl FROM", "SELECT dblink_exec('x','y'), ssl FROM"),
            ["target-typed new connection"] = Mutate("private static async Task<bool?> ReadEncryptedAsync", "private static NpgsqlConnection T() { NpgsqlConnection c = new(\"\"); return c; }\n    private static async Task<bool?> ReadEncryptedAsync"),
            ["CloneWith"] = Mutate("private static async Task<bool?> ReadEncryptedAsync", "private static object W(NpgsqlConnection c) => c.CloneWith(\"Options=\");\n    private static async Task<bool?> ReadEncryptedAsync"),
            ["ChangeDatabase"] = Mutate("private static async Task<bool?> ReadEncryptedAsync", "private static void D(NpgsqlConnection c) => c.ChangeDatabase(\"x\");\n    private static async Task<bool?> ReadEncryptedAsync"),
            ["Options nulled after the builder"] = Mutate("var conn = new NpgsqlConnection(b.ConnectionString);", "b.Options = null; var conn = new NpgsqlConnection(b.ConnectionString);"),
            ["option text moved to another property"] = Mutate("Options = \"-c default_transaction_read_only=on\", ", "ApplicationName = \"-c default_transaction_read_only=on\", Options = \"\", "),
            ["Activator"] = Mutate("private static async Task<bool?> ReadEncryptedAsync", "private static object A() => Activator.CreateInstance(typeof(NpgsqlConnection));\n    private static async Task<bool?> ReadEncryptedAsync"),
            ["connection created with a namespace prefix"] = Mutate("private static async Task<bool?> ReadEncryptedAsync", "private static object X() => new Npgsql.NpgsqlConnection(\"\");\n    private static async Task<bool?> ReadEncryptedAsync"),
            ["using static"] = Mutate("using Npgsql;", "using Npgsql;\nusing static System.Math;"),
            ["using alias"] = Mutate("using Npgsql;", "using Npgsql;\nusing C = Npgsql.NpgsqlConnection;"),
            ["builder indexer"] = Mutate("var conn = new NpgsqlConnection(b.ConnectionString);", "b[\"Options\"] = \"\"; var conn = new NpgsqlConnection(b.ConnectionString);"),
            ["builder Remove"] = Mutate("var conn = new NpgsqlConnection(b.ConnectionString);", "b.Remove(\"Options\"); var conn = new NpgsqlConnection(b.ConnectionString);"),
            ["READ WRITE as the only forbidden word"] = Mutate("SELECT ssl FROM", "SELECT ssl READ  WRITE FROM"),
            ["command text not starting with SELECT or SHOW"] = Mutate("new NpgsqlCommand(\"SELECT ssl FROM", "new NpgsqlCommand(\"VALUES (pg_catalog.pg_stat_reset()) -- \" + \"SELECT ssl FROM"),
            ["command text from a variable"] = Mutate("private static async Task<bool?> ReadEncryptedAsync", "private static object V(string sql, NpgsqlConnection c) => new NpgsqlCommand(sql, c);\n    private static async Task<bool?> ReadEncryptedAsync"),
            ["console output"] = Mutate("private static async Task<bool?> ReadEncryptedAsync", "private static void P() => Console.WriteLine(1);\n    private static async Task<bool?> ReadEncryptedAsync"),
        };
        foreach (var (name, mutated) in mutations)
            Assert.True(ReadOnlyProbeGuard.Violations(mutated).Count > 0, $"the guard missed the mutation: {name}");
    }
}

/// <summary>
/// Scanner for the read-only guarantee of the probe. It tokenises the C# source (comments removed, every string literal collected) and reports: any literal of the probe part
/// with a write/side-effect keyword, any CommandText assignment, NpgsqlBatch, ExecuteNonQuery, console output, a connection not opened through OpenReadOnlyAsync, and a missing read-only
/// startup option in CODE (not in a comment).
/// </summary>
internal static class ReadOnlyProbeGuard
{
    private static readonly System.Text.RegularExpressions.Regex Forbidden = new(
        @"\b(insert|update|delete|drop|create|alter|grant|revoke|truncate|copy|call|do|lock|set|set_config|listen|notify|vacuum|analyze|refresh|reindex|cluster|discard|reset|merge|execute|prepare|begin|start|transaction|commit|rollback|savepoint|into|read\s+write|dblink\w*|pg_terminate_backend|pg_cancel_backend|pg_reload_conf|pg_sleep|pg_advisory\w*|lo_\w+|nextval|setval)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private const string ReadOnlyOption = "-c default_transaction_read_only=on";

    public static (string Code, List<string> Literals) Tokenise(string src)
    {
        var code = new System.Text.StringBuilder(); var literals = new List<string>();
        for (var i = 0; i < src.Length;)
        {
            var c = src[i];
            if (c == '/' && i + 1 < src.Length && src[i + 1] == '/') { while (i < src.Length && src[i] != '\n') i++; continue; }
            if (c == '/' && i + 1 < src.Length && src[i + 1] == '*') { var e = src.IndexOf("*/", i + 2, StringComparison.Ordinal); i = e < 0 ? src.Length : e + 2; continue; }
            if (c == '"' || ((c == '$' || c == '@') && i + 1 < src.Length && (src[i + 1] == '"' || src[i + 1] == '$' || src[i + 1] == '@')))
            {
                while (src[i] != '"') i++;
                var verbatim = i > 0 && (src[i - 1] == '@' || (i > 1 && src[i - 2] == '@'));
                i++; var sb = new System.Text.StringBuilder();
                while (i < src.Length)
                {
                    if (!verbatim && src[i] == '\\') { sb.Append(src, i, Math.Min(2, src.Length - i)); i += 2; continue; }
                    if (src[i] == '"') { if (verbatim && i + 1 < src.Length && src[i + 1] == '"') { sb.Append('"'); i += 2; continue; } break; }
                    sb.Append(src[i++]);
                }
                i++; literals.Add(sb.ToString()); code.Append('"').Append(literals.Count - 1).Append('"'); continue;
            }
            if (c == '\'' ) { code.Append(c); i++; while (i < src.Length && src[i] != '\'') { if (src[i] == '\\') i++; i++; } code.Append('\''); i++; continue; }
            code.Append(c); i++;
        }
        return (code.ToString(), literals);
    }

    public static List<string> Violations(string src)
    {
        var v = new List<string>();
        var marker = src.IndexOf("public static class PreflightMessages", StringComparison.Ordinal);
        var probe = marker < 0 ? src : src[..marker];
        var (code, literals) = Tokenise(probe);
        // the one literal allowed to mention a transaction setting is the exact read-only startup option; every other literal must be one single statement
        foreach (var l in literals.Where(l => l != ReadOnlyOption && (Forbidden.IsMatch(l) || l.Contains(';')))) v.Add("forbidden keyword or ';' in a literal: " + l);
        // the read-only option must be assigned in code, exactly once, and as the exact option
        if (literals.Count(l => l == "-c default_transaction_read_only=on") != 1) v.Add("the exact read-only startup option literal is not present exactly once");
        var assigned = System.Text.RegularExpressions.Regex.Match(code, @"\bOptions\s*=\s*""(\d+)""");
        if (!assigned.Success || literals[int.Parse(assigned.Groups[1].Value)] != ReadOnlyOption)
            v.Add("the read-only startup option is not what is assigned to Options");
        if (literals.Any(l => l.Contains("default_transaction_read_only", StringComparison.OrdinalIgnoreCase) && l != "-c default_transaction_read_only=on")) v.Add("another default_transaction_read_only literal");
        foreach (var banned in new[] { "Activator", "using static", ".Remove(", "CloneWith", ".Clone(", "ChangeDatabase", "CommandText", "NpgsqlBatch", "ExecuteNonQuery", "BeginTransaction", "Console.", "NpgsqlDataSource", "NpgsqlCopy", "File.", "Process." })
            if (code.Contains(banned, StringComparison.Ordinal)) v.Add("banned token: " + banned);
        // alias directives (they could hide a connection type), the builder indexer (it could rewrite Options) and a literal-free way of calling the builder
        if (System.Text.RegularExpressions.Regex.IsMatch(code, @"\busing\s+\w+\s*=")) v.Add("a using alias is not allowed in the probe");
        if (System.Text.RegularExpressions.Regex.IsMatch(code, @"\bb\s*\[")) v.Add("the connection string builder indexer is not allowed in the probe");
        if (System.Text.RegularExpressions.Regex.Matches(code, @"\bOptions\s*=[^=]").Count != 1) v.Add("Options is assigned other than exactly once");
        if (System.Text.RegularExpressions.Regex.IsMatch(code, @"\bnew\s*\(")) v.Add("target-typed new(...) is not allowed in the probe (it could create a connection unseen)");
        // every connection is created in OpenReadOnlyAsync only
        var creations = System.Text.RegularExpressions.Regex.Matches(code, @"NpgsqlConnection\s*\(").Count; // any prefix (new Npgsql.NpgsqlConnection(...) included)
        var inOpen = code.IndexOf("OpenReadOnlyAsync(string connectionString", StringComparison.Ordinal);
        if (creations != 1 || inOpen < 0 || code.IndexOf("new NpgsqlConnection(", StringComparison.Ordinal) < inOpen) v.Add("a connection is created outside OpenReadOnlyAsync");
        // allow-list: every command is built from string literals only (concatenated or interpolated) and its text starts with SELECT or SHOW
        var commandCreations = System.Text.RegularExpressions.Regex.Matches(code, @"NpgsqlCommand\s*\(").Count;
        var commands = System.Text.RegularExpressions.Regex.Matches(code, @"new\s+NpgsqlCommand\s*\(\s*(?<arg>[^,]*?)\s*,");
        if (commands.Count != commandCreations) v.Add("a command is created in a form the guard cannot read");
        foreach (System.Text.RegularExpressions.Match m in commands)
        {
            var arg = m.Groups["arg"].Value;
            if (!System.Text.RegularExpressions.Regex.IsMatch(arg, @"^""\d+""(\s*\+\s*""\d+"")*$")) { v.Add("command text is not made only of string literals: " + arg); continue; }
            var text = string.Concat(System.Text.RegularExpressions.Regex.Matches(arg, @"\d+").Select(d => literals[int.Parse(d.Value)]));
            if (!System.Text.RegularExpressions.Regex.IsMatch(text, @"^\s*(SELECT|SHOW)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) v.Add("command text does not start with SELECT or SHOW: " + text);
        }
        if (literals.Count(l => l.Contains("SELECT", StringComparison.Ordinal) && l.TrimStart().StartsWith("SELECT", StringComparison.Ordinal)) < 5) v.Add("fewer SELECT statements than expected");
        return v;
    }
}
