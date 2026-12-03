using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingVersion;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The commercial issue counter account KC and its K-class guard (Phase 3.13 S4d3-5c, company migration 0050; plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md, owner decisions D-336 and D-354): the opaque names are DERIVED from
/// their logical tokens, the migration is additive (one nullable column, one foreign key, one new function, one DEFERRED constraint trigger; no drop, no grant, no replacement, no dynamic SQL, no SECURITY DEFINER, no row written),
/// and the guard names every account of the version row that KC must differ from.
/// </summary>
public class CommercialIssueCounterSchemaDerivationTests
{
    private const int Version = 50;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.commercial-issue-counter.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static string Raw() => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql;
    private static string Sql() => Regex.Replace(Raw(), "--[^\n]*", "");

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => kv.Key.StartsWith("CommercialIssueCounter.", StringComparison.Ordinal)).ToList();
        Assert.Equal(6, entries.Count);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !kv.Key.StartsWith("CommercialIssueCounter.", StringComparison.Ordinal)).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
    }

    [Fact]
    public void The_migration_is_additive_one_column_one_foreign_key_one_function_one_deferred_trigger_and_nothing_else()
    {
        var sql = Sql();
        var t = CompanySchema.InventoryAccountingVersion.Table;
        Assert.Equal(2, Regex.Matches(sql, @"ALTER TABLE ").Count);   // exactly two ALTER TABLE statements: the column and its foreign key
        Assert.Contains($"ALTER TABLE {t} ADD COLUMN {CompanySchema.CommercialIssueCounter.AccountId} uuid NULL;", sql);
        Assert.Contains($"ADD CONSTRAINT {CompanySchema.CommercialIssueCounter.FkAccount} FOREIGN KEY ({CompanySchema.CommercialIssueCounter.AccountId}) REFERENCES {CompanySchema.Account.Table} ({CompanySchema.Account.Id});", sql);
        Assert.Equal(2, Regex.Matches(sql, @"CREATE FUNCTION ").Count);
        Assert.Equal(2, Regex.Matches(sql, @"CREATE CONSTRAINT TRIGGER ").Count);   // the version row and the group child row
        Assert.Equal(0, Regex.Matches(sql, @"CREATE TRIGGER ").Count);
        Assert.Equal(0, Regex.Matches(sql, @"CREATE TABLE ").Count);
        Assert.Contains("DEFERRABLE INITIALLY DEFERRED", sql);
        Assert.Contains($"WHEN (NEW.{CompanySchema.CommercialIssueCounter.AccountId} IS NOT NULL)", sql);
        foreach (var forbidden in new[] { "DROP ", "DELETE ", "UPDATE ", "TRUNCATE", "GRANT ", "REVOKE ", "CREATE OR REPLACE", "SECURITY DEFINER", "EXECUTE format", "EXECUTE '", "set_config", "SEARCH_PATH", "DISABLE TRIGGER", "ENABLE TRIGGER", "ALTER FUNCTION", "ALTER TRIGGER" })
            Assert.DoesNotContain(forbidden, sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, Regex.Matches(sql, @"INSERT INTO ").Count);   // nothing is seeded, no row is backfilled
        Assert.Contains("FOR SHARE", sql);                           // the only lock: the referenced account row
        Assert.DoesNotContain("FOR UPDATE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("LOCK TABLE", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_guard_names_every_refusal_code_and_every_account_of_the_version_row_it_must_differ_from()
    {
        var sql = Sql();
        foreach (var code in new[] { "kc_account_not_postable", "kc_account_not_asset", "kc_account_currency_not_base", "kc_equals_issue_counter", "kc_equals_receipt_counter", "kc_equals_configured_account", "kc_equals_inventory_account" })
            Assert.Contains($"RAISE EXCEPTION '{code}'", sql);
        foreach (var column in new[] { V.IssueCounterAccountId, V.ReceiptCounterAccountId, V.DefaultAccountId, V.AdjustmentCounterAccountId, V.ObligationAccountId, V.VarianceAccountId })
            Assert.Contains($"= NEW.{column}", sql);
        // the group child rows of the version: judged at commit through the version id and the group account
        Assert.Contains($"FROM {CompanySchema.InventoryAccountingGroup.Table} g WHERE g.{CompanySchema.InventoryAccountingGroup.VersionId} = NEW.{V.Id} AND g.{CompanySchema.InventoryAccountingGroup.AccountId} = NEW.{CompanySchema.CommercialIssueCounter.AccountId}", sql);
        // KC must be an asset-class (1) account
        Assert.Contains("acct.cls <> 1", sql);
    }

    [Fact]
    public void The_column_dictionary_of_the_version_row_is_pinned_so_a_new_account_column_cannot_escape_the_guard_unnoticed()
    {
        // every uuid account column of the version row known to the dictionary, plus KC: a later migration that adds another account column must extend the guard AND this list
        var known = typeof(CompanySchema.InventoryAccountingVersion).GetFields().Where(f => f.Name.EndsWith("AccountId", StringComparison.Ordinal)).Select(f => f.Name).Order().ToArray();
        Assert.Equal(["AdjustmentCounterAccountId", "DefaultAccountId", "IssueCounterAccountId", "ObligationAccountId", "ReceiptCounterAccountId", "VarianceAccountId"], known);
        Assert.Equal(1, Raw().Split("-- Migration 0050:").Length - 1);
    }
}
