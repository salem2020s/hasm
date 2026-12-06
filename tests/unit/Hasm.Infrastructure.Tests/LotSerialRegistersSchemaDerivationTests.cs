using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using IL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using IS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using IT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTracking;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The lot and serial registers and the item tracking flag trigger (Phase 3.8C slice S1b, company migration 0054; design docs/PHASE-3.8C-DESIGN.md 5.1, 6 and 11, owner decisions D-219 and D-256, record D-452): the opaque names are
/// DERIVED from their logical tokens, the migration is additive (two tables, two indexes, three functions, five triggers; no drop, no replacement, no dynamic SQL, no SECURITY DEFINER, no trigger switching, no row written) and the
/// runtime catalog grants SELECT and INSERT only.
/// </summary>
public class LotSerialRegistersSchemaDerivationTests
{
    private const int Version = 54;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.lot-serial-registers.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static string Raw() => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql;
    private static string Sql() => Regex.Replace(Raw(), "--[^\n]*", "");
    private static bool Own(string key) => key is "ItemLot" or "ItemSerial" || key.StartsWith("ItemLot.", StringComparison.Ordinal) || key.StartsWith("ItemSerial.", StringComparison.Ordinal) || key.StartsWith("ItemTracking.", StringComparison.Ordinal);

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Own(kv.Key)).ToList();
        Assert.Equal(45, entries.Count);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Own(kv.Key)).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        foreach (var n in names) Assert.Contains(n, Sql());   // every name of the dictionary is used by the SQL
        var created = Regex.Matches(Sql(), @"CREATE (?:UNIQUE )?(?:TABLE|INDEX|FUNCTION|TRIGGER|CONSTRAINT TRIGGER) (\w+)").Select(m => m.Groups[1].Value);
        Assert.All(created, c => Assert.Contains(c, names));
        Assert.All(Regex.Matches(Sql(), @"CONSTRAINT (k_[0-9a-f]{8})").Select(m => m.Groups[1].Value), c => Assert.Contains(c, names));
    }

    [Fact]
    public void The_migration_is_additive_two_tables_three_functions_five_triggers_and_nothing_replaced_or_written()
    {
        var sql = Sql();
        Assert.Equal(2, Regex.Matches(sql, @"CREATE TABLE ").Count);
        Assert.Equal(2, Regex.Matches(sql, @"CREATE INDEX ").Count);
        Assert.Equal(3, Regex.Matches(sql, @"CREATE FUNCTION ").Count);
        Assert.Equal(5, Regex.Matches(sql, @"CREATE TRIGGER ").Count);
        Assert.Equal(0, Regex.Matches(sql, @"CREATE CONSTRAINT TRIGGER ").Count);
        Assert.Equal(0, Regex.Matches(sql, @"ALTER TABLE ").Count);   // no existing table is altered
        Assert.Equal(2, Regex.Matches(sql, @"REVOKE ALL ON TABLE ").Count);
        Assert.Contains($"CREATE TRIGGER {IL.TrRow} BEFORE INSERT OR UPDATE OR DELETE ON {IL.Table} FOR EACH ROW EXECUTE FUNCTION {IL.FnGuard}()", sql);
        Assert.Contains($"CREATE TRIGGER {IL.TrTruncate} BEFORE TRUNCATE ON {IL.Table} FOR EACH STATEMENT EXECUTE FUNCTION {IL.FnGuard}()", sql);
        Assert.Contains($"CREATE TRIGGER {IS.TrRow} BEFORE INSERT OR UPDATE OR DELETE ON {IS.Table} FOR EACH ROW EXECUTE FUNCTION {IS.FnGuard}()", sql);
        Assert.Contains($"CREATE TRIGGER {IS.TrTruncate} BEFORE TRUNCATE ON {IS.Table} FOR EACH STATEMENT EXECUTE FUNCTION {IS.FnGuard}()", sql);
        Assert.Contains($"CREATE TRIGGER {IT.TrRow} BEFORE INSERT OR UPDATE ON {CompanySchema.Item.Table} FOR EACH ROW EXECUTE FUNCTION {IT.FnGuard}()", sql);   // the ONLY object on an existing table
        Assert.Equal(1, Regex.Matches(sql, @"ON " + CompanySchema.Item.Table + @"\b").Count);
        var bare = Regex.Replace(sql, @"BEFORE INSERT OR UPDATE OR DELETE ON|BEFORE INSERT OR UPDATE ON|BEFORE TRUNCATE ON", "");
        foreach (var forbidden in new[] { "DROP ", "DELETE ", "UPDATE ", "TRUNCATE", "GRANT ", "CREATE OR REPLACE", "SECURITY DEFINER", "EXECUTE format", "EXECUTE '", "set_config", "SEARCH_PATH", "DISABLE TRIGGER", "ENABLE TRIGGER", "ALTER ", "LOCK TABLE", "INSERT INTO " })
            Assert.DoesNotContain(forbidden, bare, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch($@"ON {CompanySchema.StockPosting.Table}\b", sql);   // no trigger on any ledger or stock table
        Assert.DoesNotMatch($@"ON {CompanySchema.CostPosition.Table}\b", sql);
        Assert.DoesNotMatch($@"ON {CompanySchema.JournalEntry.Table}\b", sql);
        Assert.Equal(1, Raw().Split("-- Migration 0054:").Length - 1);
    }

    [Fact]
    public void The_trigger_function_of_the_item_names_every_rule_and_takes_no_lock_of_its_own()
    {
        var sql = Sql();
        var fn = sql[sql.IndexOf($"CREATE FUNCTION {IT.FnGuard}", StringComparison.Ordinal)..sql.IndexOf($"CREATE TRIGGER {IT.TrRow}", StringComparison.Ordinal)];
        foreach (var code in new[] { "serial_item_needs_whole_unit", "tracking_change_item_negative_eligible", "tracking_change_item_has_stock", "tracking_change_item_in_use" }) Assert.Contains($"RAISE EXCEPTION '{code}'", fn);
        Assert.DoesNotContain("FOR UPDATE", fn);   // the UPDATE already holds the item row lock; every posting path takes the item rows FOR SHARE
        Assert.DoesNotContain("FOR SHARE", fn);
        Assert.Contains("ORDER BY f." + CompanySchema.NegativeStockItemFlag.Id + " DESC LIMIT 1", fn);   // the LATEST eligibility row decides
        Assert.Contains($"p.{CompanySchema.CostPosition.Quantity} <> 0", fn);   // a negative or positive position is stock
        // the trigger is NOT stricter than the service: an approved stocktake is not read here
        Assert.DoesNotContain(CompanySchema.StocktakeLine.CountedBaseQuantity, fn);
        foreach (var message in new[] { "the lot register is append-only", "the lot register is never emptied as a whole", "a lot belongs to an item with the lot or the expiry flag", "a lot of an item with the expiry flag needs an expiry date",
                     "the serial register is never emptied as a whole", "serial numbers are never deleted", "a serial number belongs to an item with the serial flag", "a serial of an item with the expiry flag needs an expiry date",
                     "a new serial number is in stock", "only the state and the warehouse of a serial number can change" })
            Assert.Contains($"RAISE EXCEPTION '{message}", sql);
        Assert.Contains($"CONSTRAINT {IL.UqItemCode} UNIQUE ({IL.ItemId}, {IL.LotCode})", sql);   // CQ-2: one lot per item and lot code
        Assert.Contains($"CONSTRAINT {IS.UqItemSerial} UNIQUE ({IS.ItemId}, {IS.SerialNo})", sql);   // CQ-1: unique per item for all time
        Assert.Contains($"FOREIGN KEY ({IS.LotId}, {IS.ItemId}) REFERENCES {IL.Table} ({IL.Id}, {IL.ItemId})", sql);   // a serial's lot belongs to the SAME item
        Assert.Contains($"num_nonnulls({IL.FirstDocumentId}, {IL.FirstAdjustmentId}) <= 1", sql);   // at most one in the CHECK (a CHECK can never be replaced), exactly one in the INSERT guards (functions)   // M-3 of the review of PR 543: exactly one registering source (stock document or stock adjustment)
        Assert.Contains($"num_nonnulls({IS.FirstDocumentId}, {IS.FirstAdjustmentId}) <= 1", sql);
        Assert.Contains("a lot is registered by exactly one source", sql);
        Assert.Contains("a serial number is registered by exactly one source", sql);
        Assert.Contains($"{IS.FirstAdjustmentId} IS DISTINCT FROM OLD.{IS.FirstAdjustmentId}", sql);   // frozen like every other column
        Assert.Contains("(TG_OP = 'INSERT' OR NOT OLD.", fn);   // M-2: the whole-unit rule is checked on insert, when the serial flag switches on or when the base unit changes only
    }

    [Fact]
    public void The_runtime_catalog_grants_select_and_insert_only_on_the_two_registers()
    {
        foreach (var table in new[] { IL.Table, IS.Table })
        {
            var grant = Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == table);
            Assert.Equal(["SELECT", "INSERT"], grant.Privileges);
        }
    }
}
