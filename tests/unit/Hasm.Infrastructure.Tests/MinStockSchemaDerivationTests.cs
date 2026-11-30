using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The opaque names of the minimum-stock company migration (owner decision D-296 P3; company migration 0047) are DERIVED, not invented: prefix + the first 8 hex digits of SHA-256("hasm.company.min-stock.v1:" + logical token),
/// exactly as <c>tools/schema/company-0047-min-stock.cjs</c> generates them. The migration is additive: one table, one guard function and its triggers; it drops, grants, replaces and seeds nothing.
/// </summary>
public class MinStockSchemaDerivationTests
{
    private const int Version = 47;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.min-stock.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static IEnumerable<KeyValuePair<string, string>> OwnEntries() => CompanySchema.Map.Where(kv => kv.Key.Split('.')[0] == "ItemMinStock");

    private static string Sql() => Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql, "--[^\n]*", "");

    [Fact]
    public void Every_min_stock_name_is_the_deterministic_derivation_of_its_logical_token()
    {
        var entries = OwnEntries().ToList();
        Assert.Equal(17, entries.Count);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
    }

    [Fact]
    public void Min_stock_names_are_unique_and_collide_with_no_other_company_or_system_name()
    {
        var names = OwnEntries().Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => kv.Key.Split('.')[0] != "ItemMinStock").Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        var system = Regex.Matches(string.Join("\n", MigrationScript.LoadEmbedded().Select(s => s.Sql)), @"\b[tcfkr]_[0-9a-f]{8}\b").Select(m => m.Value).ToHashSet();
        Assert.DoesNotContain(names, system.Contains);
    }

    [Fact]
    public void The_migration_is_additive_one_table_no_drop_grant_replacement_alter_or_seed_and_is_guarded_against_truncate()
    {
        var sql = Sql();
        Assert.DoesNotMatch(@"\bDROP\b", sql);
        Assert.DoesNotMatch(@"\bGRANT\b", sql);
        Assert.DoesNotMatch(@"\bALTER\b", sql);
        Assert.DoesNotMatch(@"\bCREATE\s+OR\s+REPLACE\b", sql);
        Assert.DoesNotMatch(@"\bDISABLE\s+TRIGGER\b", sql);
        Assert.DoesNotMatch(@"\bSECURITY\s+DEFINER\b", sql);
        Assert.Equal(1, Regex.Matches(sql, @"\bCREATE\s+TABLE\b").Count);
        Assert.DoesNotMatch(@"\b(INSERT\s+INTO|DELETE\s+FROM|UPDATE)\s+t_", Regex.Replace(sql, @"CREATE FUNCTION.*?\$\$;", "", RegexOptions.Singleline));
        var table = CompanySchema.ItemMinStock.Table;
        Assert.Contains($"CREATE TABLE {table}", sql);
        Assert.Contains($"BEFORE INSERT OR UPDATE OR DELETE ON {table}", sql);
        Assert.Contains($"BEFORE TRUNCATE ON {table}", sql);
        Assert.Contains($"REVOKE ALL ON TABLE {table} FROM PUBLIC", sql);
        // a threshold references only the item and the warehouse tables: no stock, costing, ledger or document table
        var refs = Regex.Matches(sql, @"REFERENCES\s+(\w+)").Select(m => m.Groups[1].Value).ToHashSet();
        Assert.True(refs.SetEquals([CompanySchema.Item.Table, CompanySchema.Warehouse.Table]));
    }

    [Fact]
    public void Available_quantity_is_not_defined_without_an_approved_reservation_rule_and_the_audit_events_are_inside_the_inventory_range()
    {
        Assert.Equal("reservations_not_implemented", MinStockService.AvailabilityNotDefined);
        Assert.InRange(MinStockAuditEvents.Set, (short)1120, (short)1138);
        Assert.InRange(MinStockAuditEvents.Cleared, (short)1120, (short)1138);
        Assert.NotEqual(MinStockAuditEvents.Set, MinStockAuditEvents.Cleared);
        var used = typeof(InventoryAuditEvents).GetFields().Select(f => (short)f.GetValue(null)!).ToHashSet();
        Assert.DoesNotContain(MinStockAuditEvents.Set, used);
        Assert.DoesNotContain(MinStockAuditEvents.Cleared, used);
    }
}
