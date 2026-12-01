using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The opaque names of the execution-integrity company migration (Phase 3.13 slice S3g; company migration 0045) are DERIVED, not invented: prefix + the first 8 hex digits of
/// SHA-256("hasm.company.execution-integrity.v1:" + logical token), exactly as <c>tools/schema/company-0045-execution-integrity.cjs</c> generates them. The migration is additive (one column with guards on the document table, two
/// tables, new guard functions and triggers); it drops, grants and replaces nothing, contains no company mode policy (G7, owner question OQ-3) and no application code reads or writes any of it yet (production stays inert).
/// </summary>
public class ExecutionIntegritySchemaDerivationTests
{
    private const int Version = 45;   // allocated by merge order: a renumbering changes this (together with the generator constant and the file name)
    private static readonly string[] Entities = ["CommercialDocumentRole", "CommercialTypeRole", "CommercialLineSource", "ExecutionLinkGuard", "ExecutionEventGuard", "ExecutionReversalGuard"];

    private static string Derive(string token)
    {
        var last = token.Split('.')[^1];
        var prefix = !token.Contains('.') ? "t_" : Regex.IsMatch(last, "^Fn[A-Z]") ? "f_" : Regex.IsMatch(last, "^Tr[A-Z]") ? "r_" : Regex.IsMatch(last, "^(Pk|Uq|Fk|Ix|Ck)([A-Z]|$)") ? "k_" : "c_";
        return prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("hasm.company.execution-integrity.v1:" + token)))[..8].ToLowerInvariant();
    }

    private static IEnumerable<KeyValuePair<string, string>> OwnEntries() => CompanySchema.Map.Where(kv => Entities.Contains(kv.Key.Split('.')[0]));

    private static string Sql() => Regex.Replace(MigrationScript.LoadEmbeddedCompany().Single(s => s.Version == Version).Sql, "--[^\n]*", "");

    private static string Body(string sql, string function) => Regex.Match(sql, $@"CREATE FUNCTION {function}\(\).*?\$\$;", RegexOptions.Singleline).Value;

    [Fact]
    public void Every_execution_integrity_name_is_the_deterministic_derivation_of_its_logical_token()
    {
        var entries = OwnEntries().ToList();
        Assert.True(entries.Count >= 40);
        Assert.Contains(entries, e => e.Key == "CommercialTypeRole");
        Assert.Contains(entries, e => e.Key == "CommercialLineSource");
        foreach (var (token, physical) in entries) Assert.Equal(Derive(token), physical);
    }

    [Fact]
    public void Execution_integrity_names_are_unique_and_collide_with_no_other_company_or_system_name()
    {
        var names = OwnEntries().Select(e => e.Value).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        var others = CompanySchema.Map.Where(kv => !Entities.Contains(kv.Key.Split('.')[0])).Select(kv => kv.Value).ToHashSet();
        Assert.DoesNotContain(names, others.Contains);
        var system = Regex.Matches(string.Join("\n", MigrationScript.LoadEmbedded().Select(s => s.Sql)), @"\b[tcfkr]_[0-9a-f]{8}\b").Select(m => m.Value).ToHashSet();
        Assert.DoesNotContain(names, system.Contains);
    }

    [Fact]
    public void The_migration_is_additive_two_tables_one_column_no_drop_grant_replacement_or_seed_and_no_company_mode_policy()
    {
        var sql = Sql();
        Assert.DoesNotMatch(@"\bDROP\b", sql);
        Assert.DoesNotMatch(@"\bGRANT\b", sql);
        Assert.DoesNotMatch(@"\bCREATE\s+OR\s+REPLACE\b", sql);
        Assert.DoesNotMatch(@"\bDISABLE\s+TRIGGER\b", sql);
        Assert.DoesNotMatch(@"\bSECURITY\s+DEFINER\b", sql);
        Assert.Equal(2, Regex.Matches(sql, @"\bCREATE\s+TABLE\b").Count);
        // the only ALTER statements: the role column and its check on the document table
        var alters = Regex.Matches(sql, @"\bALTER\s+TABLE\s+(\w+)\s+(ADD COLUMN|ADD CONSTRAINT)", RegexOptions.IgnoreCase).Select(m => (m.Groups[1].Value, m.Groups[2].Value.ToUpperInvariant())).ToList();
        Assert.Equal([(CompanySchema.CommercialDocument.Table, "ADD COLUMN"), (CompanySchema.CommercialDocument.Table, "ADD CONSTRAINT")], alters);
        Assert.Equal(2, Regex.Matches(sql, @"\bALTER\s+TABLE\b", RegexOptions.IgnoreCase).Count);
        // nothing is seeded or modified outside function bodies (the type role row is written by the document insert guard at run time)
        Assert.DoesNotMatch(@"\b(INSERT\s+INTO|DELETE\s+FROM|UPDATE)\s+t_", Regex.Replace(sql, @"CREATE FUNCTION.*?\$\$;", "", RegexOptions.Singleline));
        // G7 (the company mode policy, owner question OQ-3) is NOT part of this migration and nothing depends on a default mode
        Assert.DoesNotMatch(@"(?i)polic", sql);
        Assert.DoesNotMatch(@"(?i)default\s+mode|mode\s+default", sql);
        foreach (var entity in new[] { "CommercialTypeRole", "CommercialLineSource" })
        {
            var table = CompanySchema.Map[entity];
            Assert.Contains($"BEFORE INSERT OR UPDATE OR DELETE ON {table}", sql);
            Assert.Contains($"BEFORE TRUNCATE ON {table}", sql);
            Assert.Contains($"REVOKE ALL ON TABLE {table} FROM PUBLIC", sql);
        }
    }

    [Fact]
    public void The_link_guard_takes_the_0030_lock_order_documents_share_locked_first_then_the_lines_before_any_sum_and_judges_only_documents_with_a_role()
    {
        var sql = Sql();
        var body = Body(sql, CompanySchema.ExecutionLinkGuard.FnGuard);
        Assert.NotEmpty(body);
        var share = body.IndexOf("FOR SHARE", StringComparison.Ordinal);
        var iso = body.IndexOf("transaction_isolation", StringComparison.Ordinal);
        var lines = body.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal);
        var firstSum = body.IndexOf("sum(", StringComparison.Ordinal);
        Assert.True(share >= 0 && share < iso && iso < lines && lines < firstSum);
        Assert.Contains("ORDER BY", body);
        Assert.Contains("IF COALESCE(frole, 0) = 0 AND COALESCE(trole, 0) = 0 THEN RETURN NEW", body);   // a pair of role 0 documents is not judged: inert
        Assert.Contains($"CREATE TRIGGER {CompanySchema.ExecutionLinkGuard.TrGuard} BEFORE INSERT ON {CompanySchema.DocumentLink.Table}", sql);
    }

    [Fact]
    public void The_event_line_guard_locks_the_document_line_after_the_isolation_check_and_before_it_reads_it_and_the_approval_check_is_deferred_to_commit()
    {
        var sql = Sql();
        var line = Body(sql, CompanySchema.ExecutionEventGuard.FnLine);
        Assert.True(line.IndexOf("transaction_isolation", StringComparison.Ordinal) is var iso and >= 0 && iso < line.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal));
        Assert.True(line.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal) < line.IndexOf("INTO ldoc, lqty", StringComparison.Ordinal));
        Assert.Contains($"CREATE CONSTRAINT TRIGGER {CompanySchema.CommercialDocumentRole.TrApproval} AFTER UPDATE ON {CompanySchema.CommercialDocument.Table} DEFERRABLE INITIALLY DEFERRED", sql);
        var approval = Body(sql, CompanySchema.CommercialDocumentRole.FnApproval);
        Assert.True(approval.IndexOf("transaction_isolation", StringComparison.Ordinal) is var iso2 and >= 0 && iso2 < approval.IndexOf("EXISTS", StringComparison.Ordinal));
        Assert.Contains($"CREATE TRIGGER {CompanySchema.ExecutionReversalGuard.TrGuard} BEFORE INSERT ON {CompanySchema.StockPostingReversal.Table}", sql);   // G6
    }

    [Fact]
    public void Activation_condition_the_production_registry_registers_only_the_role_0_purchase_order_until_the_wiring_slice_assigns_roles_and_a_role_0_document_writes_no_type_role()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        // D-274: once a type has a role in CommercialTypeRole it keeps it for ever (append-only), so no production type with a physical role may be registered before S3h writes the roles at creation; the ONLY production type is the purchase order (3.15 S2, D-287), which has no physical effect and stays role 0 for ever
        var endpoints = File.ReadAllText(Path.Combine(dir!.FullName, "src", "backend", "Hasm.Api", "Company", "CommercialEndpoints.cs"));
        Assert.Contains("new CommercialDocumentTypeRegistry([PurchaseDocumentTypes.PurchaseOrder], null, null, [(PurchaseDocumentTypes.PurchaseOrder, PhysicalRole.None)])", endpoints);   // D-303: role 0 declared explicitly, no other role
        // and the insert guard writes a type role only for a document with a role other than 0
        var body = Body(Sql(), CompanySchema.CommercialDocumentRole.FnTypeRole);
        Assert.Matches($@"IF NEW\.{CompanySchema.CommercialDocumentRole.PhysicalRole} <> 0 THEN\s+INSERT INTO {CompanySchema.CommercialTypeRole.Table}", body);
        Assert.Single(Regex.Matches(body, @"INSERT INTO"));
    }

    [Fact]
    public void Only_the_named_wiring_files_read_or_write_the_execution_integrity_objects()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var backend = Path.Combine(dir!.FullName, "src", "backend");
        string Rel(string f) => Path.GetRelativePath(backend, f).Replace('\\', '/');
        // S3h sub-slice 1 (D-303): the document service writes the role and the line sources, and the sources partial reads the roles; every OTHER file stays out (an explicit, named list, never a pattern)
        var allowed = new[] { "Hasm.Infrastructure/CompanyDatabase/CompanySchema.ExecutionIntegrity.cs", "Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs", "Hasm.Infrastructure/CompanyDatabase/CompanySchema.cs",
            "Hasm.Infrastructure/Commercial/CommercialDocumentService.cs", "Hasm.Infrastructure/Commercial/CommercialDocumentService.Sources.cs",
            "Hasm.Infrastructure/Commercial/CommercialDocumentService.Execution.cs",   // S3h sub-slice 2 (D-304): the approval lock order reads the stored role and the sources
            "Hasm.Infrastructure/Commercial/PhysicalEventReader.cs",   // S4-R1 (D-318): the reconciliation reads the stored role of the document (read only; this file is asserted to contain no write statement)
            "Hasm.Infrastructure/Commercial/DocumentLinkService.cs" };   // S3h sub-slice 3 (D-308): the public route reads the stored roles and modes of the two documents for the G0-G4 refusals (read only)
        var sources = Directory.EnumerateFiles(backend, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")).ToList();
        Assert.All(allowed, a => Assert.Contains(sources, f => Rel(f) == a));
        var offenders = sources.Where(f => !allowed.Contains(Rel(f)))
            .Where(f => Entities.Any(e => File.ReadAllText(f).Contains($"CompanySchema.{e}", StringComparison.Ordinal)))
            .Select(Rel).ToList();
        Assert.Empty(offenders);
    }
}
