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
        ["PurchaseReturnPlanner.cs"] = "return plan: builds journal LINES as plan values, performs no write",
    };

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
