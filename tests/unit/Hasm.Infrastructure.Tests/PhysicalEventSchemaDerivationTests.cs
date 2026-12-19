using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The opaque names of the physical-event company migration (Phase 3.13 slice S3b; company migration 0044) are DERIVED, not invented: prefix + the first 8 hex digits of
/// SHA-256("hasm.company.physical-event.v1:" + logical token), exactly as <c>tools/schema/company-0044-physical-event.cjs</c> generates them (the seed has no migration number, so a renumbering changes no name).
/// The migration adds two append-only tables and one additive guard on the document table; it drops, grants and replaces nothing, and no application code writes the tables (production stays inert).
/// </summary>
public class PhysicalEventSchemaDerivationTests
{
    private const int Version = 44;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)
    private static readonly string[] Entities = ["DocumentPhysicalEvent", "DocumentPhysicalEventLine"];

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.physical-event.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static IEnumerable<KeyValuePair<string, string>> OwnEntries() => CompanySchema.Map.Where(kv => Entities.Contains(kv.Key.Split('.')[0]));

    private static string Sql() => Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql, "--[^\n]*", "");

    [Fact]
    public void Every_physical_event_name_is_the_deterministic_derivation_of_its_logical_token()
    {
        var entries = OwnEntries().ToList();
        Assert.True(entries.Count >= 40);
        Assert.Contains(entries, e => e.Key == "DocumentPhysicalEvent");
        Assert.Contains(entries, e => e.Key == "DocumentPhysicalEventLine");
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
    }

    [Fact]
    public void Physical_event_names_are_unique_and_collide_with_no_other_company_or_system_name()
    {
        var names = OwnEntries().Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Entities.Contains(kv.Key.Split('.')[0])).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        var system = Regex.Matches(string.Join("\n", MigrationScript.LoadEmbedded().Select(s => s.Sql)), @"\b[tcfkr]_[0-9a-f]{8}\b").Select(m => m.Value).ToHashSet();
        Assert.DoesNotContain(names, system.Contains);
    }

    [Fact]
    public void The_migration_is_additive_two_append_only_tables_and_one_document_guard_with_no_drop_grant_or_replacement()
    {
        var sql = Sql();
        Assert.DoesNotMatch(@"\bDROP\b", sql);
        Assert.DoesNotMatch(@"\bGRANT\b", sql);
        Assert.DoesNotMatch(@"\bCREATE\s+OR\s+REPLACE\b", sql);   // no existing function is replaced
        Assert.DoesNotMatch(@"\bALTER\s+TABLE\b", sql);           // no existing table is altered (the guard is added with CREATE TRIGGER)
        Assert.DoesNotMatch(@"\bDISABLE\s+TRIGGER\b", sql);
        Assert.Equal(2, Regex.Matches(sql, @"\bCREATE\s+TABLE\b").Count);
        Assert.DoesNotMatch(@"\b(INSERT\s+INTO|DELETE\s+FROM|UPDATE)\s+t_", Regex.Replace(sql, @"CREATE FUNCTION.*?\$\$;", "", RegexOptions.Singleline));   // nothing is seeded or modified
        foreach (var entity in Entities)
        {
            var table = CompanySchema.Map[entity];
            Assert.Contains($"BEFORE INSERT OR UPDATE OR DELETE ON {table}", sql);   // append-only, truncation-proof
            Assert.Contains($"BEFORE TRUNCATE ON {table}", sql);
            Assert.Contains($"REVOKE ALL ON TABLE {table} FROM PUBLIC", sql);
        }
        Assert.Contains($"CREATE TRIGGER {CompanySchema.Map["DocumentPhysicalEvent.TrDocGuard"]} BEFORE UPDATE ON {CompanySchema.Map["CommercialDocument"]}", sql);   // a document with an event stays approved
        Assert.Contains($"CREATE CONSTRAINT TRIGGER {CompanySchema.Map["DocumentPhysicalEvent.TrComplete"]} AFTER INSERT ON {CompanySchema.Map["DocumentPhysicalEvent"]} DEFERRABLE INITIALLY DEFERRED", sql);
        // the document row is share-locked before it is read, in the event guard (the lock order of links, short closes and document edits)
        var body = Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.Map["DocumentPhysicalEvent.FnGuard"]}\(\).*?\$\$;", RegexOptions.Singleline).Value;
        Assert.True(body.IndexOf("FOR SHARE", StringComparison.Ordinal) is var share and >= 0 && share < body.IndexOf("INTO dstatus", StringComparison.Ordinal));
        // the document guard reads the event table and so refuses another isolation level, before it reads it
        var doc = Regex.Match(sql, $@"CREATE FUNCTION {CompanySchema.Map["DocumentPhysicalEvent.FnDocGuard"]}\(\).*?\$\$;", RegexOptions.Singleline).Value;
        Assert.True(doc.IndexOf("transaction_isolation", StringComparison.Ordinal) is var iso and >= 0 && iso < doc.IndexOf("EXISTS", StringComparison.Ordinal));
    }

    [Fact]
    public void The_columns_and_checks_follow_the_plan_four_kinds_two_modes_a_key_that_equals_its_document_and_ordinal_and_no_cost_column()
    {
        var sql = Sql();
        var ev = CompanySchema.DocumentPhysicalEvent.Table;
        var create = Regex.Match(sql, $@"CREATE TABLE {ev} \(.*?\n\);", RegexOptions.Singleline).Value;
        Assert.Contains($"{CompanySchema.DocumentPhysicalEvent.Kind} IN (1, 2, 3, 4)", create);
        Assert.Contains($"{CompanySchema.DocumentPhysicalEvent.EventKey} = 'commdoc:' || {CompanySchema.DocumentPhysicalEvent.DocumentId}::text || ':physical:' || {CompanySchema.DocumentPhysicalEvent.Ordinal}::text", create);
        Assert.Matches($@"CREATE UNIQUE INDEX \w+ ON {ev} \({CompanySchema.DocumentPhysicalEvent.EventKey}\);", sql);
        Assert.Matches($@"CREATE UNIQUE INDEX \w+ ON {ev} \({CompanySchema.DocumentPhysicalEvent.DocumentId}, {CompanySchema.DocumentPhysicalEvent.Ordinal}\);", sql);
        Assert.Matches($@"CREATE UNIQUE INDEX \w+ ON {ev} \({CompanySchema.DocumentPhysicalEvent.StockDocumentId}\);", sql);
        // no cost, price or amount column anywhere in the two tables: the only numeric column is the positive quantity of a line
        Assert.DoesNotMatch(@"\bmoney\b", sql);
        Assert.Single(Regex.Matches(sql, @"\bnumeric\(", RegexOptions.None));
        Assert.Contains($"{CompanySchema.DocumentPhysicalEventLine.Quantity} > 0", sql);
    }

    [Fact]
    public void The_audit_code_is_the_next_free_one_of_the_range_and_collides_with_no_other_commercial_code()
    {
        short[] codes = [CommercialAuditEvents.Created, CommercialAuditEvents.Updated, CommercialAuditEvents.Submitted, CommercialAuditEvents.Withdrawn, CommercialAuditEvents.Cancelled, CommercialAuditEvents.Approved,
            CommercialAuditEvents.Rejected, CommercialAuditEvents.ReapprovalRequested, CommercialAuditEvents.Reopened, CommercialAuditEvents.LinkCreated, CommercialAuditEvents.ShortClosed, CommercialAuditEvents.PhysicalEventRecorded];
        Assert.Equal(codes.Length, codes.Distinct().Count());
        Assert.Equal(1911, CommercialAuditEvents.PhysicalEventRecorded);
        Assert.All(codes, c => Assert.InRange(c, (short)1900, (short)1999));
    }

    [Fact]
    public void No_application_code_writes_or_reads_the_physical_event_tables_production_is_inert_until_the_wiring_slices()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        // L4 of the independent review of PR 261: the exemptions match the FULL path relative to src/backend (never a bare file name), so a same-named file elsewhere is not exempt
        var backend = Path.Combine(dir!.FullName, "src", "backend");
        string Rel(string f) => Path.GetRelativePath(backend, f).Replace('\\', '/');
        const string effect = "Hasm.Infrastructure/Commercial/CommercialDirectOutboundEffect.cs";
        const string inbound = "Hasm.Infrastructure/Commercial/CommercialInboundEffect.cs";   // 3.13-S3e: the second explicit writer (inbound receipt effect), full path
        const string reader = "Hasm.Infrastructure/Commercial/PhysicalEventReader.cs";
        const string model = "Hasm.Infrastructure/Commercial/CommercialDocumentModel.cs";
        const string recordReader = "Hasm.Infrastructure/CommercialAccounting/IssueLineRecordReader.cs";   // S4d3-5e: the READ-ONLY reader of the per-issued-line record reads the outbound event lines of a document (a second reader, same rule)
        const string pendingReader = "Hasm.Infrastructure/CommercialAccounting/CommercialAccountingPending.cs";   // S4d3-4: the READ-ONLY derived S4b query reads the outbound event of a document to find its recorded reclass_required lines (a third reader, same rule)
        const string postGuard = "Hasm.Infrastructure/CommercialAccounting/CogsReclassProtection.cs";   // S4d3-5j: the READ-ONLY posting precondition of a reclass journal reads the event header of a document (a fourth reader, same rule)
        // Q-L21: the READ-ONLY GRNI snapshot session lists the approved receipts that carry a stock effect with ONE EXISTS over the event header table (a fifth reader, same rule). Sanctioned by the independent Opus review
        // docs/review-records/q-c17-grni-predicate-review-2026-12-17.md (the predicate is the exact negation of the 0067 line 173 early return; the session runs in a READ ONLY transaction). Exact file; no prefix or namespace match.
        const string grniSession = "Hasm.Infrastructure/Purchasing/SqlGrniReadSession.cs";
        var allowed = new[] { "Hasm.Infrastructure/CompanyDatabase/CompanySchema.PhysicalEvent.cs", "Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs", effect, inbound, reader, recordReader, pendingReader, postGuard, grniSession };   // the generated dictionary, the grant list, the S3c effect and the S3e inbound effect, the two writers (S3d reuses the S3c effect) and the READ-ONLY reader of the link service (3.13-S3d, review M1 of PR 271; asserted below to contain no write statement)
        var sources = Directory.EnumerateFiles(backend, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")).ToList();
        Assert.Contains(sources, f => Rel(f) == effect);                                                              // the exemptions name files that exist
        Assert.Contains(sources, f => Rel(f) == model);
        Assert.False(ContainsWriteStatement(File.ReadAllText(sources.Single(f => Rel(f) == reader))));          // the reader exemption is read-only: no INSERT, UPDATE, DELETE, MERGE or TRUNCATE in the file
        Assert.False(ContainsWriteStatement(File.ReadAllText(sources.Single(f => Rel(f) == recordReader))));   // the record reader is read-only as well: no INSERT, UPDATE, DELETE, MERGE or TRUNCATE in the file
        Assert.False(ContainsWriteStatement(File.ReadAllText(sources.Single(f => Rel(f) == pendingReader))));   // the derived pending query is read-only as well
        Assert.False(ContainsWriteStatement(File.ReadAllText(sources.Single(f => Rel(f) == postGuard))));   // the posting precondition is read-only as well (it only locks FOR SHARE and reads)
        var grniText = File.ReadAllText(sources.Single(f => Rel(f) == grniSession));
        Assert.False(ContainsWriteStatement(grniText));   // the GRNI session is read-only as well (READ ONLY transaction; it never commits)
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(grniText, @"\{DPE\.Table\}").Count);   // exactly ONE use of the event table: the EXISTS of the receipt predicate
        Assert.Contains("SELECT 1 FROM {DPE.Table} e WHERE", grniText);   // and it is a read inside an EXISTS
        Assert.DoesNotContain("PhysicalEventRecorded", grniText);
        Assert.All(allowed, a => Assert.Contains(sources, f => Rel(f) == a));
        var offenders = sources.Where(f => !allowed.Contains(Rel(f)))
            .Where(f => File.ReadAllText(f).Contains("DocumentPhysicalEvent", StringComparison.Ordinal) || File.ReadAllText(f).Contains("PhysicalEventRecorded", StringComparison.Ordinal))
            .Select(Rel).Where(n => n != model).ToList();
        Assert.Empty(offenders);
        // the audit constant is declared and written only by the S3c and S3e effects (S3d reuses the S3c effect)
        Assert.DoesNotContain(sources.Where(f => Rel(f) != model && Rel(f) != effect && Rel(f) != inbound), f => File.ReadAllText(f).Contains("PhysicalEventRecorded", StringComparison.Ordinal));
    }

    private static bool ContainsWriteStatement(string source) => System.Text.RegularExpressions.Regex.IsMatch(source, @"\b(INSERT|UPDATE|DELETE|MERGE|TRUNCATE)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    [Fact]
    public void The_write_statement_detector_of_the_read_only_exemption_catches_every_write_form()
    {
        Assert.True(ContainsWriteStatement("INSERT INTO {PE.Table} (a) VALUES (1)"));
        Assert.True(ContainsWriteStatement("update {PE.Table} set x = 1"));
        Assert.True(ContainsWriteStatement("DELETE FROM {PEL.Table}"));
        Assert.True(ContainsWriteStatement("MERGE INTO {PE.Table} t USING x ON true"));
        Assert.True(ContainsWriteStatement("TRUNCATE {PE.Table}"));
        Assert.False(ContainsWriteStatement("SELECT EXISTS (SELECT 1 FROM {PEL.Table} l JOIN {PE.Table} e ON e.id = l.event_id)"));
    }
}
