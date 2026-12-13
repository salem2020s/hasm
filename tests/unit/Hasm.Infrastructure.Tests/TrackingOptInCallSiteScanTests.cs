using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// LW-M2 / Phase 3.8C S2.0 (T13, CT27), additional guard on top of <see cref="EngineCallerEnumerationTests"/>: INSIDE the costing engine every internal use of the tracked-item check passes the opt-in explicitly and never a literal true,
/// so a new entry point cannot reach a tracked item by omitting the argument or hard-coding it, and the two refusal sites stay. The epoch paths pass a literal false (they never accept tracked items). Source scan, no database.
/// </summary>
public class TrackingOptInCallSiteScanTests
{
    private static string CostingDir()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend", "Hasm.Infrastructure", "Costing"))) d = d.Parent;
        Assert.NotNull(d);
        return Path.Combine(d!.FullName, "src", "backend", "Hasm.Infrastructure", "Costing");
    }

    private static IEnumerable<(string File, string Text)> EngineFiles() =>
        Directory.EnumerateFiles(CostingDir(), "InventoryCostingService*.cs").Select(f => (Path.GetFileName(f), File.ReadAllText(f)));

    // The argument list of each call, up to the matching close of the first line's parentheses.
    private static IEnumerable<(string File, string Args)> Calls(string method) =>
        EngineFiles().SelectMany(f => Regex.Matches(f.Text, $@"(?<!Task<\w+> |Task |\bprivate async Task<ItemFacts> |\bprivate async Task )\b{method}\(([^\r\n;]*)\)").Select(m => (f.File, m.Groups[1].Value)));

    [Fact]
    public void Every_item_check_call_passes_the_opt_in_as_a_request_flag_or_a_literal_false_never_true_or_omitted()
    {
        var calls = Calls("ItemAsync").Where(c => !c.Args.StartsWith("Context cx", StringComparison.Ordinal)).ToList();
        Assert.True(calls.Count >= 5, $"expected the receipt, issue, transfer, epoch and lock call sites, found {calls.Count}");
        foreach (var (file, args) in calls)
        {
            var parts = args.Split(',').Select(p => p.Trim()).ToArray();
            Assert.True(parts.Length >= 4, $"{file}: ItemAsync({args}) omits the opt-in");
            var flag = parts[3];
            Assert.True(flag is "false" or "trackedAccepted" or "request.TrackedItemsAccepted", $"{file}: ItemAsync opt-in argument is '{flag}'");
        }
    }

    [Fact]
    public void Every_position_lock_call_passes_the_opt_in_as_a_request_flag_or_a_literal_false_never_true_or_omitted()
    {
        var calls = Calls("LockPositionsAsync").Where(c => !c.Args.StartsWith("Context cx, IEnumerable", StringComparison.Ordinal)).ToList();
        Assert.True(calls.Count >= 5, $"expected the receipt, issue, transfer, reversal and epoch call sites, found {calls.Count}");
        foreach (var (file, args) in calls)
            Assert.Matches(@",\s*(false|trackedItemsAccepted|request\.TrackedItemsAccepted),\s*ct$", args);
    }

    [Fact]
    public void The_epoch_paths_never_accept_tracked_items()
    {
        var epoch = File.ReadAllText(Path.Combine(CostingDir(), "InventoryCostingService.Epoch.cs"));
        Assert.DoesNotMatch(@"(?i)trackedAccepted\s*[:=]\s*true|,\s*true,\s*ct\)", epoch.Replace("ItemAsync(cx, itemId, true, false, ct)", ""));
        Assert.Equal(1, Regex.Matches(epoch, @"ItemAsync\(cx, itemId, true, false, ct\)").Count);
    }

    [Fact]
    public void Both_refusal_sites_of_the_default_refusal_remain_in_the_engine()
    {
        var service = File.ReadAllText(Path.Combine(CostingDir(), "InventoryCostingService.cs"));
        Assert.Equal(2, Regex.Matches(service, @"\.Tracked && !trackedAccepted\) throw new CostingException\(""tracked_item_not_supported_yet"", itemId\.ToString\(\)\)").Count);
    }

    [Fact]
    public void No_literal_true_opt_in_exists_anywhere_in_the_engine_files()
    {
        foreach (var (file, text) in EngineFiles())
        {
            Assert.DoesNotMatch(@"[Tt]rackedItemsAccepted\s*(:|=)\s*true", text);
            Assert.DoesNotMatch(@"trackedAccepted\s*(:|=)\s*true", text);
        }
    }
}
