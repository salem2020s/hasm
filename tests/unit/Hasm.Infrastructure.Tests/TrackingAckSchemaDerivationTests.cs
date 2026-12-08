using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The quantity-only tracking acknowledgement (owner decision OQ-3 option (b), D-485 (2), D-488; company migration 0062): the opaque names are DERIVED from their logical tokens, the migration is purely ADDITIVE (one table, one function, two
/// triggers; no DROP, no ALTER, no function replacement, no data statement, no grant, no SECURITY DEFINER), and the runtime privilege catalogue deliberately does NOT list the table (the runtime role can neither read nor write it).
/// </summary>
public class TrackingAckSchemaDerivationTests
{
    private const int Version = 62;
    private const string Entity = "TrackingQuantityOnlyAck";

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.tracking-ack.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static string Sql() => Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql, "--[^\n]*", "");
    private static bool Own(string key) => key == Entity || key.StartsWith(Entity + ".", StringComparison.Ordinal);

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Own(kv.Key)).ToList();
        Assert.Equal(10, entries.Count);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.DoesNotContain(names, CompanySchema.Map.Where(kv => !Own(kv.Key)).Select(kv => kv.Value).ToHashSet().Contains);
        foreach (var n in names) Assert.Contains(n, Sql());
        Assert.All(Regex.Matches(Sql(), @"CREATE (?:UNIQUE )?(?:TABLE|INDEX|FUNCTION|TRIGGER) (\w+)").Select(m => m.Groups[1].Value), c => Assert.Contains(c, names));
    }

    [Fact]
    public void The_migration_is_purely_additive_and_needs_no_migration_guard_exception()
    {
        var sql = Sql();
        Assert.DoesNotMatch(@"\b(DROP|ALTER|REPLACE|INSERT|UPDATE\s+\w+\s+SET|DELETE|TRUNCATE\s+\w|GRANT|REVOKE|SECURITY\s+DEFINER|EXECUTE\s+(?!FUNCTION))\b", sql.Replace("EXECUTE FUNCTION", "").Replace("BEFORE INSERT OR UPDATE OR DELETE", "").Replace("BEFORE TRUNCATE", "").Replace("TG_OP <> 'INSERT'", "").Replace("RAISE EXCEPTION", ""));
        Assert.Single(Regex.Matches(sql, @"CREATE TABLE "));
        Assert.Single(Regex.Matches(sql, @"CREATE FUNCTION "));
        Assert.Equal(2, Regex.Matches(sql, @"CREATE TRIGGER ").Count);
        Assert.Contains("clock_timestamp()", sql);                                                          // the guard assigns the time
    }

    [Fact]
    public void The_runtime_privilege_catalogue_does_not_list_the_register_so_the_runtime_role_holds_nothing_on_it()
    {
        Assert.DoesNotContain(CompanyRuntimePrivileges.Tables, t => t.Table == CompanySchema.TrackingQuantityOnlyAck.Table);
        Assert.DoesNotContain(CompanyRuntimePrivileges.ColumnUpdates, t => t.Table == CompanySchema.TrackingQuantityOnlyAck.Table);
    }
}
