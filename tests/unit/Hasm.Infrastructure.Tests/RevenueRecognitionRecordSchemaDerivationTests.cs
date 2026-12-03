using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using RCG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialCancelGuard;
using RLL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReconciliationLateLinkGuard;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord;
using RRL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecordLine;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The revenue recognition / unbilled reconciliation record, the cancellation guard and the reconciliation late-link guard (Phase 3.13 S4d-6c, company migration 0053; designs docs/PHASE-3.13-S4D-6-DESIGN.md 3.4 and docs/PHASE-3.13-S4D-6-ZERO-VALUE-ADDENDUM.md, owner decisions
/// D-336, D-354, D-389): the opaque names are DERIVED from their logical tokens, the migration is additive (two tables, one unique index and four indexes, seven new functions, four row/statement triggers on the new tables, two DEFERRED constraint triggers, ONE new BEFORE INSERT
/// trigger on the document link table and ONE new BEFORE UPDATE trigger on the commercial document table; no drop, no replacement, no dynamic SQL, no SECURITY DEFINER, no trigger switching, no row written), and these two triggers are the ONLY objects attached to existing tables.
/// </summary>
public class RevenueRecognitionRecordSchemaDerivationTests
{
    private const int Version = 53;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.revenue-recognition-record.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static string Raw() => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql;
    private static string Sql() => Regex.Replace(Raw(), "--[^\n]*", "");
    private static bool Own(string key) => key is "RevenueRecognitionRecord" or "RevenueRecognitionRecordLine" || key.StartsWith("RevenueRecognitionRecord.", StringComparison.Ordinal) || key.StartsWith("RevenueRecognitionRecordLine.", StringComparison.Ordinal)
        || key.StartsWith("ReconciliationLateLinkGuard.", StringComparison.Ordinal) || key.StartsWith("CommercialCancelGuard.", StringComparison.Ordinal);

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Own(kv.Key)).ToList();
        Assert.Equal(72, entries.Count);
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Own(kv.Key)).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        foreach (var n in names) Assert.Contains(n, Sql());   // every name of the dictionary is used by the SQL
        var created = Regex.Matches(Sql(), @"CREATE (?:UNIQUE )?(?:TABLE|INDEX|FUNCTION|TRIGGER|CONSTRAINT TRIGGER) (\w+)").Select(m => m.Groups[1].Value);
        Assert.All(created, c => Assert.Contains(c, names));
        // the constraints the SQL names are in the dictionary too (inline CONSTRAINT names)
        Assert.All(Regex.Matches(Sql(), @"CONSTRAINT (k_[0-9a-f]{8})").Select(m => m.Groups[1].Value), c => Assert.Contains(c, names));
    }

    [Fact]
    public void The_migration_is_additive_two_tables_seven_functions_and_the_two_new_triggers_are_the_only_objects_on_existing_tables()
    {
        var sql = Sql();
        Assert.Equal(2, Regex.Matches(sql, @"CREATE TABLE ").Count);
        Assert.Equal(1, Regex.Matches(sql, @"CREATE UNIQUE INDEX ").Count);
        Assert.Equal(4, Regex.Matches(sql, @"CREATE INDEX ").Count);
        Assert.Equal(7, Regex.Matches(sql, @"CREATE FUNCTION ").Count);   // header guard, line guard, the check, two check-trigger functions, the late-link function, the cancellation function
        Assert.Equal(6, Regex.Matches(sql, @"CREATE TRIGGER ").Count);   // row and statement guard of each new table, the late-link trigger, the cancellation trigger
        Assert.Equal(2, Regex.Matches(sql, @"CREATE CONSTRAINT TRIGGER ").Count);   // the deferred check on each new table
        Assert.Equal(0, Regex.Matches(sql, @"ALTER TABLE ").Count);   // no existing table is altered
        Assert.Equal(2, Regex.Matches(sql, @"REVOKE ALL ON TABLE ").Count);
        Assert.Contains($"REVOKE ALL ON TABLE {RR.Table} FROM PUBLIC;", sql);
        Assert.Contains($"REVOKE ALL ON TABLE {RRL.Table} FROM PUBLIC;", sql);
        Assert.Equal(2, Regex.Matches(sql, @"DEFERRABLE INITIALLY DEFERRED").Count);
        var triggers = Regex.Matches(sql, @"CREATE (?:CONSTRAINT )?TRIGGER (\w+) (?:BEFORE|AFTER) (?:INSERT OR UPDATE OR DELETE|INSERT|UPDATE|TRUNCATE) ON (\w+)").Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();
        string[] order = [RR.TrRow, RR.TrTruncate, RRL.TrRow, RRL.TrTruncate, RR.TrCheck, RRL.TrCheck, RLL.TrGuard, RCG.TrGuard];
        Assert.Equal(
            [(RR.TrRow, RR.Table), (RR.TrTruncate, RR.Table), (RRL.TrRow, RRL.Table), (RRL.TrTruncate, RRL.Table), (RR.TrCheck, RR.Table), (RRL.TrCheck, RRL.Table), (RLL.TrGuard, CompanySchema.DocumentLink.Table), (RCG.TrGuard, CompanySchema.CommercialDocument.Table)],
            triggers.OrderBy(t => Array.IndexOf(order, t.Item1)).ToList());
        Assert.Equal(2, triggers.Count(t => t.Item2 != RR.Table && t.Item2 != RRL.Table));
        Assert.Contains($"CREATE TRIGGER {RLL.TrGuard} BEFORE INSERT ON {CompanySchema.DocumentLink.Table} FOR EACH ROW EXECUTE FUNCTION {RLL.FnGuard}()", sql);
        Assert.Contains($"CREATE TRIGGER {RCG.TrGuard} BEFORE UPDATE ON {CompanySchema.CommercialDocument.Table} FOR EACH ROW EXECUTE FUNCTION {RCG.FnGuard}()", sql);
        Assert.Contains($"BEFORE INSERT OR UPDATE OR DELETE ON {RR.Table} FOR EACH ROW EXECUTE FUNCTION {RR.FnGuard}()", sql);
        Assert.Contains($"BEFORE TRUNCATE ON {RR.Table} FOR EACH STATEMENT EXECUTE FUNCTION {RR.FnGuard}()", sql);
        Assert.Contains($"BEFORE INSERT OR UPDATE OR DELETE ON {RRL.Table} FOR EACH ROW EXECUTE FUNCTION {RRL.FnGuard}()", sql);
        Assert.Contains($"BEFORE TRUNCATE ON {RRL.Table} FOR EACH STATEMENT EXECUTE FUNCTION {RRL.FnGuard}()", sql);
        var bare = Regex.Replace(sql, @"BEFORE INSERT OR UPDATE OR DELETE ON|BEFORE TRUNCATE ON|BEFORE UPDATE ON", "");
        foreach (var forbidden in new[] { "DROP ", "DELETE ", "UPDATE ", "TRUNCATE", "GRANT ", "CREATE OR REPLACE", "SECURITY DEFINER", "EXECUTE format", "EXECUTE '", "set_config", "SEARCH_PATH", "DISABLE TRIGGER", "ENABLE TRIGGER", "ALTER ", "LOCK TABLE", "pg_advisory", "session_replication_role", "SET CONSTRAINTS", "LIKE ", "SERIALIZABLE", "REPEATABLE" })
            Assert.DoesNotContain(forbidden, bare.Replace("FOR NO KEY UPDATE", "").Replace("FOR UPDATE", "FOR_X"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, Regex.Matches(sql, @"INSERT INTO ").Count);   // nothing is seeded, no row is backfilled
        Assert.DoesNotMatch($@"ON {CompanySchema.JournalEntry.Table}\b", sql);          // and no trigger on any ledger or stock table
        Assert.DoesNotMatch($@"ON {CompanySchema.StockPosting.Table}\b", sql);
        Assert.DoesNotMatch($@"ON {CompanySchema.DocumentPhysicalEventLine.Table}\b", sql);
        Assert.DoesNotMatch($@"ON {CompanySchema.IssueLineRecord.Table}\b", sql);
        // the record tables have no path into the inventory tables: they appear only in reads (REFERENCES, FROM, JOIN), never in an INSERT or UPDATE of the SQL
        Assert.DoesNotContain(CompanySchema.StockPostingLine.Table + " SET", sql);
    }

    [Fact]
    public void The_locks_are_exactly_the_ones_the_design_names_and_each_is_taken_before_the_state_it_protects_is_read()
    {
        var sql = Sql();
        // the only FOR UPDATE: the document row, inside the header guard, BEFORE the maximum attempt is read
        Assert.Equal(1, Regex.Matches(sql, @"FOR UPDATE").Count);
        var lockAt = sql.IndexOf("FOR UPDATE", StringComparison.Ordinal);
        Assert.InRange(lockAt, 0, sql.IndexOf("SELECT max(", StringComparison.Ordinal) - 1);
        Assert.Contains($"FROM {CompanySchema.CommercialDocument.Table} d WHERE d.{CompanySchema.CommercialDocument.Id} = NEW.{RR.DocumentId} FOR UPDATE", sql);
        // the kind 2 line guard: the delivery line FOR NO KEY UPDATE BEFORE the recognition, the return links and the cumulative sums are read
        var line = sql[sql.IndexOf($"CREATE FUNCTION {RRL.FnGuard}", StringComparison.Ordinal)..sql.IndexOf($"CREATE TRIGGER {RRL.TrRow}", StringComparison.Ordinal)];
        var noKey = line.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal);
        Assert.True(noKey > 0);
        Assert.True(noKey < line.IndexOf("rout = 1", StringComparison.Ordinal));
        Assert.True(noKey < line.IndexOf("k3.", StringComparison.Ordinal));
        Assert.True(noKey < line.IndexOf("sum(l2.", StringComparison.Ordinal));
        Assert.Equal(1, Regex.Matches(line, @"FOR NO KEY UPDATE").Count);
        // the reconciliation late-link function: documents FOR SHARE in id order, THEN lines FOR NO KEY UPDATE in id order, before anything is read; other kinds return before any lock
        var fn = sql[sql.IndexOf($"CREATE FUNCTION {RLL.FnGuard}", StringComparison.Ordinal)..sql.IndexOf($"CREATE TRIGGER {RLL.TrGuard}", StringComparison.Ordinal)];
        Assert.True(fn.IndexOf($"IF NEW.{CompanySchema.DocumentLink.Kind} <> 2 THEN RETURN NEW; END IF;", StringComparison.Ordinal) < fn.IndexOf("FOR SHARE", StringComparison.Ordinal));
        Assert.True(fn.IndexOf("FOR SHARE", StringComparison.Ordinal) < fn.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal));
        Assert.True(fn.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal) < fn.IndexOf("EXISTS", StringComparison.Ordinal));
        Assert.Contains($"ORDER BY d.{CompanySchema.CommercialDocument.Id} FOR SHARE", fn);
        Assert.Contains($"ORDER BY l.{CompanySchema.CommercialDocumentLine.Id} FOR NO KEY UPDATE", fn);
        Assert.Equal(2, Regex.Matches(fn, @"RAISE EXCEPTION").Count);
        // the cancellation function takes NO lock (the trigger runs on the row UPDATE already holds) and the exact shape of 0044: only an APPROVED document, READ COMMITTED only when the status leaves approved
        var cancel = sql[sql.IndexOf($"CREATE FUNCTION {RCG.FnGuard}", StringComparison.Ordinal)..sql.IndexOf($"CREATE TRIGGER {RCG.TrGuard}", StringComparison.Ordinal)];
        Assert.DoesNotContain("FOR SHARE", cancel);
        Assert.DoesNotContain("FOR UPDATE", cancel);
        Assert.Contains($"IF OLD.{CompanySchema.CommercialDocument.Status} = 3 AND (NEW.{CompanySchema.CommercialDocument.Status} <> 3", cancel);
        Assert.Contains($"IF NEW.{CompanySchema.CommercialDocument.Status} <> 3 AND current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION", cancel);
        foreach (var key in new[] { ":accounting:revenue", ":accounting:reconciliation", ":accounting:cogs" }) Assert.Contains(key, cancel);   // the three keys, by equality (no LIKE, asserted above)
    }

    [Fact]
    public void The_guards_name_every_structural_rule_of_the_design_and_the_addendum()
    {
        var sql = Sql();
        foreach (var message in new[] {
                     "revenue recognition records are append-only", "a revenue recognition record carries the id of the transaction that writes it", "a revenue recognition record is written at READ COMMITTED only",
                     "a revenue recognition record names an existing document", "a revenue recognition record belongs to an approved document", "the mode of a revenue recognition record is the mode of its document",
                     "a revenue recognition (kind 1) belongs to a delivery or to a direct-mode invoice", "an unbilled reconciliation (kind 2) belongs to a separate-mode invoice",
                     "the attempts of a revenue recognition record are contiguous from 1", "a new attempt of a revenue recognition record exists only when the previous attempt is a journaled record whose journal is cancelled",
                     "the journal of a revenue recognition record carries its event key", "the journal of a new revenue recognition record is neither cancelled nor reversed", "a zero-value revenue recognition record has no journal under its event key",
                     "revenue recognition record lines are append-only", "a revenue recognition record line carries the id of the transaction that writes it", "a revenue recognition record line is written only in the transaction that wrote its record",
                     "a line of a zero-value revenue recognition record has amount 0", "a revenue recognition record line names a line of the document of its record", "a revenue recognition line carries the whole quantity of its document line",
                     "a stock line of a revenue recognition record names its outbound event line", "the event line of a revenue recognition line is an outbound event line of the same document and the same document line with the same quantity",
                     "a non-stock line of a revenue recognition record names no event line", "a document line or event line has at most one live revenue recognition line",
                     "the link of a reconciliation line is an Invoices link into the invoice line of the document of its record with the recorded quantity", "a reconciliation line reconciles the delivery line its link leaves",
                     "the recognition a reconciliation line reconciles has a posted journal", "the recognition a reconciliation line reconciles is not being reversed", "a delivery line with a return link is not reconciled",
                     "the reconciled quantity of a delivery line never exceeds its recognised quantity", "the reconciled amount of a delivery line never exceeds its recognised net",
                     "a reconciliation line is final exactly when the reconciled quantity equals the recognised quantity", "a final reconciliation line brings the reconciled amount to exactly the recognised net",
                     "a revenue recognition record has lines", "the journal of a revenue recognition record is balanced", "the recorded amounts of a revenue recognition record equal the debit total of its journal", "every amount of a zero-value revenue recognition record is zero",
                     "an invoice link is never added to an invoice whose unbilled reconciliation is already posted", "an invoice link is never added after the unbilled reconciliation of the invoice is recorded",
                     "an approved document that has an accounting effect cannot leave the approved status or change a material field" })
            Assert.Contains($"RAISE EXCEPTION '{message}", sql);
        Assert.Contains("h.xmin::text = (txid_current() & 4294967295)::text", sql);   // the 0022 / 0049 / 0051 / 0052 same-transaction precedent
        Assert.Contains($"{RR.TxId} bigint NOT NULL DEFAULT txid_current()", sql);
        Assert.Contains($"{RRL.TxId} bigint NOT NULL DEFAULT txid_current()", sql);
        Assert.Contains($"PRIMARY KEY ({RR.DocumentId}, {RR.EventKind}, {RR.Attempt})", sql);   // UNIQUE per (document, event kind, attempt)
        Assert.Contains($"CONSTRAINT {RR.UqJournal} UNIQUE ({RR.JournalEntryId})", sql);
        Assert.Contains($"{RR.EventKey} = 'commdoc:' || {RR.DocumentId}::text || ':accounting:revenue'", sql);
        Assert.Contains($"{RR.EventKey} = 'commdoc:' || {RR.DocumentId}::text || ':accounting:reconciliation'", sql);
        Assert.Contains($"IF NEW.{RR.Attempt} IS DISTINCT FROM COALESCE(maxn, 0) + 1", sql);
        // the addendum CHECK of the explicit outcome (with the NULL-safe zero reason: a bare IN over a NULL reason would PASS a CHECK)
        Assert.Contains($"({RR.Outcome} = 1 AND {RR.JournalEntryId} IS NOT NULL AND {RR.ZeroReason} IS NULL)", sql);
        Assert.Contains($"{RR.ZeroReason} IS NOT NULL AND {RR.ZeroReason} IN (1, 2, 3)", sql);
        Assert.Contains($"(({RR.EventKind} = 2) = ({RR.ZeroReason} = 2))", sql);
        // the amounts of a line may be 0 (D-375(d), addendum 4.3), the quantity may not; kind 2 amount >= 0
        Assert.Contains($"{RRL.Quantity} > 0", sql);
        Assert.Contains($"{RRL.Amount} >= 0", sql);
        Assert.Contains($"{RRL.Amount} = {RRL.Gross} - {RRL.Discount}", sql);
        Assert.Contains($"{RRL.Discount} <= {RRL.Gross}", sql);
        // the recognition is live for a reconciliation: journal POSTED (4) for outcome 1, no journal that is not cancelled reverses it; only a CANCELLED previous journal allows a new attempt
        Assert.Contains("IF rstatus IS DISTINCT FROM 4 THEN", sql);
        Assert.Contains("IF pout IS DISTINCT FROM 1 OR pstatus IS DISTINCT FROM 6 THEN", sql);
        Assert.Equal(1, Raw().Split("-- Migration 0053:").Length - 1);
    }

    [Fact]
    public void The_runtime_catalog_grants_select_and_insert_only_on_the_two_new_tables()
    {
        foreach (var table in new[] { RR.Table, RRL.Table })
        {
            var grant = Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == table);
            Assert.Equal(["SELECT", "INSERT"], grant.Privileges);
        }
        Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == CompanySchema.DocumentLink.Table);   // unchanged
        Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == CompanySchema.CommercialDocument.Table);   // unchanged
    }
}
