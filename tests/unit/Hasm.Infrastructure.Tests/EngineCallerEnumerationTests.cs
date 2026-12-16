using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.8C S2.0, CT27 / T13 (design 5.2): the callers of the costing engine are enumerated from the real source (not assumed). Every caller keeps the engine's default refusal of tracked items
/// because no source file under src/backend sets the explicit opt-in; a NEW caller (landed cost, revaluation, conversion, S2 posting) fails the first test until it is classified here and
/// its refusal (or, for an S2 path, its complete tracking) is reviewed.
/// </summary>
public class EngineCallerEnumerationTests
{
    // Real callers of the engine's entry points (receipt, issue, transfer, reversal requests and the position lock helper), re-grepped in S2.0 (review L2 list of the plan; the reversal file is part of StockPosting).
    private static readonly string[] ExpectedEntryCallers =
    [
        "Inventory/NegativeStock.cs",
        "Inventory/Reservations/SqlReservationResolutionStore.cs",   // INERT Q-R7 resolution store: only takes the position lock (default refusal of tracked items kept; trackedItemsAccepted never set), posts nothing itself
        "Inventory/Reservations/SqlReservationStore.cs",             // INERT M-RES-01 store (migration 0078): ONLY the position lock helper (LockPositionsInWorkAsync), no receipt/issue/transfer/reversal request, no opt-in; see LockOnlyCallers
        "Inventory/StockAdjustment.cs", "Inventory/StockPosting.cs", "Inventory/StockPosting.Negative.cs", "Inventory/StockPosting.Reversal.cs",
    ];

    // The plan's list also names these; they only MIRROR the engine (derive or read its figures) and never call an entry point. They refuse tracked items by their own checks. If one starts calling the engine it must move to the list above.
    private static readonly string[] Mirrors = ["Costing/CostReplay.cs", "Costing/EpochContent.cs", "Costing/CostFlowSnapshot.Source.cs"];

    /// <summary>N-6: the reservation stores may be listed as entry callers ONLY because they use nothing but the position-lock helper. This scan is what keeps that true: a posting request, a posting entry call, the tracked-item opt-in or a journal API in either file fails it.</summary>
    internal static readonly string[] LockOnlyCallers = ["Inventory/Reservations/SqlReservationResolutionStore.cs", "Inventory/Reservations/SqlReservationStore.cs"];
    internal const string PostingSurface = @"Costing(Receipt|Issue|Transfer|Reversal)Request\b|\.(Receive|Issue|Transfer|Reverse)Async\s*\(|\bRunAsync\s*\(|[Tt]rackedItemsAccepted\s*(:|=)\s*(true|[^f\s])|\bJournalService\b|\bJournalManagementService\b|\bLedgerPosting|INSERT\s+INTO\s+(\{(?!R\.Table\}|RqTable\}|ItTable\}|ApTable\})|[a-z])";

    internal static bool LockOnlyViolation(string text) => Regex.IsMatch(text, PostingSurface);

    [Fact]
    public void The_lock_only_reservation_stores_reach_no_posting_entry_and_the_scan_catches_an_injected_one()
    {
        var infra = Path.Combine(Backend(), "Hasm.Infrastructure");
        foreach (var rel in LockOnlyCallers)
        {
            var text = File.ReadAllText(Path.Combine(infra, rel));
            Assert.Matches(@"\bLockPositionsInWorkAsync\b", text);
            Assert.False(LockOnlyViolation(text), rel);
            foreach (var injected in new[] { "var r = new CostingReceiptRequest();", "await costing.ReceiveAsync(w, actor, req, ct);", "await costing.IssueAsync(w, actor, req, ct);", "await costing.RunAsync(id, b, ct);", "x(trackedItemsAccepted: true);", "new JournalService();" })
                Assert.True(LockOnlyViolation(text + "\n" + injected), $"{rel} + {injected}");
        }
    }

    private const string EntryPattern = @"\bLockPositionsInWorkAsync\b|\bCosting(Receipt|Issue|Transfer|Reversal)Request\b";

    private static string Backend()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend", "Hasm.Infrastructure"))) d = d.Parent;
        Assert.NotNull(d);
        return Path.Combine(d!.FullName, "src", "backend");
    }

    private static IEnumerable<string> Sources(string root) =>
        Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    [Fact]
    public void The_engine_entry_callers_in_the_source_are_exactly_the_enumerated_list_and_the_mirrors_call_no_entry_point()
    {
        var infra = Path.Combine(Backend(), "Hasm.Infrastructure");
        var found = Sources(infra)
            .Select(f => Path.GetRelativePath(infra, f).Replace('\\', '/'))
            .Where(r => r != "Costing/InventoryCostingService.cs" && r != "Costing/CostingModel.cs")
            .Where(r => Regex.IsMatch(File.ReadAllText(Path.Combine(infra, r)), EntryPattern))
            .OrderBy(r => r, StringComparer.Ordinal).ToArray();
        Assert.Equal(ExpectedEntryCallers.OrderBy(r => r, StringComparer.Ordinal), found);
        foreach (var m in Mirrors) Assert.DoesNotMatch(EntryPattern, File.ReadAllText(Path.Combine(infra, m)));
    }

    [Fact]
    public void The_cost_flow_snapshot_refuses_a_tracked_item_by_its_own_check()
    {
        var snapshot = File.ReadAllText(Path.Combine(Backend(), "Hasm.Infrastructure", "Costing", "CostFlowSnapshot.cs"));
        Assert.Contains("r.GetBoolean(1) || r.GetBoolean(2) || r.GetBoolean(3)) throw Unsupported();", snapshot);
    }

    /// <summary>S2c/S2d (D-478, D-479): the stock POSTING (receipt, issue, transfer) is the only setter of the opt-in, and only from the set of tracked items of the document it writes complete tracking for (S2e adds its own entry here, reviewed).</summary>
    [Fact]
    public void Only_the_receipt_posting_opts_in_to_tracked_items_and_only_for_the_tracked_items_it_tracks_so_every_other_caller_keeps_the_refusal()
    {
        var files = Sources(Backend())
            .Where(f => !f.EndsWith("CostingModel.cs", StringComparison.Ordinal))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"[Tt]rackedItemsAccepted\s*(:|=)\s*(true|[^f\s])", RegexOptions.None)).ToArray();
        Assert.Equal(["StockPosting.Reversal.cs", "StockPosting.cs"], files.Select(f => Path.GetFileName(f)).OrderBy(n => n, StringComparer.Ordinal).ToArray());   // S2e (D-480): the reversal of a posting is the second, and only other, setter
        var reversal = File.ReadAllText(files.Single(f => f.EndsWith("StockPosting.Reversal.cs", StringComparison.Ordinal)));
        Assert.Equal(1, Regex.Matches(reversal, @"TrackedItemsAccepted:\s*").Count);
        Assert.Contains("TrackedItemsAccepted: tracked)", reversal);                                              // only from the currently tracked items of the posting, with the gate checked just before
        Assert.Contains("TrackingGateOnAsync", reversal);
        var text = File.ReadAllText(files.Single(f => f.EndsWith("StockPosting.cs", StringComparison.Ordinal)));
        Assert.Equal(3, Regex.Matches(text, @"TrackedItemsAccepted:\s*").Count);                                  // receipt, issue and transfer request, each from the same set
        Assert.Equal(3, Regex.Matches(text, @"TrackedItemsAccepted: trackedItems\.Count > 0\)").Count);
        Assert.Contains("PrepareNegativeIssueAsync(work, actor, doc, ct, trackedItems.Count > 0)", text);
        Assert.Contains("PrepareSettlementAsync(work, doc, warehouse, date, amounts, ct, trackedItems.Count > 0)", text);
    }

    [Fact]
    public void The_opt_in_defaults_to_off_on_every_request_and_on_the_position_lock_helper()
    {
        var model = File.ReadAllText(Path.Combine(Backend(), "Hasm.Infrastructure", "Costing", "CostingModel.cs"));
        Assert.Equal(4, Regex.Matches(model, @"bool TrackedItemsAccepted = false\)").Count);
        var service = File.ReadAllText(Path.Combine(Backend(), "Hasm.Infrastructure", "Costing", "InventoryCostingService.cs"));
        Assert.Contains("bool trackedItemsAccepted = false)", service);
    }
}
