using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Migration guard hardening (owner decision 2026-11-21, Q5): unsafe trigger switching, replacement of a function of an earlier
/// migration, and the statements that would neutralize a guard or hide a statement from the check. Design: docs/MIGRATION-GUARD.md.
/// </summary>
public class MigrationGuardTests
{
    private static MigrationScript P(string sql, string name = "0002_x.sql") => MigrationScript.Parse(name, sql);
    private static string Refused(string sql) => Assert.Throws<MigrationException>(() => P(sql)).Message;

    // ---------------------------------------------------------------- positive: everything that exists stays accepted

    [Fact]
    public void Every_embedded_migration_of_both_sets_is_still_accepted()
    {
        Assert.True(MigrationScript.LoadEmbedded().Count >= 33);
        Assert.True(MigrationScript.LoadEmbeddedCompany().Count >= 32);
    }

    [Fact]
    public void Every_existing_trigger_switch_is_a_matched_pair_on_the_same_table_and_trigger()
    {
        // Independent of the guard's own parser: each DISABLE line of the system set has its ENABLE twin later in the same file.
        var pairs = 0;
        foreach (var script in MigrationScript.LoadEmbedded().Concat(MigrationScript.LoadEmbeddedCompany()))
        {
            var lines = script.Sql.Split('\n').Select(l => l.Trim()).ToList();
            for (var i = 0; i < lines.Count; i++)
            {
                if (!lines[i].Contains("DISABLE TRIGGER", StringComparison.Ordinal) || lines[i].StartsWith("--", StringComparison.Ordinal)) continue;
                var twin = lines[i].Replace("DISABLE TRIGGER", "ENABLE TRIGGER", StringComparison.Ordinal);
                Assert.Contains(twin, lines.Skip(i + 1));
                pairs++;
            }
        }
        Assert.True(pairs >= 30, $"expected the 30 known pairs, found {pairs}");
    }

    [Theory]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a;\nINSERT INTO t_a VALUES (1);\nALTER TABLE t_a ENABLE TRIGGER r_a;")]
    [InlineData("alter table t_a disable trigger r_a; update t_a set x = 1; alter table t_a enable trigger r_a;")]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; ALTER TABLE t_b DISABLE TRIGGER r_b; SELECT 1; ALTER TABLE t_b ENABLE TRIGGER r_b; ALTER TABLE t_a ENABLE TRIGGER r_a;")]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; SELECT 1; ALTER TABLE t_a ENABLE TRIGGER r_a; ALTER TABLE t_a DISABLE TRIGGER r_a; SELECT 2; ALTER TABLE t_a ENABLE TRIGGER r_a;")]
    [InlineData("ALTER TABLE public.t_a DISABLE TRIGGER r_a; SELECT 1; ALTER TABLE PUBLIC.T_A ENABLE TRIGGER R_A;")]
    [InlineData("ALTER TABLE \"T a\" DISABLE TRIGGER \"R a\"; SELECT 1; ALTER TABLE \"T a\" ENABLE TRIGGER \"R a\";")]
    [InlineData("ALTER TABLE t_a /* why */ DISABLE -- now\n TRIGGER r_a; SELECT 1; ALTER TABLE t_a ENABLE TRIGGER r_a;")]
    [InlineData("ALTER TABLE t_a ENABLE TRIGGER r_a;")]                                  // a plain ENABLE only restores protection
    public void A_paired_disable_and_enable_of_the_same_trigger_on_the_same_table_is_accepted(string sql) => P(sql);

    [Theory]
    [InlineData("-- ALTER TABLE t DISABLE TRIGGER ALL;\nCREATE TABLE x (a int);")]
    [InlineData("/* ALTER TABLE t DISABLE TRIGGER ALL; SET session_replication_role = replica; */ CREATE TABLE x (a int);")]
    [InlineData("/* outer /* nested ALTER FUNCTION f() RENAME TO g */ still a comment: DISABLE TRIGGER */ CREATE TABLE x (a int);")]
    [InlineData("CREATE FUNCTION f() RETURNS trigger LANGUAGE plpgsql AS $$\nBEGIN\n  -- never DISABLE TRIGGER here, never EXECUTE 'x'\n  RETURN NEW;\nEND;\n$$;")]
    [InlineData("SELECT '*/' /* '; ALTER TABLE t_a DISABLE TRIGGER r_a; -- */;")]              // the string closes first, the rest is one block comment
    public void Guarded_words_inside_a_real_comment_are_ignored(string sql) => P(sql);

    [Theory]
    [InlineData("CREATE TRIGGER r BEFORE UPDATE ON t FOR EACH ROW EXECUTE FUNCTION f();")]
    [InlineData("CREATE TRIGGER r BEFORE UPDATE ON t FOR EACH ROW EXECUTE PROCEDURE f();")]
    [InlineData("REVOKE EXECUTE ON FUNCTION f() FROM PUBLIC; GRANT EXECUTE ON FUNCTION f() TO r;")]
    [InlineData("INSERT INTO p VALUES ('company.attachmentretention.execute');")]
    [InlineData("CREATE FUNCTION f(a int) RETURNS int LANGUAGE sql AS $body$ SELECT $1 + 1 $body$; CREATE OR REPLACE FUNCTION f(a int) RETURNS int LANGUAGE sql AS $$ SELECT 2 $$;")]
    [InlineData("DO $$ BEGIN IF NOT EXISTS (SELECT 1) THEN RAISE EXCEPTION 'it''s wrong'; END IF; END; $$;")]
    [InlineData("COMMENT ON TABLE t IS $$it's a table$$;")]
    public void Ordinary_statements_are_accepted(string sql) => P(sql);

    // ---------------------------------------------------------------- negative: unsafe trigger switching

    [Theory]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a;")]                                                             // never re-enabled
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; UPDATE t_a SET x = 1;")]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; ALTER TABLE t_a ENABLE TRIGGER r_b;")]                         // another trigger
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; ALTER TABLE t_b ENABLE TRIGGER r_a;")]                         // another table
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; ALTER TABLE other.t_a ENABLE TRIGGER r_a;")]                   // another schema
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER \"R_A\"; ALTER TABLE t_a ENABLE TRIGGER r_a;")]                     // a different (quoted) name
    [InlineData("ALTER TABLE t_a ENABLE TRIGGER r_a; ALTER TABLE t_a DISABLE TRIGGER r_a;")]                         // the ENABLE is not LATER
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; ALTER TABLE t_a DISABLE TRIGGER r_a; ALTER TABLE t_a ENABLE TRIGGER r_a;")]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; ALTER TABLE t_a ENABLE TRIGGER r_a; ALTER TABLE t_a DISABLE TRIGGER r_a;")]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER ALL;")]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER ALL; SELECT 1; ALTER TABLE t_a ENABLE TRIGGER ALL;")]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER USER; SELECT 1; ALTER TABLE t_a ENABLE TRIGGER USER;")]
    [InlineData("ALTER TABLE t_a ENABLE TRIGGER ALL;")]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; ALTER TABLE t_a ENABLE REPLICA TRIGGER r_a;")]                 // fires only in replica mode: effectively off
    [InlineData("ALTER TABLE t_a ENABLE REPLICA TRIGGER r_a;")]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; ALTER TABLE t_a ENABLE ALWAYS TRIGGER r_a;")]                  // not the state it was in
    [InlineData("ALTER TABLE t_a ENABLE ALWAYS TRIGGER r_a;")]
    [InlineData("ALTER TABLE t_a DISABLE RULE u_a;")]
    [InlineData("ALTER TABLE t_a DISABLE RULE u_a; ALTER TABLE t_a ENABLE RULE u_a;")]
    [InlineData("ALTER TABLE ONLY t_a DISABLE TRIGGER r_a; ALTER TABLE ONLY t_a ENABLE TRIGGER r_a;")]               // not the canonical form
    [InlineData("ALTER TABLE IF EXISTS t_a DISABLE TRIGGER r_a; ALTER TABLE IF EXISTS t_a ENABLE TRIGGER r_a;")]
    [InlineData("ALTER TABLE t_a ADD COLUMN z int, DISABLE TRIGGER r_a; ALTER TABLE t_a ENABLE TRIGGER r_a;")]       // several actions in one statement
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a, ENABLE TRIGGER r_a, DISABLE TRIGGER r_a;")]
    [InlineData("ALTER FOREIGN TABLE t_a DISABLE TRIGGER r_a;")]
    [InlineData("DO $$ BEGIN ALTER TABLE t_a DISABLE TRIGGER r_a; END; $$;")]                                        // inside a block
    [InlineData("DO $$ BEGIN ALTER TABLE t_a DISABLE TRIGGER r_a; END; $$; ALTER TABLE t_a ENABLE TRIGGER r_a;")]
    [InlineData("CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS $$ BEGIN ALTER TABLE t_a DISABLE TRIGGER r_a; END; $$;")]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; DO $$ BEGIN ALTER TABLE t_a ENABLE TRIGGER r_a; END; $$;")]
    public void Unsafe_trigger_switching_is_refused(string sql) => Assert.Contains("not allowed", Refused(sql));

    // ---------------------------------------------------------------- negative: other ways to neutralize a guard

    [Theory]
    [InlineData("SET session_replication_role = replica;")]
    [InlineData("SET LOCAL session_replication_role TO 'replica';")]
    [InlineData("SELECT set_config('session_replication_role', 'replica', true);")]
    [InlineData("ALTER DATABASE d SET session_replication_role = replica;")]
    [InlineData("DO $$ BEGIN PERFORM set_config('session_replication_role', 'replica', true); END; $$;")]
    [InlineData("SET standard_conforming_strings = off;")]
    [InlineData("SET backslash_quote = on;")]
    [InlineData("ALTER FUNCTION f() RENAME TO g;")]
    [InlineData("ALTER FUNCTION f() SET SCHEMA other;")]
    [InlineData("ALTER FUNCTION f() SET search_path = evil;")]
    [InlineData("ALTER PROCEDURE f() RENAME TO g;")]
    [InlineData("ALTER ROUTINE f() OWNER TO r;")]
    [InlineData("ALTER TRIGGER r_a ON t_a RENAME TO r_b;")]
    [InlineData("ALTER EVENT TRIGGER e DISABLE;")]
    [InlineData("CREATE OR REPLACE TRIGGER r_a BEFORE UPDATE ON t_a FOR EACH ROW EXECUTE FUNCTION harmless();")]
    [InlineData("CREATE OR REPLACE CONSTRAINT TRIGGER r_a AFTER UPDATE ON t_a FOR EACH ROW EXECUTE FUNCTION harmless();")]
    [InlineData("CREATE RULE u AS ON INSERT TO t_a DO INSTEAD NOTHING;")]
    [InlineData("CREATE OR REPLACE RULE u AS ON UPDATE TO t_a DO INSTEAD NOTHING;")]
    [InlineData("DO $$ BEGIN EXECUTE 'ALTER TABLE t_a DISA' || 'BLE TRIGGER r_a'; END; $$;")]                        // dynamic SQL cannot be read
    [InlineData("DO $$ BEGIN EXECUTE format('CREATE OR REPLACE FUNCTION %I() RETURNS trigger LANGUAGE plpgsql AS %L', 'f', 'x'); END; $$;")]
    [InlineData("CREATE FUNCTION f(q text) RETURNS void LANGUAGE plpgsql AS $$ BEGIN EXECUTE q; END; $$;")]
    [InlineData("PREPARE p AS SELECT 1; EXECUTE p;")]
    [InlineData("CREATE FUNCTION f() RETURNS void LANGUAGE plpython3u AS $$ pass $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS void LANGUAGE 'plpgsql' AS $$ BEGIN END; $$;")]                         // quoted language name: not canonical
    [InlineData("DO LANGUAGE plperl $$ 1; $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT 1; END;")]
    [InlineData("CREATE TABLE a (x int); COMMIT; ALTER TABLE t_a DISABLE TRIGGER r_a;")]
    [InlineData("COMMIT;")]
    [InlineData("ROLLBACK;")]
    [InlineData("BEGIN; SELECT 1;")]
    [InlineData("START TRANSACTION;")]
    [InlineData("SAVEPOINT s;")]
    [InlineData("END;")]
    public void Statements_that_could_neutralize_a_guard_or_escape_the_check_are_refused(string sql) => Assert.Contains("not allowed", Refused(sql));

    // ---------------------------------------------------------------- review findings (independent review of PR 188)

    [Theory]
    // H1: a plpgsql variable may be called "function" or "procedure"; "EXECUTE function" is then dynamic SQL, not a trigger clause
    [InlineData("DO $$ DECLARE function text := 'ALTER TABLE t DISA' || 'BLE TRIGGER tg'; BEGIN EXECUTE function; END $$;")]
    [InlineData("DO $$ DECLARE procedure text := 'ALTER TABLE t DISA' || 'BLE TRIGGER tg'; BEGIN EXECUTE procedure; END $$;")]
    [InlineData("DO $$ BEGIN EXECUTE function('ALTER TABLE t DISA' || 'BLE TRIGGER tg'); END $$;")]
    [InlineData("DO $$ BEGIN EXECUTE procedure('x'); END $$;")]
    [InlineData("DO $$ DECLARE function text := 'x'; BEGIN EXECUTE function || 'y'; END $$;")]
    [InlineData("DO $$ DECLARE function text := 'x'; BEGIN EXECUTE function USING 1; END $$;")]
    [InlineData("DO $$ DECLARE \"on\" text := 'x'; BEGIN EXECUTE on; END $$;")]
    [InlineData("DO $$ BEGIN EXECUTE FUNCTION f(); END $$;")]                                                        // the accepted phrase, but not in a CREATE TRIGGER
    [InlineData("DO $$ BEGIN CREATE TRIGGER r BEFORE UPDATE ON t FOR EACH ROW EXECUTE FUNCTION f(); END $$;")]       // nor inside a block
    [InlineData("SELECT 1; EXECUTE FUNCTION f();")]
    [InlineData("CREATE TRIGGER r BEFORE UPDATE ON t FOR EACH ROW EXECUTE FUNCTION f(); EXECUTE p;")]
    [InlineData("CREATE TRIGGER r BEFORE UPDATE ON t FOR EACH ROW EXECUTE f();")]
    [InlineData("CREATE FUNCTION g() RETURNS void LANGUAGE plpgsql AS $$ DECLARE function text; BEGIN EXECUTE function; END $$;")]
    [InlineData("EXECUTE ON;")]
    public void Execute_is_accepted_only_as_a_trigger_function_clause_or_a_privilege(string sql) => Assert.Contains("EXECUTE", Refused(sql));

    [Fact]
    public void Every_existing_EXECUTE_is_one_of_the_two_accepted_forms()
    {
        var uses = 0;
        foreach (var script in MigrationScript.LoadEmbedded().Concat(MigrationScript.LoadEmbeddedCompany()))
        {
            var code = System.Text.RegularExpressions.Regex.Replace(script.Sql, "--[^\n]*", "");
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(code, @"\bEXECUTE\b\s+(\w+)\s+\w+\s*\("))
            {
                Assert.Equal("FUNCTION", m.Groups[1].Value);
                uses++;
            }
        }
        Assert.True(uses >= 286, $"expected the 286 known trigger clauses, found {uses}");
    }

    [Theory]
    // M1: nothing may decide which "=" or which function an unqualified name means
    [InlineData("SET search_path = evil, pg_catalog;")]
    [InlineData("SET LOCAL search_path TO evil;")]
    [InlineData("ALTER ROLE r SET search_path = evil, pg_catalog;")]
    [InlineData("ALTER DATABASE d SET search_path = evil;")]
    [InlineData("ALTER ROLE r IN DATABASE d SET search_path = evil;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql SET search_path = evil AS $$ SELECT 1 $$;")]
    [InlineData("CREATE OPERATOR evil.= (LEFTARG = oid, RIGHTARG = oid, FUNCTION = evil.never);")]
    [InlineData("DO $$ BEGIN CREATE OPERATOR evil.= (LEFTARG = oid, RIGHTARG = oid, FUNCTION = evil.never); END $$;")]
    // M2: a setting changed through a function call, whatever the setting
    [InlineData("SELECT set_config('search_' || 'path', 'evil', false);")]
    [InlineData("SELECT pg_catalog.set_config('session_' || 'replication_role', 'replica', true);")]
    [InlineData("DO $$ BEGIN PERFORM set_config ('x' || 'y', 'z', true); END $$;")]
    // M3: direct catalog writes
    [InlineData("UPDATE pg_trigger SET tgenabled = 'D';")]
    [InlineData("UPDATE pg_catalog.pg_trigger SET tgenabled = 'D';")]
    [InlineData("UPDATE ONLY pg_catalog . pg_trigger SET tgenabled = 'D';")]
    [InlineData("UPDATE \"pg_trigger\" SET tgenabled = 'D';")]
    [InlineData("UPDATE \"pg_catalog\".\"pg_trigger\" SET tgenabled = 'D';")]
    [InlineData("update pg_proc set prosrc = 'begin return new; end';")]
    [InlineData("INSERT INTO pg_catalog.pg_depend SELECT 1;")]
    [InlineData("INSERT INTO pg_attrdef VALUES (1);")]
    [InlineData("DELETE FROM pg_trigger;")]
    [InlineData("MERGE INTO pg_trigger t USING s ON true WHEN MATCHED THEN UPDATE SET tgenabled = 'D';")]
    [InlineData("COPY pg_trigger FROM STDIN;")]
    [InlineData("DO $$ BEGIN UPDATE pg_trigger SET tgenabled = 'D'; END $$;")]
    // L1: COPY in any form, extensions
    [InlineData("COPY t FROM '/etc/passwd';")]
    [InlineData("COPY t TO PROGRAM 'sh';")]
    [InlineData("COPY (SELECT 1) TO STDOUT;")]
    [InlineData("CREATE EXTENSION plpython3u;")]
    [InlineData("CREATE EXTENSION IF NOT EXISTS pgcrypto;")]
    // L4: MERGE (it can delete without the words DELETE FROM)
    [InlineData("MERGE INTO t USING s ON t.a = s.a WHEN MATCHED THEN DELETE;")]
    [InlineData("MERGE INTO t USING s ON t.a = s.a WHEN NOT MATCHED THEN INSERT VALUES (1);")]
    public void Settings_operators_catalog_writes_copy_extensions_and_merge_are_refused(string sql) => Assert.Contains("not allowed", Refused(sql));

    [Theory]
    // M2: an identifier written with Unicode escapes can spell a guarded name without the guard seeing it
    [InlineData("ALTER TABLE t DISABLE TRIGGER U&\"\\0061ll\";")]
    [InlineData("CREATE OR REPLACE FUNCTION U&\"f\\005fguard\"() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;")]
    [InlineData("SELECT 1 AS u&\"x\";")]
    [InlineData("DO $$ BEGIN PERFORM U&\"set\\005fconfig\"('a', 'b', true); END $$;")]
    // L3: a "$" that may or may not open a dollar quote
    [InlineData("SELECT 1$$; ALTER TABLE t DISABLE TRIGGER r; --$$;")]
    [InlineData("SELECT $$a$$$$; ALTER TABLE t DISABLE TRIGGER r; --$$;")]
    [InlineData("SELECT $a$ x $a$$b$; ALTER TABLE t DISABLE TRIGGER r; --$b$;")]
    [InlineData("SELECT 1$x$; ALTER TABLE t DISABLE TRIGGER r; --$x$;")]
    public void Unicode_escaped_identifiers_and_ambiguous_dollar_quotes_are_refused(string sql) => Assert.Contains("cannot be read safely", Refused(sql));

    [Fact]
    public void Unicode_escaped_string_literals_stay_accepted_and_parameters_are_not_dollar_quotes()
    {
        P("INSERT INTO t VALUES (U&'\\0627\\0644');");                              // company 0004 seeds an Arabic name this way
        P("CREATE FUNCTION f(a int, b int) RETURNS int LANGUAGE sql AS $$ SELECT $1+$2 $$;");
    }

    [Theory]
    // L2: names are compared part by part; a quoted name that contains a dot is one part, not schema.table
    [InlineData("ALTER TABLE \"a.b\" DISABLE TRIGGER r; ALTER TABLE a.b ENABLE TRIGGER r;")]
    [InlineData("ALTER TABLE a.b DISABLE TRIGGER r; ALTER TABLE \"a.b\" ENABLE TRIGGER r;")]
    [InlineData("ALTER TABLE a.\"b.c\" DISABLE TRIGGER r; ALTER TABLE \"a.b\".c ENABLE TRIGGER r;")]
    public void A_quoted_name_with_a_dot_is_not_confused_with_a_qualified_name(string sql) => Assert.Contains("does not re-enable", Refused(sql));

    [Fact]
    public void A_quoted_trigger_called_all_is_a_name_but_is_refused_like_the_keyword_only_when_unquoted()
    {
        Assert.Contains("TRIGGER ALL", Refused("ALTER TABLE t DISABLE TRIGGER all; ALTER TABLE t ENABLE TRIGGER all;"));
        Assert.Contains("TRIGGER USER", Refused("ALTER TABLE t DISABLE TRIGGER User; ALTER TABLE t ENABLE TRIGGER User;"));
        P("ALTER TABLE t DISABLE TRIGGER \"all\"; SELECT 1; ALTER TABLE t ENABLE TRIGGER \"all\";");
    }

    [Fact]
    public void A_function_in_a_quoted_schema_with_a_dot_is_compared_by_its_function_name()
    {
        var first = P(Create, "0001_a.sql");
        var later = P("CREATE OR REPLACE FUNCTION \"x.y\".f_guard() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;", "0002_b.sql");
        Assert.Throws<MigrationException>(() => MigrationScript.Validate([first, later]));
        // "x.f_guard" in quotes is ONE name, a different function: not a replacement of f_guard.
        MigrationScript.Validate([first, P("CREATE OR REPLACE FUNCTION \"x.f_guard\"() RETURNS int LANGUAGE sql AS $$ SELECT 1 $$;", "0002_b.sql")]);
    }

    // ---------------------------------------------------------------- review round 2 (residuals of M2 and M3, L9)

    [Theory]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql SECURITY DEFINER AS $$ SELECT 1 $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS int SECURITY DEFINER LANGUAGE sql AS $$ SELECT 1 $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql EXTERNAL SECURITY DEFINER AS $$ SELECT 1 $$;")]
    [InlineData("CREATE PROCEDURE p() LANGUAGE sql SECURITY DEFINER AS $$ SELECT 1 $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql Security Definer AS $$ SELECT 1 $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql security definer AS $$ SELECT 1 $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql SECURITY\nDEFINER AS $$ SELECT 1 $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql SECURITY\r\n   \t  DEFINER AS $$ SELECT 1 $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql SECURITY /* why */ DEFINER AS $$ SELECT 1 $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql SECURITY -- why\n DEFINER AS $$ SELECT 1 $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql SET search_path = pg_catalog, pg_temp SECURITY DEFINER AS $$ SELECT 1 $$;")]
    [InlineData("SELECT 'SECURITY DEFINER';")]
    public void SECURITY_DEFINER_is_refused_in_every_spelling(string sql) => Assert.Matches("(?i)SECURITY DEFINER|search_path", Refused(sql));

    [Theory]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql SECURITY INVOKER AS $$ SELECT 1 $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql AS $$ SELECT 1 $$;")]
    [InlineData("-- SECURITY DEFINER is a comment here\nCREATE TABLE x (a int);")]
    [InlineData("/* a function that is SECURITY DEFINER would be refused */ CREATE TABLE x (a int);")]
    [InlineData("CREATE TABLE security_definer (a int);")]
    [InlineData("CREATE TABLE x (security int, definer int);")]
    public void Security_invoker_the_default_and_comments_are_not_refused(string sql) => P(sql);

    [Fact]
    public void Every_SECURITY_DEFINER_spelling_is_refused_by_the_SECURITY_DEFINER_rule_itself()
    {
        // the hardened form carries search_path, which is refused first; every OTHER spelling must be refused for the SECURITY DEFINER words, not for another reason
        foreach (var sql in new[]
        {
            "CREATE FUNCTION f() RETURNS int LANGUAGE sql SECURITY DEFINER AS $$ SELECT 1 $$;", "CREATE FUNCTION f() RETURNS int LANGUAGE sql EXTERNAL SECURITY DEFINER AS $$ SELECT 1 $$;",
            "CREATE PROCEDURE p() LANGUAGE sql SECURITY DEFINER AS $$ SELECT 1 $$;", "CREATE FUNCTION f() RETURNS int LANGUAGE sql security definer AS $$ SELECT 1 $$;",
            "CREATE FUNCTION f() RETURNS int LANGUAGE sql SECURITY\nDEFINER AS $$ SELECT 1 $$;", "CREATE FUNCTION f() RETURNS int LANGUAGE sql SECURITY /* why */ DEFINER AS $$ SELECT 1 $$;",
        })
            Assert.Contains("SECURITY DEFINER", Refused(sql));
    }

    [Fact]
    public void No_migration_of_either_set_mentions_SECURITY_DEFINER_in_code()
    {
        // Every migration on main still loads (this runs the guard over both sets); the words occur only in comments (company 0034), which the guard strips.
        MigrationScript.Validate(MigrationScript.LoadEmbedded());
        MigrationScript.Validate(MigrationScript.LoadEmbeddedCompany());
        foreach (var script in MigrationScript.LoadEmbedded().Concat(MigrationScript.LoadEmbeddedCompany()))
            Assert.DoesNotMatch(@"(?i)\bSECURITY\s+DEFINER\b", System.Text.RegularExpressions.Regex.Replace(script.Sql, "--[^\n]*", ""));
    }

    [Theory]
    // M2 residual: the function name in quotes is still the function
    [InlineData("SELECT \"set_config\"('session_' || 'replication_role', 'replica', true);")]
    [InlineData("SELECT pg_catalog.\"set_config\"('session_' || 'replication_role', 'replica', true);")]
    [InlineData("DO $$ BEGIN PERFORM \"set_config\"('session_' || 'replication_role', 'replica', true); END $$;")]
    [InlineData("SELECT \"set_config\" ('a' || 'b', 'c', true);")]
    [InlineData("SELECT f FROM (VALUES ('set_config')) v(f);")]                                  // even as data: the word is refused wherever it stands
    public void Set_config_is_refused_in_every_spelling(string sql) => Assert.Contains("set_config", Refused(sql));

    [Theory]
    // M3 residual: a catalog written through an auto-updatable view never names the catalog in the UPDATE itself
    [InlineData("CREATE VIEW vt AS SELECT * FROM pg_trigger; UPDATE vt SET tgenabled = 'D';")]
    [InlineData("CREATE VIEW vp AS SELECT * FROM pg_proc; UPDATE vp SET prosrc = 'begin return new; end';")]
    [InlineData("CREATE VIEW vt AS SELECT * FROM pg_catalog.pg_trigger;")]
    [InlineData("CREATE VIEW vt AS SELECT * FROM \"pg_trigger\";")]
    [InlineData("CREATE VIEW vt AS SELECT * FROM \"pg_catalog\".\"pg_trigger\";")]
    [InlineData("CREATE VIEW vt AS TABLE pg_trigger;")]
    [InlineData("CREATE TEMP VIEW vt AS SELECT * FROM pg_event_trigger;")]
    [InlineData("CREATE MATERIALIZED VIEW m AS SELECT * FROM pg_class;")]
    [InlineData("DO $$ BEGIN CREATE VIEW vt AS SELECT * FROM pg_trigger; UPDATE vt SET tgenabled = 'D'; END $$;")]
    [InlineData("WITH t AS (UPDATE pg_trigger SET tgenabled = 'D' RETURNING 1) SELECT 1;")]
    // any other system name: catalogs read in a body, system schemas, system functions that are not on the list
    [InlineData("CREATE FUNCTION f() RETURNS bigint LANGUAGE sql AS $$ SELECT count(*) FROM pg_trigger $$;")]
    [InlineData("SELECT 1 FROM pg_class;")]
    [InlineData("CREATE TABLE pg_temp.x (a int);")]
    [InlineData("SELECT pg_catalog.now();")]
    [InlineData("SELECT pg_advisory_lock(1);")]                                                    // session-level: never released by commit
    [InlineData("SELECT pg_advisory_xact_lock_shared(1);")]
    [InlineData("SELECT pg_try_advisory_xact_lock(1);")]
    [InlineData("SELECT pg_reload_conf();")]
    [InlineData("SELECT pg_read_file('/etc/passwd');")]
    [InlineData("SELECT lo_import('/etc/passwd'), pg_ls_dir('.');")]
    [InlineData("SELECT 'pg_trigger'::regclass;")]                                                 // also inside a string: it may become a name
    // the two allowed functions only as a plain call: not quoted, not schema-qualified, not as a bare name, not as a relation
    [InlineData("SELECT \"pg_current_xact_id\"();")]
    [InlineData("SELECT pg_catalog.pg_current_xact_id();")]
    [InlineData("SELECT x.pg_has_role('a', 'b', 'MEMBER');")]
    [InlineData("SELECT * FROM pg_has_role;")]
    [InlineData("CREATE VIEW v AS SELECT * FROM pg_current_xact_id;")]
    [InlineData("SELECT pg_current_xact_id_if_assigned();")]
    [InlineData("SELECT \"pg_advisory_xact_lock\"(1);")]
    [InlineData("SELECT pg_catalog.pg_advisory_xact_lock(1);")]
    [InlineData("SELECT * FROM pg_advisory_xact_lock;")]
    [InlineData("SELECT \"pg_advisory_xact_lock(a\"(1);")]                                            // quoted identifier that contains an opening parenthesis: only the quoted clause refuses it
    [InlineData("SELECT pg_has_role_x('a', 'b');")]
    public void Every_system_name_is_refused_except_a_plain_call_of_an_allowed_function(string sql) => Assert.Contains("system name", Refused(sql));

    [Theory]
    [InlineData("CREATE FUNCTION f() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN NEW.x := pg_current_xact_id(); RETURN NEW; END; $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN IF OLD.x = PG_CURRENT_XACT_ID () THEN RETURN NEW; END IF; RETURN OLD; END; $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN IF NOT pg_has_role(current_user, 'r', 'MEMBER') THEN RAISE EXCEPTION 'no'; END IF; RETURN NEW; END; $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN PERFORM pg_advisory_xact_lock(-9005555585014814909); RETURN NEW; END; $$;")]
    [InlineData("-- reads pg_trigger? no: this is a comment\nSELECT 1; /* pg_catalog.pg_proc */")]
    public void The_allowed_system_functions_are_accepted_as_plain_calls_and_comments_do_not_count(string sql) => P(sql);

    [Theory]
    [InlineData("SELECT pg_advisory_xact_lock(9223372036854775808);")]                              // bigint max + 1
    [InlineData("SELECT pg_advisory_xact_lock(-9223372036854775809);")]                             // bigint min - 1
    [InlineData("SELECT pg_advisory_xact_lock(99999999999999999999);")]
    [InlineData("SELECT pg_advisory_xact_lock(1.0);")]
    [InlineData("SELECT pg_advisory_xact_lock(1e3);")]
    [InlineData("SELECT pg_advisory_xact_lock(0x10);")]
    [InlineData("SELECT pg_advisory_xact_lock(1_000);")]
    [InlineData("SELECT pg_advisory_xact_lock(+1);")]
    [InlineData("SELECT pg_advisory_xact_lock(- 1);")]
    [InlineData("SELECT pg_advisory_xact_lock(--1);")]
    [InlineData("SELECT pg_advisory_xact_lock((1));")]
    [InlineData("SELECT pg_advisory_xact_lock(1::bigint);")]
    [InlineData("SELECT pg_advisory_xact_lock(CAST(1 AS bigint));")]
    [InlineData("SELECT pg_advisory_xact_lock(1, 2);")]
    [InlineData("SELECT pg_advisory_xact_lock();")]
    [InlineData("SELECT pg_advisory_xact_lock(hashtextextended('x', 0));")]
    [InlineData("SELECT pg_advisory_xact_lock(abs(1));")]
    [InlineData("SELECT pg_advisory_xact_lock(a) FROM t;")]
    [InlineData("SELECT pg_advisory_xact_lock($1);")]
    [InlineData("SELECT pg_advisory_xact_lock(1 + 1);")]
    [InlineData("SELECT pg_advisory_xact_lock(1 /* c */);")]
    [InlineData("SELECT pg_advisory_xact_lock(/* c */ 1);")]
    [InlineData("SELECT pg_advisory_xact_lock(1 -- c\n);")]
    [InlineData("SELECT PG_ADVISORY_XACT_LOCK(abs(1));")]                                          // upper-case name, non-literal argument (kills the OrdinalIgnoreCase -> Ordinal mutant)
    [InlineData("SELECT Pg_Advisory_Xact_Lock(1, 2);")]
    [InlineData("SELECT pg_advisory_xact_lock\u00A0(1);")]                                           // NBSP between name and parenthesis
    [InlineData("SELECT pg_advisory_xact_lock(\u00A01);")]                                           // NBSP is an identifier character for PostgreSQL, not whitespace
    [InlineData("SELECT pg_advisory_xact_lock(1\u00A0);")]
    [InlineData("SELECT pg_advisory_xact_lock(\u30001);")]                                           // ideographic space
    [InlineData("SELECT pg_advisory_xact_lock(\u20281);")]                                           // line separator
    [InlineData("SELECT pg_advisory_xact_lock(\u200B1);")]                                           // zero-width space
    [InlineData("SELECT pg_advisory_xact_lock(1\uFEFF);")]                                           // BOM / zero-width no-break space
    [InlineData("SELECT pg_advisory_xact_lock(\uFF11);")]                                            // full-width digit
    [InlineData("CREATE FUNCTION f() RETURNS trigger LANGUAGE plpgsql AS $$ DECLARE \u00A01 bigint := hashtext(NEW.x); BEGIN PERFORM pg_advisory_xact_lock(\u00A01); RETURN NEW; END; $$;")]
    [InlineData("SELECT 1; -- pg_advisory_xact_lock(9)\nSELECT pg_advisory_xact_lock(/*c*/1);")]     // a valid call text in a comment must not compensate a comment inside a real call
    [InlineData("SELECT 1; /* pg_advisory_xact_lock(9) */ SELECT pg_advisory_xact_lock(1/*c*/);")]
    [InlineData("SELECT pg_advisory_xact_lock(1); SELECT pg_advisory_xact_lock(/* x */ 2);")]        // the first call is plain, the second is not: call by call
    [InlineData("SELECT pg_advisory_xact_lock(\u0661);")]                                          // non-ASCII digit
    public void The_advisory_transaction_lock_is_accepted_only_with_exactly_one_bigint_literal(string sql) => Assert.Contains("single bigint key", Refused(sql));

    [Theory]
    [InlineData("SELECT pg_advisory_xact_lock(0);")]
    [InlineData("SELECT pg_advisory_xact_lock(-1);")]
    [InlineData("SELECT pg_advisory_xact_lock(1);")]
    [InlineData("SELECT pg_advisory_xact_lock(9223372036854775807);")]
    [InlineData("SELECT pg_advisory_xact_lock(-9223372036854775808);")]
    [InlineData("SELECT pg_advisory_xact_lock ( -9005555585014814909 );")]
    [InlineData("SELECT PG_ADVISORY_XACT_LOCK(0007);")]
    [InlineData("SELECT 1; -- pg_advisory_xact_lock(1, 2) is only mentioned in a comment\nSELECT 2;")]
    public void The_advisory_transaction_lock_with_one_bigint_literal_is_accepted(string sql) => P(sql);

    [Theory]
    [InlineData("SELECT pg_advisory_xact_lock\u200B(1);")]
    [InlineData("SELECT pg_advisory_xact_lock\uFF08" + "1\uFF09;")]                                 // full-width parentheses
    [InlineData("SELECT pg_advisory_xact_loc\u212A(abs(1));")]                                       // KELVIN SIGN would fold to k under ToLowerInvariant
    [InlineData("CREATE FUNCTION pg_advisory_xact_loc\u212A(a bigint) RETURNS bigint LANGUAGE sql AS 'SELECT 1';")]
    [InlineData("SELECT pg_advisory_xact_lock\u00E9(1);")]
    public void A_pg_name_with_a_non_ascii_character_is_never_an_allowed_call(string sql) => Assert.Contains("system name", Refused(sql));

    [Theory]
    [InlineData("SELECT pg_advisory_xact_lock(\t\n1\r\n\f\v);")]
    [InlineData("SELECT 1; -- pg_advisory_xact_lock(9)\nSELECT pg_advisory_xact_lock(1);")]
    public void The_advisory_transaction_lock_with_ascii_whitespace_around_one_literal_is_accepted(string sql) => P(sql);

    [Fact]
    public void The_list_of_allowed_system_functions_is_pinned_and_no_existing_migration_mentions_a_system_name()
    {
        // Extending the list is a change of the guard (docs/MIGRATION-GUARD.md, "System names"); no catalog relation is ever on it.
        Assert.Equal(new[] { "pg_advisory_xact_lock", "pg_current_xact_id", "pg_has_role" }, MigrationGuard.AllowedSystemFunctions.Order(StringComparer.Ordinal));
        // dblink and set_config are mentioned by no migration of either set. A "pg_" name is mentioned by exactly FOUR migrations (the fourth, the DRAFT system 0048, reuses the system 0035 idiom and the same plain pg_has_role call), each only by the plain call of ONE allowlisted
        // function: pg_has_role in system migration 0035 (the owner-only trigger of the TOTP secret material, PR 210) and pg_current_xact_id in company migration 0036 (the plan-execution
        // layer, PR 48) and in company migration 0043 (the per-table rechecks of the execution epoch, T2 A3 H1: the same plain call, to find the executions written by the current transaction). No other migration, in either set, may mention one, and neither may mention the other function: the rule stays exact.
        var mentioning = new List<string>();
        foreach (var script in MigrationScript.LoadEmbedded().Concat(MigrationScript.LoadEmbeddedCompany()))
        {
            var code = System.Text.RegularExpressions.Regex.Replace(script.Sql, "--[^\n]*", "");
            Assert.DoesNotMatch(@"(?i)\bdblink|\bset_config\b", code);
            var names = System.Text.RegularExpressions.Regex.Matches(code, @"(?i)\bpg_\w+").Select(m => m.Value.ToLowerInvariant()).Distinct().Order(StringComparer.Ordinal).ToList();
            if (names.Count > 0) mentioning.Add($"{script.Set}:{script.Name}:{string.Join(",", names)}");
        }
        Assert.Equal(["System:0035_totp_owner_only_trigger.sql:pg_has_role", "System:0048_emergency_flag.sql:pg_has_role", "Company:0036_company_plan_execution.sql:pg_current_xact_id", "Company:0043_company_replay_epoch_commit.sql:pg_current_xact_id", "Company:0083_company_migration_stage.sql:pg_advisory_xact_lock"], mentioning);
    }

    [Theory]
    // functions that run a query given as text are dynamic SQL without the word EXECUTE
    [InlineData("SELECT query_to_xml('select set_' || 'config(''a'', ''b'', true)', true, true, '');")]
    [InlineData("SELECT query_to_xml_and_xmlschema('select 1', true, true, '');")]
    [InlineData("SELECT \"query_to_xml\"('select 1', true, true, '');")]
    [InlineData("SELECT cursor_to_xml('c', 1, true, true, '');")]
    [InlineData("SELECT * FROM ts_stat('select ' || 'x()');")]
    [InlineData("SELECT ts_rewrite('a'::tsquery, 'select ' || 'x()');")]
    [InlineData("DO $$ BEGIN PERFORM query_to_xml('select 1', true, true, ''); END $$;")]
    public void Functions_that_run_a_query_given_as_text_are_refused(string sql) => Assert.Contains("query given as text", Refused(sql));

    [Fact]
    public void The_bare_reserved_prefix_in_a_pattern_is_not_a_system_name()
    {
        P("ALTER TABLE t ADD CONSTRAINT k CHECK (name !~ '^pg_');");                  // system migration 0001 keeps company database names out of the reserved prefix this way
        P("ALTER TABLE t ADD CONSTRAINT k CHECK (name NOT LIKE 'pg_%');");
        Assert.Contains("system name", Refused("ALTER TABLE t ADD CONSTRAINT k CHECK (name !~ '^pg_t');"));
    }

    [Theory]
    // L9: statements sent over another connection (the extension may have been installed out of band)
    [InlineData("SELECT dblink_exec('dbname=x', 'ALTER TABLE t DISABLE TRIGGER r');")]
    [InlineData("SELECT * FROM dblink('dbname=x', 'SELECT 1') AS t(a int);")]
    [InlineData("SELECT \"dblink_exec\"('c', 'x');")]
    [InlineData("SELECT public.dblink_connect('c', 'dbname=x');")]
    [InlineData("DO $$ BEGIN PERFORM dblink_send_query('c', 'x'); END $$;")]
    public void Dblink_is_refused(string sql) => Assert.Contains("dblink", Refused(sql));

    // ---------------------------------------------------------------- the runner's decisions (pure parts)

    private static MigrationRunner.TriggerState T(uint table, string name, uint function, char enabled = 'O') => new(table, $"t{table}", name, function, enabled);

    [Theory]
    [InlineData('O', true)]
    [InlineData('A', true)]
    [InlineData('D', false)]
    [InlineData('R', false)]
    [InlineData('X', false)]        // an unknown state is not trusted
    public void Only_origin_and_always_fire_in_a_normal_session(char enabled, bool fires) => Assert.Equal(fires, MigrationRunner.FiresInNormalSession(enabled));

    [Fact]
    public void The_post_migration_decision_refuses_switched_off_removed_and_rebound_triggers()
    {
        MigrationRunner.TriggerState[] before = [T(1, "r_a", 10), T(2, "r_b", 20)];

        Assert.Null(MigrationRunner.PostMigrationProblem(before, [T(1, "r_a", 10), T(2, "r_b", 20), T(3, "r_new", 30)], []));
        Assert.Null(MigrationRunner.PostMigrationProblem(before, [T(1, "r_a", 10, 'A'), T(2, "r_b", 20)], []));

        Assert.Contains("t1.r_a (D)", MigrationRunner.PostMigrationProblem(before, [T(1, "r_a", 10, 'D'), T(2, "r_b", 20)], []));
        Assert.Contains("t2.r_b (R)", MigrationRunner.PostMigrationProblem(before, [T(1, "r_a", 10), T(2, "r_b", 20, 'R')], []));
        Assert.Contains("t3.r_new (D)", MigrationRunner.PostMigrationProblem(before, [T(1, "r_a", 10), T(2, "r_b", 20), T(3, "r_new", 30, 'D')], []));
        Assert.Contains("event trigger e (D)", MigrationRunner.PostMigrationProblem(before, [.. before], ["event trigger e (D)"]));
        Assert.Contains("removes", MigrationRunner.PostMigrationProblem(before, [T(1, "r_a", 10)], []));
        Assert.Contains("t2.r_b", MigrationRunner.PostMigrationProblem(before, [T(1, "r_a", 10)], []));
        Assert.Contains("removes", MigrationRunner.PostMigrationProblem(before, [T(1, "r_a", 10), T(9, "r_b", 20)], []));       // same name on another table is another trigger
        Assert.Contains("another function", MigrationRunner.PostMigrationProblem(before, [T(1, "r_a", 11), T(2, "r_b", 20)], []));
    }

    [Theory]
    [InlineData("origin", "origin", true)]
    [InlineData("origin", "replica", false)]
    [InlineData("origin", "local", false)]
    [InlineData("replica", "replica", false)]       // unchanged is not enough: it must be origin
    [InlineData("replica", "origin", false)]
    [InlineData("local", "local", false)]
    public void The_replication_role_must_be_origin_before_and_unchanged_after(string before, string after, bool accepted) =>
        Assert.Equal(accepted, MigrationRunner.ReplicationRoleProblem(before, after) is null);

    // ---------------------------------------------------------------- negative: hiding a statement

    [Theory]
    // "--" inside a string literal is not a comment: what follows on the line is a statement (the old check lost it)
    [InlineData("SELECT '--'; DROP TABLE t;")]
    [InlineData("SELECT '--'; ALTER TABLE t_a DISABLE TRIGGER r_a;")]
    [InlineData("INSERT INTO n VALUES ('a -- b'); DELETE FROM t;")]
    // "--" inside a quoted identifier is not a comment either
    [InlineData("SELECT 1 AS \"--\"; TRUNCATE t;")]
    // a block comment between the words does not split them
    [InlineData("ALTER TABLE t_a DISABLE/**/TRIGGER ALL;")]
    [InlineData("ALTER TABLE t_a DISABLE /* x */ TRIGGER /* y */ r_a;")]
    [InlineData("ALTER TABLE t_a DISABLE -- comment\n TRIGGER r_a;")]
    [InlineData("ALTER/**/FUNCTION f() RENAME TO g;")]
    [InlineData("SET session_replication_role /* */ = replica;")]
    // the end of a block comment inside a string, and a quote inside a comment, do not confuse the reader
    [InlineData("/* it's */ ALTER TABLE t_a DISABLE TRIGGER r_a;")]
    [InlineData("-- it's\nALTER TABLE t_a DISABLE TRIGGER r_a;")]
    [InlineData("SELECT '/*'; ALTER TABLE t_a DISABLE TRIGGER r_a; SELECT '*/';")]
    [InlineData("/* /* nested */ still a comment */ ALTER TABLE t_a DISABLE TRIGGER r_a;")]
    // dollar quoting: a body is code, whatever its tag; a quote inside it does not swallow the rest
    [InlineData("DO $do$ BEGIN ALTER TABLE t_a DISABLE TRIGGER ALL; END $do$;")]
    [InlineData("DO $a$ BEGIN PERFORM $b$ ' $b$; ALTER TABLE t_a DISABLE TRIGGER r_a; END $a$;")]
    [InlineData("SELECT $$ ' $$; ALTER TABLE t_a DISABLE TRIGGER r_a;")]
    [InlineData("SELECT $q$ $$ $q$; ALTER TABLE t_a DISABLE TRIGGER r_a; SELECT $q$ $$ $q$;")]
    [InlineData("SELECT $$ -- $$; ALTER TABLE t_a DISABLE TRIGGER r_a;")]
    [InlineData("SELECT $$ /* $$; ALTER TABLE t_a DISABLE TRIGGER r_a; SELECT $$ */ $$;")]
    [InlineData("COMMENT ON TABLE t IS $$it's$$; ALTER TABLE t_a DISABLE TRIGGER r_a;")]
    // E'' strings use backslash escapes
    [InlineData("SELECT E'\\''; ALTER TABLE t_a DISABLE TRIGGER r_a; --';")]
    [InlineData("SELECT E'a\\\\'; ALTER TABLE t_a DISABLE TRIGGER r_a; SELECT ' ';")]
    // a guarded word inside a string is still refused (it may be executed later; the guard cannot know)
    [InlineData("SELECT 'ALTER TABLE t_a DISABLE TRIGGER r_a';")]
    [InlineData("ALTER TABLE t_a DISABLE TRIGGER r_a; SELECT 'ALTER TABLE t_a ENABLE TRIGGER r_a';")]
    // function bodies are read too
    [InlineData("CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS $$ BEGIN DROP TABLE t; END; $$;")]
    [InlineData("CREATE FUNCTION f() RETURNS void LANGUAGE sql AS $$ SELECT '--'; DELETE FROM t; $$;")]
    public void A_statement_hidden_behind_comments_strings_or_dollar_quotes_is_refused(string sql) => Assert.Contains("not allowed", Refused(sql));

    [Theory]
    [InlineData("SELECT 'never closed; ALTER TABLE t_a DISABLE TRIGGER r_a;")]
    [InlineData("/* never closed ALTER TABLE t_a DISABLE TRIGGER r_a;")]
    [InlineData("DO $$ BEGIN NULL; END;")]
    [InlineData("SELECT 1 AS \"never closed;")]
    [InlineData("SELECT 'a\\'; SELECT 'b';")]                         // read differently when standard_conforming_strings is off
    public void Sql_that_cannot_be_read_unambiguously_is_refused(string sql) => Assert.Contains("cannot be read safely", Refused(sql));

    [Fact]
    public void The_existing_destructive_rule_is_unchanged_including_inside_block_comments_and_strings()
    {
        Assert.Contains("destructive", Refused("/* DROP */ CREATE TABLE x (a int);"));       // as before: only "--" comments are exempt for DROP/TRUNCATE/DELETE
        Assert.Contains("destructive", Refused("SELECT 'DROP TABLE x';"));
        P("-- DROP nothing\nCREATE TRIGGER r BEFORE TRUNCATE ON t FOR EACH STATEMENT EXECUTE FUNCTION f();");
    }

    // ---------------------------------------------------------------- replacement of a function of an earlier migration

    private const string Create = "CREATE FUNCTION f_guard() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'immutable'; END; $$;";
    private const string Weaken = "CREATE OR REPLACE FUNCTION f_guard() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;";

    [Theory]
    [InlineData(Weaken)]
    [InlineData("create or replace function F_GUARD() returns trigger language plpgsql as $$ begin return new; end; $$;")]
    [InlineData("CREATE OR REPLACE FUNCTION public.f_guard() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;")]
    [InlineData("CREATE OR REPLACE FUNCTION \"f_guard\"() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;")]
    [InlineData("CREATE OR /* x */ REPLACE -- y\n FUNCTION f_guard () RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;")]
    [InlineData("CREATE OR REPLACE FUNCTION f_guard(extra int) RETURNS int LANGUAGE sql AS $$ SELECT 1 $$;")]        // compared by name only (stricter)
    [InlineData("CREATE OR REPLACE PROCEDURE f_guard() LANGUAGE plpgsql AS $$ BEGIN NULL; END; $$;")]
    [InlineData("DO $$ BEGIN CREATE OR REPLACE FUNCTION f_guard() RETURNS trigger LANGUAGE plpgsql AS $f$ BEGIN RETURN NEW; END; $f$; END; $$;")]
    public void Replacing_a_function_of_an_earlier_migration_is_refused_when_not_allowlisted(string replacement)
    {
        var first = P(Create, "0001_a.sql");
        var later = P(replacement, "0002_b.sql");          // on its own it is a valid script: the rule needs the set
        var ex = Assert.Throws<MigrationException>(() => MigrationScript.Validate([first, later]));
        Assert.Contains("f_guard", ex.Message);
        Assert.Contains("0001_a.sql", ex.Message);
        Assert.Contains("allowlist", ex.Message);
    }

    [Fact]
    public void Replacing_is_refused_however_many_migrations_lie_between()
    {
        var set = new[] { P(Create, "0001_a.sql"), P("SELECT 1;", "0002_b.sql"), P("SELECT 2;", "0003_c.sql"), P(Weaken, "0004_d.sql") };
        Assert.Throws<MigrationException>(() => MigrationScript.Validate(set));
    }

    [Fact]
    public void Creating_and_replacing_inside_one_migration_and_a_first_creation_with_or_replace_are_accepted()
    {
        MigrationScript.Validate([P(Create + "\n" + Weaken, "0001_a.sql"), P("CREATE OR REPLACE FUNCTION f_new() RETURNS int LANGUAGE sql AS $$ SELECT 1 $$;", "0002_b.sql")]);
        MigrationScript.Validate([P(Create, "0001_a.sql"), P("CREATE FUNCTION f_other() RETURNS int LANGUAGE sql AS $$ SELECT 1 $$;", "0002_b.sql")]);
    }

    [Fact]
    public void A_function_whose_name_cannot_be_read_is_refused() =>
        Assert.Contains("cannot read", Refused("CREATE OR REPLACE FUNCTION a.b.c() RETURNS int LANGUAGE sql AS $$ SELECT 1 $$;"));

    [Fact]
    public void The_allowlist_is_exactly_the_replacements_that_exist_in_the_embedded_migrations()
    {
        // Found independently of the guard: every "CREATE OR REPLACE FUNCTION x" whose x an EARLIER migration of the same set created.
        var found = new List<(string Migration, string Checksum, string Function)>();
        foreach (var set in new[] { MigrationScript.LoadEmbedded(), MigrationScript.LoadEmbeddedCompany() })
        {
            var earlier = new HashSet<string>();
            foreach (var script in set)
            {
                var code = System.Text.RegularExpressions.Regex.Replace(script.Sql, "--[^\n]*", "");
                var all = System.Text.RegularExpressions.Regex.Matches(code, @"CREATE\s+(OR\s+REPLACE\s+)?FUNCTION\s+(\w+)");
                foreach (System.Text.RegularExpressions.Match m in all)
                    if (m.Groups[1].Success && earlier.Contains(m.Groups[2].Value)) found.Add((script.Name, script.Checksum, m.Groups[2].Value));
                foreach (System.Text.RegularExpressions.Match m in all) earlier.Add(m.Groups[2].Value);
            }
        }
        var allowed = MigrationGuard.ApprovedFunctionReplacements;
        Assert.Equal(found.Order(), allowed.Select(a => (a.Migration, a.Checksum, a.Function)).Order());
        Assert.All(allowed, a => Assert.False(string.IsNullOrWhiteSpace(a.Justification)));
        Assert.Equal(allowed.Count, allowed.Select(a => (a.Migration, a.Function)).Distinct().Count());

        // The entries present when the rule was introduced (owner decision 2026-11-21, Q5). A new entry is a safeguard change: it needs
        // the owner-approved procedure of docs/DEVELOPMENT.md, and this pinned list is then extended in the same reviewed change.
        Assert.Equal(
            new[]
            {
                "0009_company_gl_completion.sql:f_660e4c73", "0009_company_gl_completion.sql:f_ba4c6a0d",
                "0027_company_customer_groups.sql:f_4fab1a41", "0027_company_customer_groups.sql:f_86f87c19",
                "0029_company_commercial_approval.sql:f_7d3cbe20", "0029_company_commercial_approval.sql:f_bc72c55d",
                "0061_company_tracking_reassignment.sql:f_b19bfe10",   // owner decision D-485 (OQ-7 option (a)): the ONE entry guard function of migration 0056, replaced by 0061 (independent security and database-integrity review)
                "0085_company_cheque_represent_outgoing_states.sql:f_35a92cd5", "0085_company_cheque_represent_outgoing_states.sql:f_a2f1151a", "0085_company_cheque_represent_outgoing_states.sql:f_de1c4b3e",
            },
            allowed.Select(a => $"{a.Migration}:{a.Function}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void An_allowlisted_replacement_is_accepted_only_with_the_exact_reviewed_content()
    {
        var company = MigrationScript.LoadEmbeddedCompany();
        MigrationScript.Validate(company);                                         // the six allowlisted replacements pass

        // The same migration with any other content (here: one more line) no longer matches its allowlist entry.
        var nine = company.Single(s => s.Version == 9);
        var edited = MigrationScript.Parse(nine.Name, nine.Sql + "\nSELECT 1;");
        var ex = Assert.Throws<MigrationException>(() => MigrationScript.Validate([.. company.Where(s => s.Version < 9), edited]));
        Assert.Contains("allowlist", ex.Message);

        // Nor can another earlier function be replaced under the cover of an entry: adding the statement changes the content.
        var eight = company.Single(s => s.Version == 8);
        var other = System.Text.RegularExpressions.Regex.Match(eight.Sql, @"CREATE FUNCTION (\w+)\(\) RETURNS trigger").Groups[1].Value;
        Assert.NotEmpty(other);
        var smuggled = MigrationScript.Parse(nine.Name, nine.Sql + $"\nCREATE OR REPLACE FUNCTION {other}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;");
        Assert.Throws<MigrationException>(() => MigrationScript.Validate([.. company.Where(s => s.Version < 9), smuggled]));

        // And an entry does not travel to another migration that carries the allowlisted file name's function.
        var renamed = MigrationScript.Parse("0009_other.sql", nine.Sql);
        Assert.Throws<MigrationException>(() => MigrationScript.Validate([.. company.Where(s => s.Version < 9), renamed]));
    }

    [Fact]
    public void A_script_built_without_Parse_is_held_to_the_same_rules_by_Validate()
    {
        var direct = new MigrationScript(1, "0001_a.sql", "ALTER TABLE t_a DISABLE TRIGGER ALL;");
        Assert.Throws<MigrationException>(() => MigrationScript.Validate([direct]));
        Assert.Throws<MigrationException>(() => MigrationScript.Validate([new MigrationScript(1, "0001_a.sql", "DROP TABLE t;")]));
    }

    [Fact]
    public void Checksums_of_the_embedded_migrations_are_not_affected_by_the_guard()
    {
        // The checksum is still the SHA-256 of the text with normalized line endings, nothing else.
        foreach (var script in MigrationScript.LoadEmbedded().Concat(MigrationScript.LoadEmbeddedCompany()))
        {
            var expected = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(script.Sql.Replace("\r\n", "\n")))).ToLowerInvariant();
            Assert.Equal(expected, script.Checksum);
        }
    }

    // ---------------------------------------------------------------- owner decision D-485 (OQ-7 option (a)): the ONE narrow allow path for "DROP NOT NULL"

    private const string TrackingEntryTable = "t_4c535941";
    private const string Drop1 = "ALTER TABLE t_4c535941 ALTER COLUMN c_f3e0bb7a DROP NOT NULL;";
    private const string Drop2 = "ALTER TABLE t_4c535941 ALTER COLUMN c_f03579cb DROP NOT NULL;";

    private static MigrationScript Embedded(int version) => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == version);

    [Fact]
    public void Dropping_not_null_is_refused_for_every_migration_that_is_not_on_the_allowlist_even_in_the_exact_statement_form()
    {
        foreach (var sql in new[] { Drop1, Drop2, "ALTER TABLE t_other ALTER COLUMN c_other DROP NOT NULL;", "alter table t_a alter column c_a drop not null" })
            Assert.Contains("safeguard change", Refused(sql));
    }

    [Fact]
    public void The_exact_reviewed_migration_0061_is_accepted_and_carries_exactly_the_two_allowlisted_statements()
    {
        var m = Embedded(61);
        Assert.Equal("0061_company_tracking_reassignment.sql", m.Name);
        var analysis = MigrationGuard.Analyze(m.Sql);
        Assert.Null(analysis.Violation);
        Assert.Equal([(TrackingEntryTable, "c_f3e0bb7a"), (TrackingEntryTable, "c_f03579cb")], analysis.DroppedNotNull);
        Assert.Null(MigrationGuard.NotNullDropProblem(MigrationGuard.ApprovedNotNullDrops, m.Name, m.Checksum, analysis));
        Assert.Null(MigrationGuard.NotNullDropProblem(MigrationGuard.ApprovedNotNullDrops, m.Name, m.Checksum, analysis, MigrationSet.Company, 61));
        MigrationScript.Validate(MigrationScript.LoadEmbeddedCompany());
    }

    [Fact]
    public void The_allowlist_of_not_null_drops_is_exactly_the_two_columns_found_independently_in_the_embedded_migrations()
    {
        // Found independently of the guard's own parser: every text "DROP NOT NULL" of every embedded migration of both sets (comments removed).
        var found = new List<string>();
        foreach (var script in MigrationScript.LoadEmbedded().Concat(MigrationScript.LoadEmbeddedCompany()))
        {
            var code = System.Text.RegularExpressions.Regex.Replace(script.Sql, "--[^\n]*", "");
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(code, @"ALTER\s+TABLE\s+(\w+)\s+ALTER\s+COLUMN\s+(\w+)\s+DROP\s+NOT\s+NULL", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                found.Add($"{script.Name}:{script.Checksum}:{m.Groups[1].Value}:{m.Groups[2].Value}");
            Assert.Equal(System.Text.RegularExpressions.Regex.Matches(code, @"DROP\s+NOT\s+NULL", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Count,
                System.Text.RegularExpressions.Regex.Matches(code, @"ALTER\s+TABLE\s+\w+\s+ALTER\s+COLUMN\s+\w+\s+DROP\s+NOT\s+NULL", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Count);
        }
        var allowed = MigrationGuard.ApprovedNotNullDrops;
        Assert.Equal(found.Order(StringComparer.Ordinal), allowed.Select(a => $"{a.Migration}:{a.Checksum}:{a.Table}:{a.Column}").Order(StringComparer.Ordinal));
        Assert.All(allowed, a => Assert.False(string.IsNullOrWhiteSpace(a.Justification)));
        // the pinned list: a new entry is a safeguard change (owner approval, independent security and database-integrity reviews) and extends THIS list in the same reviewed change
        Assert.Equal(
            ["0061_company_tracking_reassignment.sql:t_4c535941:c_f03579cb", "0061_company_tracking_reassignment.sql:t_4c535941:c_f3e0bb7a"],
            allowed.Select(a => $"{a.Migration}:{a.Table}:{a.Column}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_allowlisted_drops_do_not_travel_to_other_content_names_tables_columns_or_forms()
    {
        var m = Embedded(61);
        var set = MigrationScript.LoadEmbeddedCompany().Where(s => s.Version < 61).ToList();
        void Refused61(MigrationScript script) => Assert.Throws<MigrationException>(() => MigrationScript.Validate([.. set, script]));
        // one more line of content: the checksum no longer matches
        Refused61(new MigrationScript(61, m.Name, m.Sql + "\nSELECT 1;") { Set = MigrationSet.Company });
        // the same content under another name
        Refused61(new MigrationScript(61, "0061_company_other.sql", m.Sql) { Set = MigrationSet.Company });
        // another column of the same table, another table: refused by the allowlist even when the rest is unchanged in form
        Refused61(new MigrationScript(61, m.Name, m.Sql.Replace("c_f03579cb DROP NOT NULL", "c_511f5f2e DROP NOT NULL")) { Set = MigrationSet.Company });
        Refused61(new MigrationScript(61, m.Name, m.Sql.Replace("ALTER TABLE t_4c535941 ALTER COLUMN c_f3e0bb7a DROP NOT NULL", "ALTER TABLE t_a2903683 ALTER COLUMN c_f3e0bb7a DROP NOT NULL")) { Set = MigrationSet.Company });
        // a third drop appended
        Refused61(new MigrationScript(61, m.Name, m.Sql + "\nALTER TABLE t_4c535941 ALTER COLUMN c_511f5f2e DROP NOT NULL;") { Set = MigrationSet.Company });
    }

    [Theory]
    [InlineData("ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL, DROP COLUMN c_b;")]                   // combined with another DROP
    [InlineData("ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL; ALTER TABLE t_a DROP COLUMN c_b;")]   // the statement next to another DROP
    [InlineData("ALTER TABLE ONLY t_a ALTER COLUMN c_a DROP NOT NULL;")]                                // another form of the statement
    [InlineData("ALTER TABLE t_a ALTER COLUMN c_a DROP DEFAULT;")]
    [InlineData("ALTER TABLE t_a ALTER COLUMN c_a DROP IDENTITY;")]
    [InlineData("ALTER TABLE t_a DROP CONSTRAINT k_a;")]
    [InlineData("DROP TABLE t_a;")]
    [InlineData("DROP TRIGGER r_a ON t_a;")]
    [InlineData("DROP FUNCTION f_a();")]
    [InlineData("ALTER TABLE t_a ALTER COLUMN c_a SET DATA TYPE text, ALTER COLUMN c_b DROP NOT NULL;")]
    [InlineData("DO $$ BEGIN ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL; END $$;")]               // inside a block: not a top-level statement
    [InlineData("CREATE FUNCTION f_x() RETURNS int LANGUAGE sql AS $$ SELECT 1 /* ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL */ $$; SELECT 'ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL';")]
    public void Every_other_drop_and_every_other_form_of_the_not_null_drop_stays_refused(string sql) => Assert.Throws<MigrationException>(() => P(sql));

    [Fact]
    public void A_not_null_drop_text_inside_a_line_comment_is_ignored_and_inside_a_block_comment_is_refused_V14_L1()
    {
        P("-- ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL;\nCREATE TABLE x (a int);");
        Assert.Contains("not a whole top-level statement", Refused("/* ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL; */ CREATE TABLE x (a int);"));
    }

    [Fact]
    public void The_problem_check_is_bound_to_migration_checksum_table_and_column_each_on_its_own()
    {
        var analysis = MigrationGuard.Analyze("ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL;");
        var entry = new GuardNotNullDrop(MigrationSet.Company, 2, "0002_x.sql", "abc", "t_a", "c_a", "test");
        Assert.Null(MigrationGuard.NotNullDropProblem([entry], "0002_x.sql", "abc", analysis));
        Assert.NotNull(MigrationGuard.NotNullDropProblem([entry], "0003_x.sql", "abc", analysis));
        Assert.NotNull(MigrationGuard.NotNullDropProblem([entry], "0002_x.sql", "abd", analysis));
        Assert.NotNull(MigrationGuard.NotNullDropProblem([entry with { Table = "t_b" }], "0002_x.sql", "abc", analysis));
        Assert.NotNull(MigrationGuard.NotNullDropProblem([entry with { Column = "c_b" }], "0002_x.sql", "abc", analysis));
        Assert.NotNull(MigrationGuard.NotNullDropProblem([], "0002_x.sql", "abc", analysis));
        Assert.Null(MigrationGuard.NotNullDropProblem([], "0002_x.sql", "abc", MigrationGuard.Analyze("SELECT 1;")));
    }

    [Fact]
    public void V14_L2_the_entry_is_bound_to_set_and_version_when_they_are_known()
    {
        var analysis = MigrationGuard.Analyze("ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL;");
        var entry = new GuardNotNullDrop(MigrationSet.Company, 2, "0002_x.sql", "abc", "t_a", "c_a", "test");
        Assert.Null(MigrationGuard.NotNullDropProblem([entry], "0002_x.sql", "abc", analysis, MigrationSet.Company, 2));
        Assert.NotNull(MigrationGuard.NotNullDropProblem([entry], "0002_x.sql", "abc", analysis, MigrationSet.System, 2));
        Assert.NotNull(MigrationGuard.NotNullDropProblem([entry], "0002_x.sql", "abc", analysis, MigrationSet.Unspecified, 2));
        Assert.NotNull(MigrationGuard.NotNullDropProblem([entry], "0002_x.sql", "abc", analysis, MigrationSet.Company, 3));
        Assert.NotNull(MigrationGuard.NotNullDropProblem([entry with { Set = MigrationSet.System }], "0002_x.sql", "abc", analysis, MigrationSet.Company, 2));
        Assert.NotNull(MigrationGuard.NotNullDropProblem([entry with { Version = 9 }], "0002_x.sql", "abc", analysis, MigrationSet.Company, 2));
    }

    [Fact]
    public void V14_L2_the_same_approved_text_under_another_set_or_number_is_refused_in_the_ordered_set()
    {
        var m = Embedded(61);
        Assert.Throws<MigrationException>(() => MigrationGuard.EnsureAcceptableSet([m with { Set = MigrationSet.System }]));
        Assert.Throws<MigrationException>(() => MigrationGuard.EnsureAcceptableSet([m with { Set = MigrationSet.Company, Version = 62 }]));
    }

    [Theory]
    [InlineData("/* ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL; */ ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL;")]
    [InlineData("SELECT 'ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL'; ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL;")]
    [InlineData("/* ALTER TABLE t_a ALTER COLUMN c_a DROP NOT NULL; */ CREATE TABLE x (a int);")]
    public void V14_L1_a_raw_not_null_drop_text_that_is_not_an_accepted_statement_is_refused(string sql)
    {
        Assert.NotNull(MigrationGuard.Analyze(sql).Violation);
    }
}
