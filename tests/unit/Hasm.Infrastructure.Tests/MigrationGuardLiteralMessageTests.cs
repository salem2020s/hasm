using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Migration guard, string literals, review follow-ups (docs/review-records/migguard-hardening-review-2026-12-16.md): refusal messages say what was refused and why,
/// and the documented false positives (docs/MIGRATION-GUARD.md, "String literals") are refused fail closed.
/// </summary>
public class MigrationGuardLiteralMessageTests
{
    private static MigrationScript P(string sql) => MigrationScript.Parse("0002_x.sql", sql);

    [Theory]
    [InlineData("SELECT E'a\\vb';", "backslash escape \\v")]
    [InlineData("SELECT E'a\\Rb';", "backslash escape \\R")]
    [InlineData("SELECT 'a'\n'b';", "string continuation")]
    [InlineData("SELECT U&'a' UESCAPE '!';", "UESCAPE")]
    [InlineData("SELECT $$x$$'y';", "directly after a dollar-quoted string")]
    [InlineData("SELECT E'\\u00';", "malformed")]
    [InlineData("INSERT INTO t VALUES ('''A'' ''B''');", "cannot be read again as SQL")]
    [InlineData("SELECT E'\\377';", "above 0x7F")]
    public void Refusals_say_what_was_refused_and_why(string sql, string fragment)
    {
        var e = Assert.Throws<MigrationException>(() => P(sql));
        Assert.Contains(fragment, e.Message, StringComparison.Ordinal);
    }

    // False positives on purpose (stricter than the server): every literal can be a function or DO body, so it is read again as SQL.
    [Theory]
    [InlineData("INSERT INTO t VALUES ('''A'' ''B''');")]
    [InlineData("INSERT INTO t VALUES ('Price 100$$');")]
    [InlineData("INSERT INTO t VALUES ('see U&\"x\"');")]
    [InlineData("INSERT INTO t VALUES ('''C:\\dir\\''');")]
    [InlineData("CREATE FUNCTION f(x text DEFAULT 'copy') RETURNS void LANGUAGE sql AS $$ SELECT 1 $$;")]
    public void Documented_false_positives_are_refused(string sql) => Assert.Throws<MigrationException>(() => P(sql));
}
