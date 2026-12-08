using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntryParent;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The tracking reassignment document and the second parent of tracking entries (Phase 3.8C slice S4b, company migration 0061; owner decision D-485, OQ-7 option (a)): the opaque names are DERIVED from their logical tokens, and the SQL carries EXACTLY the two
/// owner-approved safeguard changes and nothing else of the same kind: two "DROP NOT NULL" statements on the two parent columns of the tracking entry table, ONE "CREATE OR REPLACE FUNCTION" naming the 0056 entry guard whose old posting-parent lines are kept
/// word for word, no other DROP, no dynamic SQL, no SECURITY DEFINER, no trigger switching; the exact-one-parent CHECK exists.
/// </summary>
public class TrackingReassignmentSchemaDerivationTests
{
    private const int Version = 61;

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.tracking-reassignment.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static readonly string[] Entities = ["TrackingReassignment", "TrackingReassignmentLine", "ItemTrackingEntryParent"];
    private static string Raw() => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql;
    private static string Sql() => Regex.Replace(Raw(), "--[^\n]*", "");
    private static bool Own(string key) => Entities.Any(e => key == e || key.StartsWith(e + ".", StringComparison.Ordinal));

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Own(kv.Key)).ToList();
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Own(kv.Key)).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        foreach (var n in names) Assert.Contains(n, Sql());
        var created = Regex.Matches(Sql(), @"CREATE (?:UNIQUE )?(?:TABLE|INDEX|FUNCTION|TRIGGER|CONSTRAINT TRIGGER) (\w+)").Select(m => m.Groups[1].Value);
        Assert.All(created, c => Assert.Contains(c, names));
    }

    [Fact]
    public void The_sql_carries_exactly_the_two_approved_drops_and_the_one_approved_function_replacement_and_nothing_else_of_that_kind()
    {
        var sql = Sql();
        // the two DROP statements: exactly these, on exactly the two parent columns of the entry table
        Assert.Equal(2, Regex.Matches(sql, @"\bDROP\b", RegexOptions.IgnoreCase).Count);
        Assert.Equal([$"ALTER TABLE {TE.Table} ALTER COLUMN {TE.PostingId} DROP NOT NULL", $"ALTER TABLE {TE.Table} ALTER COLUMN {TE.PostingLineNo} DROP NOT NULL"],
            Regex.Matches(sql, @"^ALTER TABLE \w+ ALTER COLUMN \w+ DROP NOT NULL(?=;)", RegexOptions.Multiline).Select(m => m.Value));
        // the one replacement: the entry guard of 0056, and no other function is replaced
        Assert.Equal([TE.FnGuard], Regex.Matches(sql, @"CREATE OR REPLACE FUNCTION (\w+)").Select(m => m.Groups[1].Value));
        // every other ALTER TABLE is an ADD on the entry table (two columns, two constraints); no other table is altered
        var alters = Regex.Matches(sql, @"^ALTER TABLE (\w+) (ADD COLUMN|ADD CONSTRAINT|ALTER COLUMN) ", RegexOptions.Multiline).Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();
        Assert.Equal(6, alters.Count);
        Assert.All(alters, a => Assert.Equal(TE.Table, a.Item1));
        Assert.Equal(2, alters.Count(a => a.Item2 == "ADD COLUMN")); Assert.Equal(2, alters.Count(a => a.Item2 == "ADD CONSTRAINT")); Assert.Equal(2, alters.Count(a => a.Item2 == "ALTER COLUMN"));
        Assert.Equal(6, Regex.Matches(sql, @"ALTER TABLE", RegexOptions.IgnoreCase).Count);
        // none of the forms the migration guard treats as neutralizers
        Assert.DoesNotContain("SECURITY DEFINER", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("EXECUTE ", Regex.Replace(sql, @"EXECUTE FUNCTION \w+\(", ""), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("search_path", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DISABLE TRIGGER", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("TRUNCATE ", Regex.Replace(sql, @"BEFORE TRUNCATE", ""), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DELETE FROM", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Regex.Matches(sql, @"\b(?:INSERT\s+INTO|UPDATE)\s+t_[0-9a-f]{8}\b", RegexOptions.IgnoreCase));   // no row is written or changed by the migration
    }

    [Fact]
    public void The_replaced_entry_guard_keeps_every_posting_parent_and_serial_line_of_the_0056_function_word_for_word()
    {
        var old = MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == 56).Sql;
        string Body(string sql, string header)
        {
            var start = sql.IndexOf(header, StringComparison.Ordinal);
            Assert.True(start >= 0, header);
            var end = sql.IndexOf("\n$$;", start, StringComparison.Ordinal);
            return sql[start..end];
        }
        var oldBody = Body(old, $"CREATE FUNCTION {TE.FnGuard}()");
        var newBody = Body(Raw(), $"CREATE OR REPLACE FUNCTION {TE.FnGuard}()");
        var newLines = newBody.Split('\n').Select(l => l.Trim()).ToHashSet();
        var lost = oldBody.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("CREATE FUNCTION", StringComparison.Ordinal) && l != "RETURNS trigger LANGUAGE plpgsql AS $$" && !newLines.Contains(l)).ToList();
        Assert.Empty(lost);
        Assert.Contains("the tracking ledger is never emptied as a whole", newBody);
        Assert.Contains("tracking ledger entries are append-only", newBody);
    }

    [Fact]
    public void The_exactly_one_parent_check_the_unique_direction_index_and_the_deferred_posted_check_exist_and_the_function_is_the_one_listed_in_the_allowlist()
    {
        var sql = Sql();
        Assert.Matches($@"ADD CONSTRAINT {TP.CkParent} CHECK \([\s\S]*num_nonnulls\({TE.PostingId}, {TP.ReassignmentId}\) = 1", sql);
        Assert.Contains($"CREATE UNIQUE INDEX {TP.UqReassignmentDirection} ON {TE.Table} ({TP.ReassignmentId}, {TP.ReassignmentLineNo}, {TE.Direction}) WHERE {TP.ReassignmentId} IS NOT NULL", sql);
        Assert.Contains($"CREATE CONSTRAINT TRIGGER {TP.TrCheck} AFTER INSERT ON {TE.Table} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.{TP.ReassignmentId} IS NOT NULL)", sql);
        var entry = Assert.Single(MigrationGuard.ApprovedFunctionReplacements, a => a.Migration.StartsWith("0061_", StringComparison.Ordinal));
        Assert.Equal(TE.FnGuard, entry.Function);
        Assert.Equal(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Checksum, entry.Checksum);
        Assert.All(MigrationGuard.ApprovedNotNullDrops, d => Assert.Equal(entry.Checksum, d.Checksum));
    }
}
