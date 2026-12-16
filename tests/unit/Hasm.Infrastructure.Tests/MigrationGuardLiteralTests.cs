using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Migration guard, string literals (finding H-1 of docs/review-records/tail-v2-optionA-delta-review-2026-12-16.md): a function or DO body written as a SINGLE-QUOTED string, an E'...' string with
/// backslash escapes and a U&amp;'...' string with Unicode escapes must be read as the server reads them (quotes un-doubled, escapes decoded, the decoded text read again as SQL), so the
/// destructive, EXECUTE, trigger-switch, COPY/MERGE, LANGUAGE and pg_ rules cannot be bypassed by spelling. Design: docs/MIGRATION-GUARD.md, "String literals".
/// </summary>
public class MigrationGuardLiteralTests
{
    private static MigrationScript P(string sql, string name = "0002_x.sql") => MigrationScript.Parse(name, sql);

    // The five inputs reported as H-1, then variants.
    public static TheoryData<string> Bypasses() => new()
    {
        // ---- reported (H-1)
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'D\ROP TABLE t'; SELECT f();""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS 'BEGIN EXECUTE ''DR'' || ''OP TABLE t''; END'; SELECT f();""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS 'BEGIN EXECUTE ''ALTER TABLE t DIS'' || ''ABLE TRIGGER g''; END'; SELECT f();""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'SELECT p\g_advisory_lock(1)'; SELECT f();""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS U&'SELECT \0070g_sleep(10)'; SELECT f();""",
        // ---- case and spacing
        """create function f() returns void language sql as e'dro\p table t'; select f();""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS   E'D\ROP   TABLE t'  ;""",
        "CREATE FUNCTION f() RETURNS void LANGUAGE sql AS\nE'D\\ROP TABLE t';",
        "CREATE FUNCTION f() RETURNS void LANGUAGE sql AS /* c */ E'D\\ROP TABLE t';",
        // ---- E'' escapes: hex, octal, unicode, short unicode, letters standing for themselves, control characters in front of the keyword
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'DR\x4FP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'DR\x4fP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'DR\117P TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'DR\u004FP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'DR\U0000004FP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'\nDROP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'x\tDROP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'\u0044ROP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'pg\x5Fsleep(1)';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'ALTER TABLE t DIS\ABLE TRIGGER g';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'p\g_advisory_xact_lock(\x31 + 1)';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'p\g_advisory_xact_lock(\x61)';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'p\g_advisory_xact_lock_shared(\x31)';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'SELECT \'a\' FROM t; D\ROP TABLE t';""",
        // ---- U&'' escapes (4 and 6 digits, default escape character, UESCAPE refused)
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS U&'DR\004FP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS U&'DR\+00004FP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS u&'D\0052OP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS U&'DR!004FP TABLE t' UESCAPE '!';""",
        "CREATE FUNCTION f() RETURNS void LANGUAGE sql AS U&'DR!004FP TABLE t'\n  uescape '!';",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS U&'SELECT \0070g_advisory_lock(1)';""",
        """SELECT U&'\0044ROP TABLE t';""",
        // ---- top level (not a body): the same spelling is still the same text
        """SELECT E'D\ROP TABLE t';""",
        """COMMENT ON TABLE t IS E'D\ROP TABLE t';""",
        // ---- concatenation across quotes inside a body, nested quotes, single quote in a body, $$ and $tag$ inside a single-quoted body
        """CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS 'BEGIN EXECUTE ''DR'' || ''OP TABLE t'' || '' CASCADE''; END';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS 'DECLARE c text; BEGIN EXECUTE c; END';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS E'DECLARE c text; BEGIN EXECUTE c; END';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS E'BEGIN EXECUTE \'x\'; END';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS 'BEGIN EXECUTE $q$x$q$; END';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS 'BEGIN EXECUTE $$x$$; END';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS 'SELECT E''D\ROP TABLE t''';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'SELECT E\'D\\ROP TABLE t\'';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'/* x */D\ROP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'-- x\nD\ROP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'x -- c D\ROP TABLE t';""",
        // ---- DO blocks in single quotes, in every position of the language option
        """DO 'BEGIN EXECUTE ''DR'' || ''OP TABLE t''; END';""",
        """DO LANGUAGE plpgsql 'BEGIN EXECUTE c; END';""",
        """DO 'BEGIN EXECUTE c; END' LANGUAGE plpgsql;""",
        """DO E'BEGIN EXECUTE c; END';""",
        """DO U&'BEGIN EXECUTE c; END';""",
        """do e'begin execute c; end';""",
        // ---- other rules inside a single-quoted body: COPY, MERGE, a foreign language, SECURITY DEFINER, set_config, search_path
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS 'COPY t TO STDOUT';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'CO\PY t TO STDOUT';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS 'MERGE INTO t USING s ON true WHEN MATCHED THEN DO NOTHING';""",
        """DO 'BEGIN CREATE FUNCTION g() RETURNS int AS ''x'' LANGUAGE c; END';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'SELECT set\_config(1)';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'SET sear\ch_path = x';""",
        // ---- a literal is a body wherever the statement says so: after AS inside a nested body, and anywhere in a CREATE FUNCTION / DO statement (stricter on purpose, a data literal there is read as code)
        """DO $$ BEGIN CREATE FUNCTION g() RETURNS void AS 'EXECUTE c' LANGUAGE sql; END $$;""",
        """CREATE VIEW v AS 'EXECUTE c';""",
        """CREATE FUNCTION f(x text DEFAULT 'EXECUTE c') RETURNS void LANGUAGE sql AS $$ SELECT 1 $$;""",
        """CREATE FUNCTION f(x text DEFAULT E'COP\Y t') RETURNS void LANGUAGE sql AS $$ SELECT 1 $$;""",
        // ---- review M-1 (backslash before an ASCII letter that is not an escape), 4/8-digit unicode escapes, surrogate pairs, L-1 (literal directly after a dollar quote)
        """CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS E'BEGIN EXECUTE\v''DR''||''OP TABLE t''; END';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS E'BEGIN EXECUTE\v c; END';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'ALTER TABLE t DISABLE\vTRIGGER g';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'DELETE\vFROM t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'COPY\vt TO STDOUT';""",
        """SELECT E'a\vb';""",
        """SELECT E'\q';""",
        """SELECT E'\X41';""",
        """SELECT E'\B';""",
        """SELECT E'\z';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'\u0044ROP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'DR\u004fP TABLE t';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'\U00000044ROP TABLE t';""",
        """SELECT E'\ud83d\ude00';""",
        """SELECT E'\uD83D\uDE00';""",
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS U&'SELECT \0070g_sleep(10)';""",
        """SELECT $$x$$E'D\ROP';""",
        """SELECT $$x$$U&'\0044ROP';""",
        """SELECT $$x$$'y';""",
        """SELECT $t$x$t$e'y';""",
        // ---- string continuation (adjacent literals across a line break are ONE literal for the server)
        "CREATE FUNCTION f() RETURNS void LANGUAGE sql AS 'DR'\n'OP TABLE t';",
        "CREATE FUNCTION f() RETURNS void LANGUAGE sql AS 'DR' -- c\n'OP TABLE t';",
        "CREATE FUNCTION f() RETURNS void LANGUAGE sql AS 'DR'\r\n\t'OP TABLE t';",
        "CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'DR'\n'\\OP TABLE t';",
        "SELECT 'a' 'b';",
        "CREATE FUNCTION f() RETURNS void LANGUAGE sql AS 'a' /* c */ 'b';",
        // ---- escapes the guard does not read (fail closed)
        """SELECT E'\377';""",
        """SELECT E'\x80';""",
        """SELECT E'\0';""",
        """SELECT E'\x00';""",
        """SELECT E'\u0000';""",
        """SELECT E'\ud83d';""",
        """SELECT E'\u00';""",
        """SELECT E'\U0001';""",
        """SELECT E'\U00110000';""",
        """SELECT U&'\00';""",
        """SELECT U&'\00A';""",
        """SELECT U&'\+00062';""",
        """SELECT U&'\006';""",
        """SELECT U&'\+0000';""",
        """SELECT U&'\D83D';""",
        """SELECT U&'\xyz1';""",
        """SELECT U&'ab\';""",
    };

    [Theory]
    [MemberData(nameof(Bypasses))]
    public void Single_quoted_E_and_Unicode_escaped_spellings_are_refused(string sql) =>
        Assert.True(Throws(sql), "accepted: " + sql);

    private static bool Throws(string sql)
    {
        try { P(sql); return false; } catch (MigrationException) { return true; }
    }

    public static TheoryData<string> Accepted() => new()
    {
        "SELECT E'\\n';",
        "SELECT $$x$$ || 'y';",
        "SELECT $$x$$, E'a\\nb';",
        "SELECT E'\\u0044\\U00000044';",
        "SELECT E'\\.\\_\\-\\ \\\\';",
        "SELECT E'a\\tb\\\\c';",
        "SELECT E'\\x41\\101\\u0041\\U00000041';",
        "SELECT E'\\u00e9\\u0627';",
        "SELECT U&'\\0627\\0644\\0641';",
        "SELECT U&'\\+000627 \\\\ x';",
        "INSERT INTO t VALUES (U&'\\0627\\0644\\0641\\0631\\0639', 'Main Branch', true);",
        "SELECT 'it''s fine';",
        "SELECT 'a' || 'b';",
        "SELECT 'a'\n || 'b';",
        "SELECT 'a'\n, 'b';",
        "SELECT x ~ '^[0-9a-f]{32}\\.enc$' FROM t;",
        "SELECT E'\\\\.';",
        // an escape-spelled call that decodes to exactly the one permitted form (pg_advisory_xact_lock with one bigint literal) is the permitted call
        """CREATE FUNCTION f() RETURNS void LANGUAGE sql AS E'SELECT p\x67_advisory_xact_lock(\x31)';""",
        // data literals that carry words which are only keywords in code stay data
        "INSERT INTO p VALUES ('attachment.retention.execute', 'copy of merge');",
        "COMMENT ON TABLE t IS 'don''t copy or merge; language c';",
        "SELECT 'x.execute', E'y\\nexecute';",
        // legitimate single-quoted bodies
        "CREATE FUNCTION f() RETURNS int LANGUAGE sql AS 'SELECT 1';",
        "CREATE FUNCTION f() RETURNS int LANGUAGE sql AS E'SELECT 1\\n';",
        "CREATE FUNCTION f() RETURNS int AS 'SELECT 1' LANGUAGE sql;",
        "CREATE FUNCTION f() RETURNS int LANGUAGE plpgsql AS 'BEGIN RETURN 1; END';",
        "CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS 'BEGIN RAISE EXCEPTION ''not allowed''; END';",
        "CREATE FUNCTION f(a text) RETURNS text LANGUAGE sql AS 'SELECT ''x'' || a';",
        "DO 'BEGIN PERFORM 1; END';",
        "DO LANGUAGE plpgsql 'BEGIN PERFORM 1; END';",
        "DO E'BEGIN\\n PERFORM 1;\\nEND';",
        "CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS 'BEGIN PERFORM pg_advisory_xact_lock(7); END';",
        "CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS $$ BEGIN PERFORM pg_advisory_xact_lock(7); END $$;",
        "CREATE FUNCTION f() RETURNS void LANGUAGE plpgsql AS $fn$ BEGIN RAISE EXCEPTION 'a''b'; END $fn$;",
    };

    [Theory]
    [MemberData(nameof(Accepted))]
    public void Legitimate_literals_and_bodies_stay_accepted(string sql) => P(sql);

    [Fact]
    public void Every_embedded_migration_of_both_sets_passes_the_whole_set_check_with_the_literal_rules()
    {
        var system = MigrationScript.LoadEmbedded();
        var company = MigrationScript.LoadEmbeddedCompany();
        Assert.True(system.Count >= 49);
        Assert.True(company.Count >= 85);
        MigrationGuard.EnsureAcceptableSet(system);
        MigrationGuard.EnsureAcceptableSet(company);
    }

    [Theory]
    [InlineData("a''b", false, false, "a'b")]
    [InlineData(@"a\nb", true, false, "a\nb")]
    [InlineData(@"a\nb", false, false, @"a\nb")]
    [InlineData(@"\x41\101\u0041\U00000041", true, false, "AAAA")]
    [InlineData(@"\b\f\r\t", true, false, "\b\f\r\t")]
    [InlineData(@"\.\\\'", true, false, ".\\'")]
    [InlineData(@"\x", true, false, "x")]
    [InlineData(@"\0670", true, false, "70")]       // octal takes at most three digits: \067 is "7"
    [InlineData(@"\0627\0644", false, true, "ال")]
    [InlineData(@"\\ \+000627", false, true, "\\ ا")]
    [InlineData(@"\0627", false, false, @"\0627")]
    public void Literal_content_is_decoded_as_the_server_does(string raw, bool backslash, bool unicode, string expected) =>
        Assert.Equal(expected, MigrationSqlLexer.DecodeLiteral(raw, backslash, unicode));
}
