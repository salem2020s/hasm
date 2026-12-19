using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// DATA-08 (T-RPT-004, T-QA-001): reconciles the LW-M14 delivery against the CURRENT head by reading the sources as text (the host project and the PostgreSQL project cannot be referenced from this project): the nine service registrations and eight
/// route groups of docs/evidence/lw-m14/WIRING-REQUEST.md exist exactly once and in the documented order, the 14 GET routes exist, and the 53 PostgreSQL facts in 18 classes are present in source and equal the expected-count registry of
/// .github/workflows/backend.yml (read only). This proves discovery and registry agreement; it does NOT execute a PostgreSQL fact.
/// </summary>
public sealed partial class Lw14ReconciliationScanTests
{
    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "src", "backend", "Hasm.Api", "Program.cs"))) d = d.Parent;
        Assert.NotNull(d);
        return d!.FullName;
    }

    private static string[] Active(string path) => [.. File.ReadAllLines(Path.Combine(Root(), path)).Select(l => l.TrimStart()).Where(l => !l.StartsWith("//", StringComparison.Ordinal))];

    private static readonly string[] Adds =
    [
        "AddHasmDocumentMovementReport", "AddHasmDailyTransactionReport", "AddHasmPrintSources", "AddHasmCommercialPrintSource", "AddHasmBankReconciliationReport", "AddHasmAllocationRead", "AddHasmTrackingReports", "AddHasmNumberingRegister", "AddHasmDocumentFlow",
    ];
    private static readonly string[] Maps =
    [
        "MapDocumentMovementEndpoints", "MapDailyTransactionEndpoints", "MapPrintStandardTemplateEndpoints", "MapBankReconciliationReportEndpoints", "MapAllocationReadEndpoints", "MapTrackingReportEndpoints", "MapNumberingRegisterEndpoints", "MapDocumentFlowEndpoints",
    ];

    private static int Line(string[] lines, string call) => Array.FindIndex(lines, l => l.Contains(call + "();", StringComparison.Ordinal));

    [Fact]
    public void Nine_registrations_and_eight_route_groups_are_present_exactly_once()
    {
        var lines = Active("src/backend/Hasm.Api/Program.cs");
        foreach (var c in Adds.Concat(Maps)) Assert.Equal(1, lines.Count(l => l.Contains(c + "();", StringComparison.Ordinal)));
    }

    [Fact]
    public void Registrations_follow_the_documented_prerequisite_order()
    {
        var p = Active("src/backend/Hasm.Api/Program.cs");
        int L(string c) { var i = Line(p, c); Assert.True(i >= 0, c); return i; }
        Assert.True(L("AddHasmPrintSources") > L("AddHasmPrintApi"));
        Assert.True(L("AddHasmCommercialPrintSource") > L("AddHasmPrintSources"));
        Assert.True(L("AddHasmBankReconciliationReport") > L("AddHasmBankReconciliationApi") && L("AddHasmBankReconciliationReport") > L("AddHasmCashAccounts"));
        Assert.True(L("AddHasmAllocationRead") > L("AddHasmReceivablesRead"));
        Assert.True(L("AddHasmTrackingReports") > L("AddHasmStockTracking"));
        Assert.True(L("AddHasmNumberingRegister") > L("AddHasmLedger"));
        Assert.True(L("AddHasmDocumentFlow") > L("AddHasmCommercial"));
        Assert.True(L("AddHasmDailyTransactionReport") > L("AddHasmDocumentMovementReport"));
        Assert.True(L("AddHasmDocumentMovementReport") > L("AddHasmCommercial"));
    }

    [Fact]
    public void Fourteen_get_routes_exist_with_their_documented_paths()
    {
        var expected = new Dictionary<string, int>
        {
            ["DocumentMovementEndpoints.cs"] = 1, ["DailyTransactionEndpoints.cs"] = 1, ["PrintStandardTemplateEndpoints.cs"] = 2, ["BankReconciliationReportEndpoints.cs"] = 1,
            ["AllocationReadEndpoints.cs"] = 3, ["TrackingReportEndpoints.cs"] = 3, ["NumberingRegisterEndpoints.cs"] = 2, ["DocumentFlowEndpoints.cs"] = 1,
        };
        var paths = new List<string>(); var keys = new List<string>();
        foreach (var (file, count) in expected)
        {
            var text = File.ReadAllText(Path.Combine(Root(), "src/backend/Hasm.Api/Company", file));
            var gets = MapGet().Matches(text);
            Assert.Equal(count, gets.Count);
            paths.AddRange(gets.Select(m => m.Groups[1].Value)); keys.AddRange(gets.Select(m => file + "|" + m.Groups[1].Value));
        }
        Assert.Equal(14, paths.Count);
        Assert.Equal(14, keys.Distinct(StringComparer.Ordinal).Count());
        foreach (var needle in new[] { "/summary", "/balances", "/expiry-register", "/trace", "/allocation-suggestion", "/allocations/{id}", "/documents/{documentId}/allocations", "/{documentType}/{paper}/{language}" })
            Assert.Contains(needle, paths);
    }

    [GeneratedRegex("MapGet\\(\"([^\"]*)\"")] private static partial Regex MapGet();

    private static readonly Dictionary<string, int> Facts = new()
    {
        ["DocumentMovementEndpointTests"] = 7, ["DocumentMovementIsolationTests"] = 2, ["DailyTransactionEndpointTests"] = 6, ["DailyTransactionIsolationTests"] = 2, ["PrintSourcesEndpointTests"] = 6, ["CommercialPrintSourceTests"] = 5,
        ["StandardTemplateEndpointTests"] = 2, ["ReconciliationReportEndpointTests"] = 3, ["ReconciliationReportIsolationTests"] = 1, ["AllocationReadEndpointTests"] = 5, ["AllocationReadIsolationTests"] = 1, ["TrackingReportEndpointTests"] = 5,
        ["TrackingReportIsolationTests"] = 1, ["NumberingRegisterEndpointTests"] = 2, ["NumberingRegisterIsolationTests"] = 1, ["DocumentFlowEndpointTests"] = 2, ["DocumentFlowIsolationTests"] = 1, ["Lw14RouteHardeningTests"] = 1,
    };

    private static Dictionary<string, int> DiscoverFacts()
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root(), "tests/integration/Hasm.Database.IntegrationTests/Lw14"), "*.cs"))
        {
            string? current = null;
            foreach (var line in File.ReadAllLines(file))
            {
                var c = ClassDecl().Match(line);
                if (c.Success) { current = c.Groups[1].Value; counts.TryAdd(current, 0); }
                if (current is not null && line.TrimStart().StartsWith("[PostgresFact", StringComparison.Ordinal)) counts[current]++;
            }
        }
        return counts.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    [GeneratedRegex(@"^\s*(?:public\s+|internal\s+)?(?:sealed\s+|abstract\s+)?class\s+(\w+)")] private static partial Regex ClassDecl();

    [Fact]
    public void The_53_facts_in_18_classes_are_discovered_in_source()
    {
        var found = DiscoverFacts();
        Assert.Equal(18, found.Count);
        Assert.Equal(53, found.Values.Sum());
        Assert.Equal(Facts.OrderBy(k => k.Key, StringComparer.Ordinal), found.OrderBy(k => k.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void The_expected_count_registry_agrees_with_source_for_every_lw14_class()
    {
        var yml = File.ReadAllText(Path.Combine(Root(), ".github/workflows/backend.yml"));
        foreach (var (cls, count) in Facts)
            Assert.Contains($"\"{cls}\": {count}", yml);
    }
}
