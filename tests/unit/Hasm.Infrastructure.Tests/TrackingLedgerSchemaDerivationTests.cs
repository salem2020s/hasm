using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;
using TG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingGate;
using TL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingLine;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using ST = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerialTrace;
using IS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The tracking ledger and its activation gate state (Phase 3.8C slice S2a, company migration 0056; design docs/PHASE-3.8C-DESIGN.md 5.2, 6 and 11, plan section S2a and section 3 rule 4): the opaque names are DERIVED from their
/// logical tokens, the migration is additive (four tables, eight functions, twelve triggers; no drop, no replacement, no dynamic SQL, no SECURITY DEFINER, no trigger switching, no row written except the OFF state of the gate),
/// the only objects on an existing table are the two new serial-register triggers (one new function), nothing is granted in SQL, the runtime catalog grants no gate change and exactly the planned column-limited UPDATEs.
/// </summary>
public class TrackingLedgerSchemaDerivationTests
{
    private const int Version = 56;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.tracking-ledger.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static readonly string[] Entities = ["TrackingGate", "ItemTrackingLine", "ItemTrackingEntry", "ItemTrackingBalance", "ItemSerialTrace"];
    private static string Raw() => MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql;
    private static string Sql() => Regex.Replace(Raw(), "--[^\n]*", "");
    private static bool Own(string key) => Entities.Any(e => key == e || key.StartsWith(e + ".", StringComparison.Ordinal));

    [Fact]
    public void Every_name_is_the_deterministic_derivation_of_its_logical_token_and_collides_with_nothing()
    {
        var entries = CompanySchema.Map.Where(kv => Own(kv.Key)).ToList();
        Assert.Equal(80, entries.Count);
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
    public void The_migration_is_additive_and_the_only_objects_on_an_existing_table_are_the_two_new_serial_register_triggers()
    {
        var sql = Sql();
        Assert.Equal(4, Regex.Matches(sql, @"CREATE TABLE ").Count);
        Assert.Equal(7, Regex.Matches(sql, @"CREATE (?:UNIQUE )?INDEX ").Count);
        Assert.Equal(8, Regex.Matches(sql, @"CREATE FUNCTION ").Count);
        Assert.Equal(8, Regex.Matches(sql, @"CREATE TRIGGER ").Count);
        Assert.Equal(4, Regex.Matches(sql, @"CREATE CONSTRAINT TRIGGER ").Count);
        Assert.Equal(0, Regex.Matches(sql, @"ALTER TABLE ").Count);   // no existing table is altered
        Assert.Equal(4, Regex.Matches(sql, @"REVOKE ALL ON TABLE ").Count);
        Assert.Equal(0, Regex.Matches(sql, @"REVOKE ALL ON FUNCTION ").Count);   // a function ACL is not dumped by the backup tool and would differ in the restored catalog (PlanExecutionCatalogTests N18)
        Assert.Equal(1, Regex.Matches(sql, @"INSERT INTO ").Count);   // the single row written is the OFF state of the new gate table
        Assert.Contains($"INSERT INTO {TG.Table} ({TG.Id}, {TG.Active}) VALUES (1, false)", sql);
        Assert.Contains($"{TG.Active} boolean NOT NULL DEFAULT false", sql);
        Assert.Contains($"ON {IS.Table} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW", sql);   // the ONLY trigger on an existing table (the serial register of 0054)
        Assert.Equal(2, Regex.Matches(sql, @"ON " + IS.Table + @"\b").Count);   // the UPDATE check and the INSERT check (M1 of the review of PR 583)
        Assert.Contains($"AFTER INSERT ON {IS.Table} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {ST.FnCheck}()", sql);
        Assert.Contains($"EXECUTE FUNCTION {ST.FnCheck}()", sql);
        var onExisting = Regex.Matches(sql, @"(?:BEFORE|AFTER) [A-Z ]+ ON (t_[0-9a-f]{8})").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.Equal(new[] { TG.Table, TL.Table, TE.Table, TB.Table, IS.Table }.Order(), onExisting.Order());
        var bare = Regex.Replace(sql, @"BEFORE INSERT OR UPDATE OR DELETE ON|BEFORE TRUNCATE ON|AFTER INSERT OR UPDATE ON|AFTER INSERT ON|AFTER UPDATE ON", "");
        foreach (var forbidden in new[] { "DROP ", "DELETE ", "TRUNCATE", "GRANT ", "CREATE OR REPLACE", "SECURITY DEFINER", "EXECUTE format", "EXECUTE '", "SEARCH_PATH", "set_config", "DISABLE TRIGGER", "ENABLE TRIGGER", "ALTER ", "LOCK TABLE", "session_replication_role" })
            Assert.DoesNotContain(forbidden, bare, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, Regex.Matches(Sql(), @"UPDATE " + TG.Table + @"\b").Count);   // the one UPDATE statement of the migration is the gate writer's, on the new gate table
        Assert.DoesNotMatch($@"ON {CompanySchema.StockPosting.Table}\b", sql);   // no trigger on any ledger or stock table
        Assert.DoesNotMatch($@"ON {CompanySchema.CostPosition.Table}\b", sql);
        Assert.DoesNotMatch($@"ON {CompanySchema.JournalEntry.Table}\b", sql);
        Assert.DoesNotMatch($@"ON {CompanySchema.Item.Table}\b", sql);
        Assert.Equal(1, Raw().Split("-- Migration 0056:").Length - 1);
    }

    [Fact]
    public void The_guards_name_every_rule_of_the_plan()
    {
        var sql = Sql();
        foreach (var message in new[] { "the tracking gate state is never emptied", "the tracking gate state row is permanent", "the tracking gate state changes only as a counted and dated revision",
                     "the tracking details of a document revision are append-only", "tracking details are written only while the stock document is a draft", "tracking details name the item of their document line",
                     "the tracking ledger is never emptied as a whole", "tracking ledger entries are append-only", "a tracking entry names the item of its stock posting line", "a serial number is in stock in one warehouse only",
                     "a serial number leaves only the warehouse it is in", "the state and warehouse of a serial number follow its latest tracking entry", "a lot entry needs its tracking balance row",
                     "the tracking balance of a lot equals the sum of its entries", "tracking balances are never emptied as a whole", "a tracking balance is never deleted", "only the quantity of a tracking balance can change",
                     "a tracking balance changes only together with its entries", "a serial number is registered in stock, or changes its state, only together with a tracking entry" })
            Assert.Contains($"RAISE EXCEPTION '{message}'", sql);
        Assert.Contains($"CHECK ({TB.Quantity} >= 0)", sql);   // T2: never negative
        Assert.Contains($"{TE.BaseQuantity} > 0", sql);
        Assert.Contains($"({TE.SerialId} IS NULL OR {TE.BaseQuantity} = 1)", sql);   // serial quantity one
        Assert.Contains($"num_nonnulls({TE.LotId}, {TE.SerialId}) = 1", sql);
        Assert.Contains($"{TL.BaseQuantity} = 1 AND {TL.ManufacturedOn} IS NULL", sql);   // a serial detail has quantity one
        Assert.Contains($"FOREIGN KEY ({TE.PostingId}, {TE.PostingLineNo}) REFERENCES {CompanySchema.StockPostingLine.Table}", sql);   // T4: the single parent is the stock posting line
        Assert.Contains($"{TE.Id} bigint GENERATED ALWAYS AS IDENTITY", sql);
        // N1 of the delta review of PR 583: the position of a serial entry is the guard's own count, never the caller-choosable identity id
        Assert.Contains($"NEW.{TE.SerialSeq} := seq_no + 1", sql);
        Assert.Equal(3, Regex.Matches(sql, $@"ORDER BY e\.{TE.SerialSeq} DESC LIMIT 1").Count);
        Assert.DoesNotMatch($@"ORDER BY e\.{TE.Id}\b", sql);
        Assert.DoesNotContain("FOREIGN KEY (" + TL.DocumentId + ", " + TL.LineNo, sql);   // a draft edit replaces document lines: no foreign key to the line
    }

    [Fact]
    public void The_runtime_catalog_grants_the_gate_select_only_and_exactly_the_planned_column_limited_updates()
    {
        Assert.Equal(["SELECT"], Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == TG.Table).Privileges);
        foreach (var table in new[] { TL.Table, TE.Table, TB.Table, IS.Table })
            Assert.Equal(["SELECT", "INSERT"], Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == table).Privileges);   // never table-level UPDATE, DELETE or TRUNCATE
        Assert.Equal([IS.State, IS.WarehouseId], Assert.Single(CompanyRuntimePrivileges.ColumnUpdates, c => c.Table == IS.Table).Columns);
        Assert.Equal([TB.Quantity, TB.UpdatedAtUtc], Assert.Single(CompanyRuntimePrivileges.ColumnUpdates, c => c.Table == TB.Table).Columns);
        // Phase 3.8C S4b (company 0061): the third column-limited UPDATE is the transition columns of the tracking reassignment header (never its identity, warehouse, date, creator or creation time)
        var header = Assert.Single(CompanyRuntimePrivileges.ColumnUpdates, c => c.Table == CompanySchema.TrackingReassignment.Table).Columns;
        Assert.Equal(16, header.Length);
        Assert.DoesNotContain(CompanySchema.TrackingReassignment.Id, header); Assert.DoesNotContain(CompanySchema.TrackingReassignment.WarehouseId, header); Assert.DoesNotContain(CompanySchema.TrackingReassignment.DocumentDate, header);
        Assert.DoesNotContain(CompanySchema.TrackingReassignment.CreatedBy, header); Assert.DoesNotContain(CompanySchema.TrackingReassignment.CreatedAtUtc, header);
        Assert.Equal(["SELECT", "INSERT"], Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == CompanySchema.TrackingReassignment.Table).Privileges);
        Assert.Equal(["SELECT", "INSERT"], Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == CompanySchema.TrackingReassignmentLine.Table).Privileges);
        Assert.Equal(15, CompanyRuntimePrivileges.ColumnUpdates.Count);   // the three planned plus the five column-limited grants of the B6 drafts (company 0073 to 0075: recurring run, reconciliation session, match, match flag, print template) plus the two of the migration stage (company 0083: stage, profile request)
        var statements = CompanyRuntimePrivileges.SchemaStatements("r");
        Assert.Contains(statements, s => s.StartsWith("GRANT UPDATE (") && s.Contains(IS.State) && s.Contains(IS.WarehouseId) && s.Contains(IS.Table));
        Assert.DoesNotContain(statements, s => s.Contains("FUNCTION"));   // no statement grants or revokes a function: the barrier is the table privilege (SELECT only), and a function ACL would not survive a restore
    }

    /// <summary>Gate safety (review L7 of the implementation plan): production code never names the gate writer function, never writes the gate table and never reads it with a writer; the test-only helper lives in the integration test assembly.</summary>
    [Fact]
    public void Nothing_in_production_code_can_reach_the_gate_writer_or_write_the_gate_table()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var files = Directory.EnumerateFiles(Path.Combine(dir!.FullName, "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !f.EndsWith("CompanySchema.TrackingLedger.cs", StringComparison.Ordinal)
                && Path.GetRelativePath(dir.FullName, f) != Path.Combine("src", "backend", "Hasm.Infrastructure", "Inventory", "TrackingActivation.cs")).ToList();     // S2f (D-482): the ONE audited activation action, an owner-run Hasm.Admin command; see the next test
        Assert.NotEmpty(files);
        foreach (var f in files)
        {
            var text = File.ReadAllText(f);
            Assert.DoesNotMatch(@"\bFnSet\b", text);                               // by any alias of CompanySchema.TrackingGate too (L2 of the review of PR 583)
            Assert.DoesNotMatch(@"using\s+\w+\s*=\s*[\w.]*TrackingGate\b", text);   // no alias of the gate dictionary in production code at all
            Assert.DoesNotContain(TG.FnSet, text);                                  // not even by its physical name
            Assert.DoesNotMatch(@"(?:INSERT\s+INTO|UPDATE|DELETE\s+FROM|TRUNCATE)\s+(?:TABLE\s+)?\{?(?:CompanySchema\.)?TrackingGate", text);
        }
        // the privilege catalog lists the table (SELECT only, asserted above) and no code applies a GRANT on a function
        Assert.DoesNotContain(files, f => Regex.IsMatch(File.ReadAllText(f), @"GRANT\s+[A-Z, ]*\s+ON\s+FUNCTION", RegexOptions.IgnoreCase));
    }

    /// <summary>S2f (D-482): the single file that names the gate writer is the offline activation service; it is reached only from Hasm.Admin (the owner tool), never from the API or any runtime service, and it writes the gate through the guarded function only (no direct UPDATE).</summary>
    [Fact]
    public void Only_the_admin_tool_reaches_the_tracking_activation_service_and_it_writes_the_gate_only_through_the_guarded_function()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var root = Path.Combine(dir!.FullName, "src", "backend");
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")).ToList();
        var users = files.Where(f => Regex.IsMatch(File.ReadAllText(f), @"\bTrackingActivationService\b") && Path.GetRelativePath(root, f) != Path.Combine("Hasm.Infrastructure", "Inventory", "TrackingActivation.cs")).Select(f => Path.GetRelativePath(root, f)).ToList();
        Assert.Equal([$"Hasm.Admin{sep}Program.cs"], users);
        var own = File.ReadAllText(files.Single(f => Path.GetRelativePath(root, f) == Path.Combine("Hasm.Infrastructure", "Inventory", "TrackingActivation.cs")));
        Assert.DoesNotMatch(@"(?:INSERT\s+INTO|UPDATE|DELETE\s+FROM|TRUNCATE)\s+(?:TABLE\s+)?\{?(?:CompanySchema\.)?(?:TG|TrackingGate)", own);
        Assert.Contains("TG.FnSet}(true)", own);
        Assert.DoesNotContain("FnSet}(false)", own);        // there is no OFF path for the gate
        // nothing seeds, presets or defaults the gate ON: no migration or schema file sets it, the one INSERT of 0056 is the OFF row
        Assert.DoesNotContain(files, f => Path.GetRelativePath(root, f) != Path.Combine("Hasm.Infrastructure", "Inventory", "TrackingActivation.cs") && Regex.IsMatch(File.ReadAllText(f), @"\bFnSet\b") && !f.EndsWith("CompanySchema.TrackingLedger.cs", StringComparison.Ordinal));
    }
}
