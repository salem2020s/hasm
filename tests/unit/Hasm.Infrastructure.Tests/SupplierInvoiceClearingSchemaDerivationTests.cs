using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;

namespace Hasm.Infrastructure.Tests;

public class SupplierInvoiceClearingSchemaDerivationTests
{
    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.supplier-invoice-clearing.v1:" + token)))[..8].ToLowerInvariant();
    }

    private const int Version = 76;   // allocated by merge order (D-659): a renumbering changes this, the generator constant and the file name
    private static string CandidateSql() => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql;
    private static string Sql() => Regex.Replace(CandidateSql(), "--[^\n]*", "");
    private static bool Own(string key) => key == "SupplierInvoiceClearing" || key.StartsWith("SupplierInvoiceClearing.", StringComparison.Ordinal);

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Own(kv.Key)).ToList();
        Assert.Equal(45, entries.Count);   // 1 table + 15 columns + 7 constraints + 2 indexes + 12 functions + 8 triggers
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
        var names = entries.Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Own(kv.Key)).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        foreach (var n in names) Assert.Contains(n, Sql());
        var created = Regex.Matches(Sql(), @"CREATE (?:UNIQUE )?(?:TABLE|INDEX|FUNCTION|TRIGGER|CONSTRAINT TRIGGER) (\w+)").Select(m => m.Groups[1].Value);
        Assert.All(created, c => Assert.Contains(c, names));
        Assert.All(Regex.Matches(Sql(), @"CONSTRAINT (k_[0-9a-f]{8})").Select(m => m.Groups[1].Value), c => Assert.Contains(c, names));
    }

    [Fact]
    public void The_migration_is_additive_and_creates_exactly_one_table_twelve_functions_and_eight_triggers()
    {
        var sql = Sql();
        Assert.Equal(1, Regex.Matches(sql, @"CREATE TABLE ").Count);
        Assert.Equal(2, Regex.Matches(sql, @"CREATE INDEX ").Count);
        Assert.Equal(12, Regex.Matches(sql, @"CREATE FUNCTION ").Count);
        Assert.Equal(5, Regex.Matches(sql, @"CREATE TRIGGER ").Count);
        Assert.Equal(3, Regex.Matches(sql, @"CREATE CONSTRAINT TRIGGER ").Count);
        Assert.Equal(3, Regex.Matches(sql, @"DEFERRABLE INITIALLY DEFERRED").Count);
        Assert.Equal(1, Regex.Matches(sql, @"^DO \$\$", RegexOptions.Multiline).Count);
        // triggers on EXISTING tables: the document (deferred), the link (deferred kind 2, immediate kind 3), the journal entry (immediate)
        Assert.Contains($"CREATE CONSTRAINT TRIGGER {SIC.TrDeferredDocument} AFTER INSERT OR UPDATE ON {CompanySchema.CommercialDocument.Table}", sql);
        Assert.Contains($"CREATE CONSTRAINT TRIGGER {SIC.TrDeferredLink} AFTER INSERT ON {CompanySchema.DocumentLink.Table}", sql);
        Assert.Contains($"CREATE TRIGGER {SIC.TrReturnLink} AFTER INSERT ON {CompanySchema.DocumentLink.Table}", sql);
        Assert.Contains($"CREATE TRIGGER {SIC.TrJournal} AFTER INSERT OR UPDATE ON {CompanySchema.JournalEntry.Table}", sql);
        Assert.Contains($"CREATE TRIGGER {SIC.TrGuard} BEFORE INSERT ON {SIC.Table}", sql);
        Assert.Contains($"CREATE TRIGGER {SIC.TrNoChange} BEFORE UPDATE OR DELETE ON {SIC.Table}", sql);
        Assert.Contains($"CREATE TRIGGER {SIC.TrNoTruncate} BEFORE TRUNCATE ON {SIC.Table} FOR EACH STATEMENT", sql);
        var bare = Regex.Replace(sql, @"BEFORE INSERT OR UPDATE OR DELETE ON|BEFORE UPDATE OR DELETE ON|BEFORE TRUNCATE ON|AFTER INSERT OR UPDATE ON", "").Replace("FOR NO KEY UPDATE", "").Replace("FOR UPDATE", "FOR_X");
        foreach (var forbidden in new[] { "DROP ", "DELETE ", "GRANT ", "REVOKE ", "CREATE OR REPLACE", "SECURITY DEFINER", "EXECUTE format", "EXECUTE '", "set_config", "SEARCH_PATH", "DISABLE TRIGGER", "ENABLE TRIGGER", "ALTER ", "INSERT INTO ", "TRUNCATE " })
            Assert.DoesNotContain(forbidden, bare, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" UPDATE ", bare.Replace("FOR_X", ""), StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"LOCK TABLE {CompanySchema.CommercialDocument.Table} IN SHARE ROW EXCLUSIVE MODE", sql);   // the only statement on an existing table that is not a trigger: the R6-3 gate takes the lock BEFORE it checks
        Assert.True(sql.IndexOf("LOCK TABLE", StringComparison.Ordinal) < sql.IndexOf("IF EXISTS (SELECT 1 FROM " + CompanySchema.CommercialDocument.Table, StringComparison.Ordinal));
        Assert.True(sql.IndexOf("IF EXISTS (SELECT 1 FROM " + CompanySchema.CommercialDocument.Table, StringComparison.Ordinal) < sql.IndexOf("CREATE TABLE", StringComparison.Ordinal));
    }

    [Fact]
    public void The_insert_guard_locks_the_invoice_then_the_receipt_then_the_receipt_line_then_the_journal_before_any_sum_is_read()
    {
        var sql = Sql();
        var fn = sql[sql.IndexOf($"CREATE FUNCTION {SIC.FnGuard}", StringComparison.Ordinal)..sql.IndexOf($"CREATE TRIGGER {SIC.TrGuard}", StringComparison.Ordinal)];
        var inv = fn.IndexOf($"d.{CompanySchema.CommercialDocument.Id} = NEW.{SIC.ClearingDocumentId} FOR SHARE", StringComparison.Ordinal);
        var rc = fn.IndexOf($"d.{CompanySchema.CommercialDocument.Id} = NEW.{SIC.ReceiptDocumentId} FOR SHARE", StringComparison.Ordinal);
        var rl = fn.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal);
        var sum = fn.IndexOf("coalesce(sum(c." + SIC.Quantity + ")", StringComparison.Ordinal);
        var je = fn.LastIndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal);
        Assert.InRange(inv, 0, rc - 1);
        Assert.InRange(rc, 0, rl - 1);
        Assert.InRange(rl, 0, sum - 1);
        Assert.True(je > sum);   // the journal entry is locked LAST (after the caps are read), as the header documents
        Assert.Equal(2, Regex.Matches(fn, @"FOR NO KEY UPDATE").Count);
        Assert.Contains("IF NEW.", fn[..fn.IndexOf("return_kind_not_enabled", StringComparison.Ordinal)]);
        Assert.True(fn.IndexOf("return_kind_not_enabled", StringComparison.Ordinal) < inv);   // kind 2 is refused before any lookup (fail closed)
        Assert.True(fn.IndexOf("requires READ COMMITTED", StringComparison.Ordinal) < fn.IndexOf("return_kind_not_enabled", StringComparison.Ordinal));
    }

    [Fact]
    public void The_guards_name_every_refusal_of_the_approved_design()
    {
        var sql = Sql();
        foreach (var message in new[] {
                     "the supplier invoice clearing register cannot be created while an approved separate-mode supplier invoice exists", "supplier_invoice_clearing is append-only", "supplier invoice clearing requires READ COMMITTED",
                     "a clearing row is written in the transaction that records it", "return_kind_not_enabled", "return_recorded_kind_not_enabled", "a clearing row needs an approved separate-mode supplier invoice",
                     "the clearing rows of one invoice are written in ascending receipt line order", "all clearing rows of an invoice are written in one transaction", "the cleared line must belong to an approved goods receipt",
                     "the receipt line does not exist", "party_differs_from_receipt", "fx_difference_not_supported", "the stored minor units differ from the base currency", "the invoice line does not exist", "the invoice line has no sealed amount",
                     "the invoice line and the receipt line must have the same item and unit", "the cleared quantity differs from the invoice line quantity", "the cleared value differs from the sealed invoice line net", "receipt_line_not_valued",
                     "quantity_exceeds_received", "value_differs_from_receipt_valuation", "cleared value exceeds the retained valuation", "the residual flag differs from the derivation", "the journal entry does not exist",
                     "the journal entry must be the posted automatic base-currency entry of this invoice", "a journal entry belongs to exactly one invoice", "one invoice posts exactly one journal entry",
                     "all clearing rows of an invoice declare one GRNI account", "the content hash does not match the row", "clearing row hash mismatch", "a clearing row differs from its sealed invoice line",
                     "a clearing row needs its invoice document link (receipt line to invoice line, same quantity)", "the journal entry must be the posted automatic entry of this invoice", "the journal entry of a clearing register is reversed",
                     "the journal entry does not cover the clearing register", "the journal GRNI component differs from the clearing register", "invoice_has_no_lines: an approved separate-mode supplier invoice needs clearing rows",
                     "every invoice line linked from a goods receipt line needs its clearing row", "a journal entry of the supplier invoice clearing register is never reversed", "a journal entry of the supplier invoice clearing register stays posted" })
            Assert.Contains($"'{message}", sql);
        Assert.Contains($"{SIC.Kind} IN (1, 2)", sql);   // the structure allows kind 2 (R6-1); the guard refuses it
        Assert.Contains($"{SIC.MinorUnits} BETWEEN 0 AND 4", sql);
        Assert.Contains($"{SIC.ContentHash} ~ '^[0-9a-f]{{64}}$'", sql);
        Assert.Contains("'commdoc:' || NEW." + SIC.ClearingDocumentId + "::text || ':accounting:supplier-invoice'", sql);
    }

    [Fact]
    public void The_runtime_catalog_grants_select_and_insert_only_on_the_register()
    {
        var grant = Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == SIC.Table);
        Assert.Equal(["SELECT", "INSERT"], grant.Privileges);
    }
}
