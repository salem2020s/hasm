using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>Per-user preferences (P1 backend, D-297, system migration 0043): the physical names are the deterministic derivation of their logical tokens (tools/schema/system-user-preference.cjs), unique, absent from every other migration, and the migration is strictly additive: one table, its indexes and the revoke from PUBLIC.</summary>
public class UserPreferenceSchemaDerivationTests
{
    private const int Version = 43;

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.system.user-preference.v1:" + token)))[..8].ToLowerInvariant();
    }

    [Fact]
    public void The_names_are_the_deterministic_derivation_of_their_tokens_and_unique()
    {
        var all = typeof(SystemSchema.UserPreference).GetFields().Where(f => f.IsLiteral).ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);
        Assert.Equal(20, all.Count);
        foreach (var (field, name) in all)
        {
            var token = field == "Table" ? "UserPreference" : "UserPreference." + field;
            Assert.Equal(Derive(token), name);
            Assert.Equal(name, SystemSchema.Map[field == "Table" ? "UserPreference.Table" : token]);
        }
        Assert.Equal(all.Count, all.Values.Distinct().Count());
        Assert.Equal(SystemSchema.Map.Count, SystemSchema.Map.Values.Distinct().Count());
        var elsewhere = Regex.Matches(string.Join("\n", MigrationScript.LoadEmbedded().Where(s => s.Version != Version).Select(s => s.Sql)), @"\b[tcfkr]_[0-9a-f]{8}\b").Select(m => m.Value).ToHashSet();
        foreach (var name in all.Values) Assert.DoesNotContain(name, elsewhere);
    }

    [Fact]
    public void The_migration_is_additive_and_creates_only_the_table_its_indexes_and_the_revoke()
    {
        var script = MigrationScript.LoadEmbedded().Single(s => s.Version == Version);
        var sql = Regex.Replace(script.Sql, "--[^\n]*", "");
        Assert.Single(Regex.Matches(sql, @"\bCREATE\s+TABLE\b"));
        Assert.Equal(3, Regex.Matches(sql, @"\bCREATE\s+(UNIQUE\s+)?INDEX\b").Count);
        Assert.DoesNotMatch(new Regex(@"\b(OR\s+REPLACE|DROP|ALTER|INSERT|UPDATE|DELETE|DISABLE|ENABLE|TRIGGER|FUNCTION|EXECUTE|SECURITY\s+DEFINER|search_path|set_config)\b|\bTRUNCATE\b", RegexOptions.IgnoreCase), sql);
        Assert.Empty(Regex.Matches(sql, @"\bpg_\w+"));
        Assert.Contains($"REVOKE ALL ON TABLE {SystemSchema.UserPreference.Table} FROM PUBLIC", sql);
        Assert.Contains($"REFERENCES {SystemSchema.User.Table} ({SystemSchema.User.Id})", sql);
        Assert.Contains($"octet_length({SystemSchema.UserPreference.Value}::text) <= 32768", sql);
        MigrationGuard.EnsureAcceptable(script.Name, script.Sql);
    }

    [Fact]
    public void The_runtime_account_may_read_insert_and_delete_and_update_only_the_value_revision_and_time()
    {
        var grant = SystemRuntimePrivileges.Tables.Single(t => t.Logical == "UserPreference");
        Assert.Equal(SystemSchema.UserPreference.Table, grant.Table);
        Assert.Equal(["SELECT", "INSERT", "DELETE"], grant.Privileges);
        Assert.Equal([SystemSchema.UserPreference.Value, SystemSchema.UserPreference.Revision, SystemSchema.UserPreference.UpdatedAtUtc], grant.UpdateColumns);
    }
}
