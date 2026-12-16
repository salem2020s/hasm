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

    /// <summary>
    /// N-6 (review M-2): the reservation stores may be listed as entry callers ONLY because they use nothing but the position-lock helper, called in EXACTLY the reviewed shape. The scan pins: the <c>using</c> lines (alias redirect of R), every
    /// reference of the lock helper is the call <c>costing.LockPositionsInWorkAsync(w, [(itemId, warehouseId)], ct)</c> with exactly three arguments (a fourth positional or any named argument fails), the costing service is referenced nowhere else,
    /// no costing entry method name appears as an identifier (method group, target-typed new), no request type, no tracked-item opt-in in any case, no journal API, and every SQL write (INSERT/UPDATE/DELETE/MERGE/TRUNCATE, any case, comments and concatenation normalised)
    /// targets one of the file's own reservation tables.
    /// </summary>
    internal static readonly Dictionary<string, (string[] Usings, string[] Targets, string[] Physical, string[] Functions)> LockOnly = new()
    {
        ["Inventory/Reservations/SqlReservationResolutionStore.cs"] = (["using Hasm.Infrastructure.Audit;", "using Hasm.Infrastructure.CompanyDatabase;", "using Hasm.Infrastructure.Costing;", "using Npgsql;"],
            ["{RqTable}", "{ItTable}", "{ApTable}", "{R}"], ["t_fe5696fa", "t_1006366a", "t_bb064b99"], []),
        ["Inventory/Reservations/SqlReservationStore.cs"] = ([
            "using Hasm.Infrastructure.Audit;", "using Hasm.Infrastructure.CompanyDatabase;", "using Hasm.Infrastructure.Costing;", "using Npgsql;",
            "using NG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NegativeStockGuard;", "using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;", "using R = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;"],
            ["{R.Table}"], [], []),
    };
    internal static string[] LockOnlyCallers => [.. LockOnly.Keys];

    internal static IReadOnlyList<string> LockOnlyProblems(string rel, string text)
    {
        var (usings, targets, physical, _) = LockOnly[rel];
        var p = new List<string>();
        var code = GuardScan.CodeOnly(GuardScan.NormalizeSql(text));
        if (!GuardScan.UsingLines(text).SequenceEqual(usings)) p.Add("using lines differ");
        var calls = GuardScan.Calls(code, "LockPositionsInWorkAsync");
        if (calls.Count != 1 || calls[0] is null || !calls[0]!.SequenceEqual(["w", "[(itemId, warehouseId)]", "ct"])) p.Add("lock call shape");
        if (Regex.Matches(code, @"\bcosting\b").Count != 2 || !Regex.IsMatch(code, @"InventoryCostingService costing\b") || !Regex.IsMatch(code, @"costing\.LockPositionsInWorkAsync\(")) p.Add("costing referenced outside the one lock call");
        if (Regex.Matches(code, @"\bInventoryCostingService\b").Count != 1) p.Add("costing service type referenced more than once");
        if (Regex.IsMatch(code, @"\b(ReceiveAsync|IssueAsync|TransferAsync|ReverseAsync|RunAsync|PostAsync)\b")) p.Add("costing entry method name");
        if (Regex.IsMatch(code, @"\bCosting\w*Request\b|\bCostingResult\b")) p.Add("costing request or result type");
        if (Regex.IsMatch(code, @"(?i)trackedItemsAccepted|trackedAccepted")) p.Add("tracked-item opt-in");
        if (Regex.IsMatch(code, @"\bJournal\w*(Service|Entry|Posting)\w*\b|\bLedgerPosting|IReservationReversalPoster")) p.Add("journal api");
        p.AddRange(GuardScan.ForeignWrites(text, targets).Select(w => "write " + w));
        p.AddRange(GuardScan.PhysicalNames(text, physical).Select(n => "physical " + n));
        return p;
    }

    [Fact]
    public void The_lock_only_reservation_stores_reach_no_posting_entry_and_the_scan_catches_an_injected_one()
    {
        var infra = Path.Combine(Backend(), "Hasm.Infrastructure");
        foreach (var rel in LockOnlyCallers)
        {
            var text = File.ReadAllText(Path.Combine(infra, rel));
            Assert.Empty(LockOnlyProblems(rel, text));
            var lockCall = rel.EndsWith("ResolutionStore.cs", StringComparison.Ordinal) ? "await costing.LockPositionsInWorkAsync(w, [(itemId, warehouseId)], ct);" : "(await costing.LockPositionsInWorkAsync(w, [(itemId, warehouseId)], ct))";
            Assert.Contains(lockCall, text);
            var mutants = new Dictionary<string, string>
            {
                ["positional 4th argument"] = text.Replace("[(itemId, warehouseId)], ct", "[(itemId, warehouseId)], ct, true"),
                ["named 4th argument"] = text.Replace("[(itemId, warehouseId)], ct", "[(itemId, warehouseId)], ct, trackedItemsAccepted: true"),
                ["second lock call"] = text + "\n// x\nvar z = costing.LockPositionsInWorkAsync(w, [], ct);",
                ["method group"] = text + "\nvar g = costing.ReceiveAsync;",
                ["target-typed new"] = text + "\nCostingReceiptRequest r = new(a, b);",
                ["issue call"] = text + "\nawait costing.IssueAsync(w, a, r, ct);",
                ["costing alias"] = text + "\nvar c2 = costing;",
                ["opt-in any case"] = text + "\nvar x = TRACKEDITEMSACCEPTED;",
                ["journal api"] = text + "\nvar j = new JournalService();",
                ["lowercase insert"] = text + "\nvar q = \"insert into t_85678713 (a) values (1)\";",
                ["uppercase physical insert"] = text + "\nvar q = \"INSERT INTO T_85678713 (a)\";",
                ["concatenated insert"] = text + "\nvar q = \"INSERT \" + \"INTO {JE.Table} (a)\";",
                ["comment-split insert"] = text + "\nvar q = \"INSERT/**/INTO {JE.Table} (a)\";",
                ["foreign update"] = text + "\nvar q = $\"UPDATE {JE.Table} SET a = 1\";",
                ["foreign delete"] = text + "\nvar q = $\"DELETE FROM {JE.Table}\";",
                ["merge"] = text + "\nvar q = $\"MERGE INTO {JE.Table} USING x ON true\";",
                ["truncate"] = text + "\nvar q = $\"TRUNCATE {JE.Table}\";",
                ["alias redirect"] = text.Replace("using R = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;", "using R = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;") + (rel.EndsWith("ResolutionStore.cs", StringComparison.Ordinal) ? "\nusing R = X.Y;" : ""),
            };
            foreach (var (name, mutant) in mutants) { Assert.NotEqual(text, mutant); Assert.True(LockOnlyProblems(rel, mutant).Count > 0, $"{rel}: {name}"); }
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

    /// <summary>N-6 (review M-2): the POSITIONAL form of the opt-in. Outside the engine itself, only two files pass a fourth argument to the position-lock helper, each forwarding a parameter (never a literal), and nobody uses the named form.</summary>
    [Fact]
    public void Only_two_files_pass_a_fourth_positional_argument_to_the_position_lock_and_it_is_a_forwarded_parameter()
    {
        var infra = Path.Combine(Backend(), "Hasm.Infrastructure");
        var four = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in Sources(infra))
        {
            var rel = Path.GetRelativePath(infra, f).Replace('\\', '/');
            if (rel == "Costing/InventoryCostingService.cs") continue;
            foreach (var c in GuardScan.Calls(GuardScan.CodeOnly(File.ReadAllText(f)), "LockPositionsInWorkAsync"))
            {
                Assert.NotNull(c);                                    // never a method group or delegate
                Assert.DoesNotContain(c!, a => a.Contains("trackedItemsAccepted", StringComparison.OrdinalIgnoreCase) && a.Contains(':'));
                if (c!.Count > 3) four[rel] = c[3];
                else Assert.Equal(3, c.Count);
            }
        }
        Assert.Equal([("Inventory/NegativeStock.cs", "trackedAccepted"), ("Inventory/StockPosting.Negative.cs", "trackedItemsAccepted")], four.Select(kv => (kv.Key, kv.Value)).ToArray());
        var mutated = "x = costing.LockPositionsInWorkAsync(w, k, ct, true);";
        Assert.Equal("true", GuardScan.Calls(mutated, "LockPositionsInWorkAsync")[0]![3]);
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
