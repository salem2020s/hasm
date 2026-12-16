namespace Hasm.Infrastructure.Tests.Purchasing;

/// <summary>
/// B2-PUR-7 (PHASE-3.15 S12, D-214): no file under Purchasing/ outside the reviewed allow-list may reference a journal, stock-posting or ledger write API.
/// A NEW file must not extend the allow-list without a PROGRESS.md reason (docs/evidence/lb-next-b2/n5b/PROGRESS.md).
/// </summary>
public class PurchasingNoPostingScanTests
{
    internal static readonly string[] ForbiddenTokens =
    [
        "JournalService", "JournalManagementService", "InventoryCostingService", "CompanyAuditedTransactions", "Npgsql", "INSERT INTO", "IReservationReversalPoster", "PostAsync(",
    ];

    /// <summary>Reviewed set at the Batch 2 base: each entry references a token for the stated reason.</summary>
    internal static readonly Dictionary<string, string> AllowList = new(StringComparer.Ordinal)
    {
        ["PurchaseDocumentService.cs"] = "document store (Npgsql, document rows and events only; no journal and no cost entry)",
        ["PurchaseDocumentManagementService.cs"] = "management façade over the document store (reviewed, no posting)",
        ["SupplierInvoiceClearingService.cs"] = "clearing orchestration over the S6 matcher; posts only through the reviewed gate seam, closed by D-214",
        ["PurchaseSealedPrices.cs"] = "sealed price snapshot reader (Npgsql read)",
        ["SqlSupplierInvoiceClearingReader.cs"] = "N-6: read-only adapter of the 0076 clearing register facts (Npgsql SELECT only; see NarrowAdapters)",
        ["SqlSupplierInvoiceClearingWriter.cs"] = "N-6: append adapter of the 0076 register inside the CALLER's audited work (Npgsql; INSERT only into the clearing register table; posting stays the caller's job; see NarrowAdapters)",
        ["PurchaseReturnPlanner.cs"] = "return plan: builds journal LINES as plan values, performs no write",
    };

    /// <summary>
    /// N-6: the two SQL clearing adapters are allow-listed for Npgsql and the register INSERT ONLY. Every OTHER forbidden token stays forbidden in them, and their only INSERT target is the clearing register table
    /// (SIC.Table), never a journal, ledger, stock or cost table, so the allow-list entry cannot hide a posting call. They never open or commit a connection of their own.
    /// </summary>
    internal static readonly string[] NarrowAdapters = ["SqlSupplierInvoiceClearingReader.cs", "SqlSupplierInvoiceClearingWriter.cs"];
    internal static readonly string[] AdapterTolerated = ["Npgsql", "INSERT INTO"];

    internal static IReadOnlyList<string> NarrowViolations(IEnumerable<(string Name, string Text)> files) =>
        files.Where(f => NarrowAdapters.Contains(f.Name) && (
            ForbiddenTokens.Except(AdapterTolerated).Any(t => f.Text.Contains(t, StringComparison.Ordinal))
            || System.Text.RegularExpressions.Regex.Matches(f.Text, @"INSERT\s+INTO\s+(\S+)").Any(m => m.Groups[1].Value != "{SIC.Table}")
            || System.Text.RegularExpressions.Regex.IsMatch(f.Text, @"\b(UPDATE|DELETE\s+FROM|TRUNCATE)\s+\{|BeginTransaction|\.Commit\(|new NpgsqlConnection|OpenAsync|\.Open\(\)")
            || System.Text.RegularExpressions.Regex.IsMatch(f.Text, @"\.(PostAsync|AppendAuditAsync)\s*\(")))
        .Select(f => f.Name).Order().ToList();

    [Fact] public void Narrow_sql_adapters_keep_every_non_register_forbidden_token_out_and_write_only_the_register_table() { Assert.Empty(NarrowViolations(Sources())); }

    [Fact]
    public void Mutation_proof_a_posting_or_foreign_write_in_a_narrow_adapter_fails_the_narrow_scan()
    {
        foreach (var name in NarrowAdapters)
        {
            var src = Sources().First(s => s.Item1 == name);
            Assert.Empty(NarrowViolations([src]));
            foreach (var bad in new[] { "journals.PostAsync(x);", "var j = new JournalService();", "INSERT INTO {JE.Table} (a) VALUES (1)", "var t = costing as InventoryCostingService;", "conn.BeginTransaction();", "x.Commit();" })
                Assert.Equal([name], NarrowViolations([(name, src.Item2 + "\n" + bad)]));
        }
    }

    internal static IReadOnlyList<string> Violations(IEnumerable<(string Name, string Text)> files) =>
        files.Where(f => !AllowList.ContainsKey(f.Name) && ForbiddenTokens.Any(t => f.Text.Contains(t, StringComparison.Ordinal))).Select(f => f.Name).Order().ToList();

    private static string Root() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent; return d!.FullName; }
    private static IEnumerable<(string, string)> Sources() => Directory.EnumerateFiles(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Purchasing"), "*.cs", SearchOption.AllDirectories).Select(p => (Path.GetFileName(p), File.ReadAllText(p)));

    [Fact] public void Purchasing_sources_outside_allow_list_reference_no_write_api() { Assert.Empty(Violations(Sources())); }

    [Fact] public void Allow_list_entries_exist_and_carry_a_reason() { foreach (var (k, v) in AllowList) { Assert.False(string.IsNullOrWhiteSpace(v)); Assert.Contains(Sources(), s => s.Item1 == k); } }

    [Fact]
    public void Mutation_proof_forbidden_token_added_to_a_planner_copy_fails_the_scan()
    {
        var planner = Sources().First(s => s.Item1 == "GrniCloseProbe.cs");
        Assert.Empty(Violations([planner]));
        foreach (var token in ForbiddenTokens) Assert.Equal(["GrniCloseProbe.cs"], Violations([(planner.Item1, planner.Item2 + "\n// " + token)]));
    }
}
