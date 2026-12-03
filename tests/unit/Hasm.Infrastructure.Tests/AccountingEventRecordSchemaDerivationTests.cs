using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using AERL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecordLine;
using LL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LateLinkGuard;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The accounting event record and the late-link guard (Phase 3.13 S4d3-5g, company migration 0052; plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md, owner decisions D-336, D-354, D-371): the opaque names are DERIVED from their logical tokens, the
/// migration is additive (two tables, one unique index and two indexes, six new functions, four row/statement triggers on the new tables, two DEFERRED constraint triggers, ONE new BEFORE INSERT trigger on the document link table; no drop, no
/// replacement, no dynamic SQL, no SECURITY DEFINER, no trigger switching, no row written), and the late-link trigger is the ONLY object attached to an existing table.
/// </summary>
public class AccountingEventRecordSchemaDerivationTests
{
    private const int Version = 52;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.accounting-event-record.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static string Raw() => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql;
    private static string Sql() => Regex.Replace(Raw(), "--[^\n]*", "");
    private static bool Own(string key) => key is "AccountingEventRecord" or "AccountingEventRecordLine" || key.StartsWith("AccountingEventRecord.", StringComparison.Ordinal) || key.StartsWith("AccountingEventRecordLine.", StringComparison.Ordinal) || key.StartsWith("LateLinkGuard.", StringComparison.Ordinal);

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Own(kv.Key)).ToList();
        Assert.Equal(53, entries.Count);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Own(kv.Key)).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        foreach (var n in names) Assert.Contains(n, Sql());   // every name of the dictionary is used by the SQL
        // and every opaque name the SQL CREATES is in the dictionary
        var created = Regex.Matches(Sql(), @"CREATE (?:UNIQUE )?(?:TABLE|INDEX|FUNCTION|TRIGGER|CONSTRAINT TRIGGER) (\w+)").Select(m => m.Groups[1].Value);
        Assert.All(created, c => Assert.Contains(c, names));
    }

    [Fact]
    public void The_migration_is_additive_two_tables_six_functions_and_the_late_link_trigger_is_the_only_object_on_an_existing_table()
    {
        var sql = Sql();
        Assert.Equal(2, Regex.Matches(sql, @"CREATE TABLE ").Count);
        Assert.Equal(1, Regex.Matches(sql, @"CREATE UNIQUE INDEX ").Count);
        Assert.Equal(2, Regex.Matches(sql, @"CREATE INDEX ").Count);
        Assert.Equal(6, Regex.Matches(sql, @"CREATE FUNCTION ").Count);   // header guard, line guard, the check, two check-trigger functions, the late-link function
        Assert.Equal(5, Regex.Matches(sql, @"CREATE TRIGGER ").Count);   // row and statement guard of each new table, and the late-link trigger
        Assert.Equal(2, Regex.Matches(sql, @"CREATE CONSTRAINT TRIGGER ").Count);   // the deferred check on each new table
        Assert.Equal(0, Regex.Matches(sql, @"ALTER TABLE ").Count);   // no existing table is altered
        Assert.Equal(2, Regex.Matches(sql, @"REVOKE ALL ON TABLE ").Count);
        Assert.Contains($"REVOKE ALL ON TABLE {AER.Table} FROM PUBLIC;", sql);
        Assert.Contains($"REVOKE ALL ON TABLE {AERL.Table} FROM PUBLIC;", sql);
        Assert.Equal(2, Regex.Matches(sql, @"DEFERRABLE INITIALLY DEFERRED").Count);
        // every trigger and where it is attached: the ONLY trigger on an existing (legacy) table is the late-link trigger on the document link table
        var triggers = Regex.Matches(sql, @"CREATE (?:CONSTRAINT )?TRIGGER (\w+) (?:BEFORE|AFTER) (?:INSERT OR UPDATE OR DELETE|INSERT|TRUNCATE) ON (\w+)").Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();
        Assert.Equal(
            [(AER.TrRow, AER.Table), (AER.TrTruncate, AER.Table), (AERL.TrRow, AERL.Table), (AERL.TrTruncate, AERL.Table), (AER.TrCheck, AER.Table), (AERL.TrCheck, AERL.Table), (LL.TrGuard, CompanySchema.DocumentLink.Table)],
            triggers.OrderBy(t => Array.IndexOf<string>([AER.TrRow, AER.TrTruncate, AERL.TrRow, AERL.TrTruncate, AER.TrCheck, AERL.TrCheck, LL.TrGuard], t.Item1)).ToList());
        Assert.Single(triggers, t => t.Item2 != AER.Table && t.Item2 != AERL.Table);
        Assert.Contains($"CREATE TRIGGER {LL.TrGuard} BEFORE INSERT ON {CompanySchema.DocumentLink.Table} FOR EACH ROW EXECUTE FUNCTION {LL.FnGuard}()", sql);
        Assert.Contains($"BEFORE INSERT OR UPDATE OR DELETE ON {AER.Table} FOR EACH ROW EXECUTE FUNCTION {AER.FnGuard}()", sql);
        Assert.Contains($"BEFORE TRUNCATE ON {AER.Table} FOR EACH STATEMENT EXECUTE FUNCTION {AER.FnGuard}()", sql);
        Assert.Contains($"BEFORE INSERT OR UPDATE OR DELETE ON {AERL.Table} FOR EACH ROW EXECUTE FUNCTION {AERL.FnGuard}()", sql);
        Assert.Contains($"BEFORE TRUNCATE ON {AERL.Table} FOR EACH STATEMENT EXECUTE FUNCTION {AERL.FnGuard}()", sql);
        var bare = Regex.Replace(sql, @"BEFORE INSERT OR UPDATE OR DELETE ON|BEFORE TRUNCATE ON", "");
        foreach (var forbidden in new[] { "DROP ", "DELETE ", "UPDATE ", "TRUNCATE", "GRANT ", "CREATE OR REPLACE", "SECURITY DEFINER", "EXECUTE format", "EXECUTE '", "set_config", "SEARCH_PATH", "DISABLE TRIGGER", "ENABLE TRIGGER", "ALTER ", "LOCK TABLE", "pg_advisory", "session_replication_role", "SET CONSTRAINTS" })
            Assert.DoesNotContain(forbidden, bare.Replace("FOR NO KEY UPDATE", "").Replace("FOR UPDATE", "FOR_X"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, Regex.Matches(sql, @"INSERT INTO ").Count);   // nothing is seeded, no row is backfilled
        Assert.DoesNotMatch($@"ON {CompanySchema.JournalEntry.Table}\b", sql);          // and no trigger on any ledger table
        Assert.DoesNotMatch($@"ON {CompanySchema.StockPosting.Table}\b", sql);
        Assert.DoesNotMatch($@"ON {CompanySchema.DocumentPhysicalEventLine.Table}\b", sql);
        Assert.DoesNotMatch($@"ON {CompanySchema.IssueLineRecord.Table}\b", sql);
    }

    [Fact]
    public void The_locks_are_exactly_the_ones_the_plan_names_and_the_attempt_guard_takes_its_lock_before_reading_the_maximum_attempt()
    {
        var sql = Sql();
        // the only FOR UPDATE: the document row, inside the header guard, BEFORE the maximum attempt is read
        Assert.Equal(1, Regex.Matches(sql, @"FOR UPDATE").Count);
        var lockAt = sql.IndexOf("FOR UPDATE", StringComparison.Ordinal);
        var maxAt = sql.IndexOf("SELECT max(", StringComparison.Ordinal);
        Assert.InRange(lockAt, 0, maxAt - 1);
        Assert.Contains($"FROM {CompanySchema.CommercialDocument.Table} d WHERE d.{CompanySchema.CommercialDocument.Id} = NEW.{AER.DocumentId} FOR UPDATE", sql);
        // the late-link function: documents FOR SHARE in id order, THEN lines FOR NO KEY UPDATE in id order, before anything is read; kinds other than 2 return before any lock
        var fn = sql[sql.IndexOf($"CREATE FUNCTION {LL.FnGuard}", StringComparison.Ordinal)..];
        Assert.True(fn.IndexOf($"IF NEW.{CompanySchema.DocumentLink.Kind} <> 2 THEN RETURN NEW; END IF;", StringComparison.Ordinal) < fn.IndexOf("FOR SHARE", StringComparison.Ordinal));
        Assert.True(fn.IndexOf("FOR SHARE", StringComparison.Ordinal) < fn.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal));
        Assert.True(fn.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal) < fn.IndexOf($"FROM {AER.Table} r", StringComparison.Ordinal));
        Assert.Contains($"ORDER BY d.{CompanySchema.CommercialDocument.Id} FOR SHARE", fn);
        Assert.Contains($"ORDER BY l.{CompanySchema.CommercialDocumentLine.Id} FOR NO KEY UPDATE", fn);
        Assert.Equal(1, Regex.Matches(sql, @"FOR SHARE").Count);
        Assert.Equal(1, Regex.Matches(sql, @"FOR NO KEY UPDATE").Count);
        Assert.Equal(2, Regex.Matches(fn, @"RAISE EXCEPTION").Count);   // clause 1 and clause 2 only (the isolation rule is the 0039 trigger's)
    }

    [Fact]
    public void The_guards_name_every_structural_rule_the_plan_lists()
    {
        var sql = Sql();
        foreach (var message in new[] {
                     "accounting event records are append-only", "an accounting event record carries the id of the transaction that writes it", "an accounting event record is written at READ COMMITTED only",
                     "an accounting event record names an existing document", "the attempts of an accounting event are contiguous from 1",
                     "a new attempt of an accounting event exists only when the journal of the previous attempt is cancelled", "the journal of an accounting event record carries its event key",
                     "the journal of a new accounting event record is neither cancelled nor reversed", "every issued line of the document of an accounting event record has its issue line record",
                     "accounting event record lines are append-only", "an accounting event record line carries the id of the transaction that writes it", "an accounting event record line is written only in the transaction that wrote its record",
                     "an accounting event record line names an issued (outbound) event line", "the issued line of an accounting event record line without a link belongs to the document of its record",
                     "the link of an accounting event record line joins the issued line to the document of its record", "an accounting event record has attribution lines", "the journal of an accounting event record is balanced",
                     "the attribution amounts of an accounting event record equal the debit total of its journal",
                     "an invoice link is never added after the cost of goods sold reclassification of the invoice is recorded", "an invoice link is never added to a separate-mode invoice whose revenue is already posted" })
            Assert.Contains($"RAISE EXCEPTION '{message}", sql);
        Assert.Contains("h.xmin::text = (txid_current() & 4294967295)::text", sql);   // the 0022 / 0049 / 0051 same-transaction precedent
        Assert.Contains($"{AER.TxId} bigint NOT NULL DEFAULT txid_current()", sql);
        Assert.Contains($"{AERL.TxId} bigint NOT NULL DEFAULT txid_current()", sql);
        Assert.Contains($"PRIMARY KEY ({AER.DocumentId}, {AER.EventKind}, {AER.Attempt})", sql);   // UNIQUE per (document, event kind, attempt)
        Assert.Contains($"CONSTRAINT {AER.UqJournal} UNIQUE ({AER.JournalEntryId})", sql);
        Assert.Contains($"{AER.EventKey} = 'commdoc:' || {AER.DocumentId}::text || ':accounting:cogs'", sql);
        Assert.Contains($"IF NEW.{AER.Attempt} IS DISTINCT FROM COALESCE(maxn, 0) + 1", sql);
        Assert.Contains("IF pstatus IS DISTINCT FROM 6 THEN", sql);                       // only a CANCELLED previous journal allows a new attempt (a Reversed one allows none)
        Assert.Equal(1, Raw().Split("-- Migration 0052:").Length - 1);
        // the late-link clauses: kind 2 only; a live record (journal not cancelled); a revenue journal that is not cancelled together with the separate mode
        Assert.Contains($"IF NEW.{CompanySchema.DocumentLink.Kind} <> 2 THEN RETURN NEW; END IF;", sql);
        Assert.Contains("':accounting:revenue' AND j.", sql);
        Assert.Contains("IF tmode = 2 AND EXISTS", sql);
    }

    [Fact]
    public void The_runtime_catalog_grants_select_and_insert_only_on_the_two_new_tables()
    {
        foreach (var table in new[] { AER.Table, AERL.Table })
        {
            var grant = Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == table);
            Assert.Equal(["SELECT", "INSERT"], grant.Privileges);
        }
        Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == CompanySchema.DocumentLink.Table);   // unchanged
    }
}
