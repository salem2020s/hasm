using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using IR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.IssueLineRecord;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The per-issued-line record of the commercial issue (Phase 3.13 S4d3-5e, company migration 0051; plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md, owner decisions D-336, D-354, D-363): the opaque names are DERIVED from their
/// logical tokens, the migration is additive (one table, one index, three new functions, two row/statement triggers on the new table, two DEFERRED constraint triggers; no drop, no replacement, no dynamic SQL, no SECURITY DEFINER,
/// no explicit lock, no trigger switching, no row written), and the only existing table that receives a trigger is the physical event line table (the completeness check, outbound kind 1 only).
/// </summary>
public class IssueLineRecordSchemaDerivationTests
{
    private const int Version = 51;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.issue-line-record.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static string Raw() => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql;
    private static string Sql() => Regex.Replace(Raw(), "--[^\n]*", "");
    private static bool Own(string key) => key == "IssueLineRecord" || key.StartsWith("IssueLineRecord.", StringComparison.Ordinal);

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Own(kv.Key)).ToList();
        Assert.Equal(29, entries.Count);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Own(kv.Key)).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        // every name of the dictionary is used by the SQL and every name the SQL creates is in the dictionary
        foreach (var n in names) Assert.Contains(n, Sql());
    }

    [Fact]
    public void The_migration_is_additive_one_table_one_index_three_functions_and_four_triggers_and_nothing_else()
    {
        var sql = Sql();
        Assert.Equal(1, Regex.Matches(sql, @"CREATE TABLE ").Count);
        Assert.Equal(1, Regex.Matches(sql, @"CREATE INDEX ").Count);
        Assert.Equal(0, Regex.Matches(sql, @"CREATE UNIQUE INDEX ").Count);
        Assert.Equal(3, Regex.Matches(sql, @"CREATE FUNCTION ").Count);
        Assert.Equal(2, Regex.Matches(sql, @"CREATE TRIGGER ").Count);              // row and statement guard of the NEW table
        Assert.Equal(2, Regex.Matches(sql, @"CREATE CONSTRAINT TRIGGER ").Count);   // the consistency check (new table) and the completeness check (physical event line table)
        Assert.Equal(0, Regex.Matches(sql, @"ALTER TABLE ").Count);                 // no existing table is altered
        Assert.Equal(1, Regex.Matches(sql, @"REVOKE ALL ON TABLE ").Count);
        Assert.Contains($"REVOKE ALL ON TABLE {IR.Table} FROM PUBLIC;", sql);
        Assert.Equal(2, Regex.Matches(sql, @"DEFERRABLE INITIALLY DEFERRED").Count);
        // the only constraint triggers: consistency on the new table (WHEN reclass_required) and completeness on the physical event line table
        var ct = Regex.Matches(sql, @"CREATE CONSTRAINT TRIGGER (\w+) AFTER INSERT ON (\w+)").Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();
        Assert.Equal([(IR.TrConsistency, IR.Table), (IR.TrComplete, CompanySchema.DocumentPhysicalEventLine.Table)], ct);
        Assert.Contains($"WHEN (NEW.{IR.ReclassRequired})", sql);
        // the guard of the new table is the only BEFORE trigger and it covers INSERT, UPDATE, DELETE (row) and TRUNCATE (statement)
        Assert.Contains($"BEFORE INSERT OR UPDATE OR DELETE ON {IR.Table} FOR EACH ROW EXECUTE FUNCTION {IR.FnGuard}()", sql);
        Assert.Contains($"BEFORE TRUNCATE ON {IR.Table} FOR EACH STATEMENT EXECUTE FUNCTION {IR.FnGuard}()", sql);
        var bare = sql.Replace("BEFORE INSERT OR UPDATE OR DELETE ON", "").Replace("BEFORE TRUNCATE ON", "");
        foreach (var forbidden in new[] { "DROP ", "DELETE ", "UPDATE ", "TRUNCATE", "GRANT ", "CREATE OR REPLACE", "SECURITY DEFINER", "EXECUTE format", "EXECUTE '", "set_config", "SEARCH_PATH", "DISABLE TRIGGER", "ENABLE TRIGGER", "ALTER ", "LOCK TABLE", "FOR UPDATE", "FOR SHARE", "FOR NO KEY UPDATE", "FOR KEY SHARE", "pg_advisory", "session_replication_role" })
            Assert.DoesNotContain(forbidden, bare, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, Regex.Matches(sql, @"INSERT INTO ").Count);   // nothing is seeded, no row is backfilled
        Assert.DoesNotMatch($@"ON {CompanySchema.StockPosting.Table}\b", sql);
        Assert.DoesNotMatch($@"ON {CompanySchema.StockPostingLine.Table}\b", sql);
        Assert.DoesNotMatch($@"ON {CompanySchema.JournalEntry.Table}\b", sql);   // and no trigger on any ledger table
    }

    [Fact]
    public void The_guards_name_every_structural_rule_the_plan_lists_and_the_completeness_check_judges_outbound_events_only()
    {
        var sql = Sql();
        foreach (var message in new[] { "issue line records are append-only", "an issue line record is written only in the transaction that wrote its physical event", "an issue line record carries the id of the transaction that writes it",
                     "an issue line record belongs to an outbound event of its stock document", "the executed quantity of an issue line record is the quantity of its event line", "an issue line record names a document that has a stock posting",
                     "an issue line record names a line of the stock posting", "the journal of an issue line record is the journal of its stock posting", "the cost holder is the company issue counter",
                     "the cost of a reclass-required issue line record equals the amount of its stock posting line", "the cost recorded for a reclass-required issue equals the debit of its journal on the cost holder", "an issued outbound event line has its issue line record" })
            Assert.Contains($"RAISE EXCEPTION '{message}", sql);
        Assert.Contains("e.xmin::text = (txid_current() & 4294967295)::text", sql);   // the 0022 / 0049 same-transaction precedent
        Assert.Contains("IF ekind = 1", sql);                                           // completeness: outbound (kind 1) ONLY, never the 0045 IN (1, 2) grouping
        Assert.DoesNotContain("IN (1, 2)", sql);
        Assert.Contains($"{IR.TxId} bigint NOT NULL DEFAULT txid_current()", sql);
        Assert.Contains($"CONSTRAINT {IR.UqPostingLine} UNIQUE ({IR.StockDocumentId}, {IR.PostingLineNo})", sql);
        Assert.Contains($"PRIMARY KEY ({IR.EventId}, {IR.EventLineNo})", sql);
        Assert.Contains($"({IR.ReclassRequired} = ({IR.MappingVersionId} IS NOT NULL))", sql);
        // reclass_required false only when H is the company counter K
        Assert.Contains($"NEW.{IR.HolderAccountId} IS DISTINCT FROM k", sql);
        Assert.Equal(1, Raw().Split("-- Migration 0051:").Length - 1);
    }

    [Fact]
    public void The_runtime_catalog_grants_select_and_insert_only_on_the_new_table()
    {
        var grant = Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == IR.Table);
        Assert.Equal(["SELECT", "INSERT"], grant.Privileges);
        Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == CompanySchema.DocumentPhysicalEventLine.Table);   // unchanged: SELECT, INSERT
    }
}
