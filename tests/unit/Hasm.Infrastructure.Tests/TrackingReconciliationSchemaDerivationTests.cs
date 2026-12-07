using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using ISR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingOff;
using TR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingReconcile;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The tracking reconciliation triggers and the flag-OFF rule (Phase 3.8C slice S2b, company migration 0057; design docs/PHASE-3.8C-DESIGN.md 5.1, 5.2 and 11 (T1, T9, T10), plan section S2b): the opaque names are DERIVED from their logical tokens, the migration
/// is additive (five functions, four triggers, no table, column, index, row, grant or constraint; no drop, no replacement, no dynamic SQL, no SECURITY DEFINER, no trigger switching), the only triggers on existing tables are the named ones, the comparison takes
/// the position row lock before it reads, and the cost-side trigger leaves an untracked item before any position, balance or serial figure is read.
/// </summary>
public class TrackingReconciliationSchemaDerivationTests
{
    private const int Version = 57;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.tracking-reconciliation.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static readonly string[] Entities = ["TrackingReconcile", "ItemTrackingOff"];
    private static string Raw() => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql;
    private static string Sql() => Regex.Replace(Raw(), "--[^\n]*", "");
    private static bool Own(string key) => Entities.Any(e => key == e || key.StartsWith(e + ".", StringComparison.Ordinal));

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Own(kv.Key)).ToList();
        Assert.Equal(9, entries.Count);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Own(kv.Key)).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        foreach (var n in names) Assert.Contains(n, Sql());   // every name of the dictionary is used by the SQL
        var created = Regex.Matches(Sql(), @"CREATE (?:UNIQUE )?(?:TABLE|INDEX|FUNCTION|TRIGGER|CONSTRAINT TRIGGER) (\w+)").Select(m => m.Groups[1].Value);
        Assert.All(created, c => Assert.Contains(c, names));
    }

    [Fact]
    public void The_migration_is_additive_new_functions_and_triggers_only_and_the_triggers_on_existing_tables_are_exactly_the_named_ones()
    {
        var sql = Sql();
        Assert.Equal(0, Regex.Matches(sql, @"CREATE (?:UNIQUE )?(?:TABLE|INDEX) ").Count);
        Assert.Equal(5, Regex.Matches(sql, @"CREATE FUNCTION ").Count);
        Assert.Equal(1, Regex.Matches(sql, @"CREATE TRIGGER ").Count);
        Assert.Equal(3, Regex.Matches(sql, @"CREATE CONSTRAINT TRIGGER ").Count);
        Assert.Equal(0, Regex.Matches(sql, @"ALTER ").Count);                 // no existing table is altered
        Assert.Equal(0, Regex.Matches(sql, @"INSERT INTO |UPDATE [a-z]|GRANT |REVOKE ").Count);   // no row written, nothing granted, nothing revoked
        var onTables = Regex.Matches(sql, @"(?:BEFORE|AFTER) [A-Z ]+ ON (t_[0-9a-f]{8})").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(new[] { TE.Table, TB.Table, CE.Table, I.Table }.Order().ToList(), onTables.Order().ToList());   // each exactly once
        Assert.Contains($"AFTER INSERT ON {CE.Table} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {TR.FnCost}()", sql);   // the hot table: one deferred row trigger, INSERT only
        Assert.Contains($"AFTER INSERT ON {TE.Table} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {TR.FnEntry}()", sql);
        Assert.Contains($"AFTER INSERT OR UPDATE ON {TB.Table} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {TR.FnBalance}()", sql);
        Assert.Contains($"BEFORE UPDATE ON {I.Table} FOR EACH ROW", sql);
        Assert.Contains($"EXECUTE FUNCTION {TO.FnGuard}()", sql);
        var bare = Regex.Replace(sql, @"BEFORE UPDATE ON|AFTER INSERT OR UPDATE ON|AFTER INSERT ON", "");
        foreach (var forbidden in new[] { "DROP ", "DELETE ", "TRUNCATE", "CREATE OR REPLACE", "SECURITY DEFINER", "EXECUTE format", "EXECUTE '", "SEARCH_PATH", "set_config", "DISABLE TRIGGER", "ENABLE TRIGGER", "LOCK TABLE", "session_replication_role", "current_setting" })
            Assert.DoesNotContain(forbidden, bare, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, Raw().Split("-- Migration 0057:").Length - 1);
    }

    [Fact]
    public void The_comparison_locks_the_position_row_before_it_reads_the_figures_and_the_cost_trigger_leaves_an_untracked_item_before_any_comparison()
    {
        var sql = Sql();
        var core = sql[sql.IndexOf($"CREATE FUNCTION {TR.FnCore}", StringComparison.Ordinal)..sql.IndexOf($"CREATE FUNCTION {TR.FnEntry}", StringComparison.Ordinal)];
        var lockAt = core.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal);
        Assert.True(lockAt > 0, "the position row is locked");
        Assert.True(lockAt < core.IndexOf($"FROM {TB.Table}", StringComparison.Ordinal), "the position lock precedes the lot balance read");
        Assert.True(lockAt < core.IndexOf($"FROM {ISR.Table}", StringComparison.Ordinal), "the position lock precedes the serial count");
        Assert.Contains($"FROM {CP.Table} p WHERE p.{CP.ItemId} = p_item AND p.{CP.WarehouseId} = p_warehouse FOR NO KEY UPDATE", core);
        Assert.Contains("RAISE EXCEPTION 'the tracked quantity of an item in a warehouse equals its cost position'", core);
        Assert.Contains($"lots + serials <> COALESCE(pos, 0)", core);
        var cost = sql[sql.IndexOf($"CREATE FUNCTION {TR.FnCost}", StringComparison.Ordinal)..sql.IndexOf($"CREATE FUNCTION {TO.FnGuard}", StringComparison.Ordinal)];
        Assert.True(cost.IndexOf($"FROM {I.Table} i WHERE i.{I.Id} = NEW.{CE.ItemId}", StringComparison.Ordinal) is > 0 and var itemAt && itemAt < cost.IndexOf($"PERFORM {TR.FnCore}", StringComparison.Ordinal));
        Assert.DoesNotContain($"FROM {CP.Table}", cost);             // the cost trigger itself reads no position, balance or serial figure: only the comparison function does, and only for a tracked item
        Assert.DoesNotContain($"FROM {TB.Table}", cost);
        Assert.DoesNotContain($"FROM {ISR.Table}", cost);
        Assert.Contains($"IF COALESCE(tracked, false) THEN PERFORM {TR.FnCore}", cost);
        Assert.Equal(2, Regex.Matches(sql, "FOR NO KEY UPDATE").Count);   // the comparison and the flag-OFF rule (the lock that turns a stale REPEATABLE READ snapshot into a serialization failure)
        var off = sql[sql.IndexOf($"CREATE FUNCTION {TO.FnGuard}", StringComparison.Ordinal)..];
        Assert.Contains("RAISE EXCEPTION 'tracking_change_item_has_tracking_balance'", off);
        Assert.Contains($"WHEN ((OLD.{I.IsLot} AND NOT NEW.{I.IsLot}) OR (OLD.{I.IsSerial} AND NOT NEW.{I.IsSerial}) OR (OLD.{I.HasExpiry} AND NOT NEW.{I.HasExpiry}))", off);   // fires only when a flag goes from on to off
    }

    [Fact]
    public void The_runtime_privilege_catalog_is_unchanged_by_this_migration_no_table_no_column_grant_no_function_grant()
    {
        var statements = CompanyRuntimePrivileges.SchemaStatements("r");
        Assert.DoesNotContain(statements, s => s.Contains(TR.FnCore) || s.Contains(TO.FnGuard) || s.Contains("FUNCTION"));
        Assert.DoesNotContain(CompanyRuntimePrivileges.Tables, t => t.Table == CE.Table && t.Privileges.Contains("UPDATE"));   // the cost entry table stays append-only (SELECT, INSERT)
        Assert.Contains("UPDATE", Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == CP.Table).Privileges);   // the row lock FOR NO KEY UPDATE needs UPDATE on the position: it already holds it
    }
}
