using Hasm.Infrastructure.Access;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace Hasm.Api.Tests;

/// <summary>
/// LW-M15 conformance of docs/api-reference against the real code. The route rows of docs/api-reference/&lt;module&gt;/*.md must name routes
/// that exist in the real EndpointDataSource (no database needed), must not repeat, and must cite only permission codes of the catalog.
/// The coverage test never fails on undocumented routes: it prints the counts (copied into COVERAGE.md).
/// </summary>
public class ApiReferenceConformanceTests(WebApplicationFactory<Program> factory, ITestOutputHelper output) : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly string[] AllMethods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    /// <summary>Module sub-folders only: README, CONVENTIONS, TEMPLATE and the catalogs at the top level carry no route rows.</summary>
    private static IReadOnlyList<ReferenceDocParser.RouteRow> DocumentedRows()
    {
        var root = RepoRoot();
        var baseDir = Path.Combine(root, "docs", "api-reference");
        var rows = new List<ReferenceDocParser.RouteRow>();
        if (!Directory.Exists(baseDir)) throw new InvalidOperationException($"docs/api-reference is missing ({baseDir}): the conformance tests must not pass with nothing to check");   // Opus L-9
        foreach (var dir in Directory.GetDirectories(baseDir))
            foreach (var file in Directory.GetFiles(dir, "*.md", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                rows.AddRange(ReferenceDocParser.Parse(Path.GetRelativePath(root, file).Replace('\\', '/'), File.ReadAllText(file)));
        return rows;
    }

    private HashSet<string> RealRoutes() =>
        factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? AllMethods)
                .Select(m => $"{m.ToUpperInvariant()} {ReferenceDocParser.Normalise(e.RoutePattern.RawText ?? "")}"))
            .ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void Every_documented_route_exists_in_the_real_endpoint_table()
    {
        var real = RealRoutes();
        var missing = DocumentedRows().Where(r => !real.Contains(r.Key)).Select(r => $"{r.File}:{r.Line} {r.Key}").ToList();
        Assert.True(missing.Count == 0, "Documented routes that are not mapped (fix the document row):\n" + string.Join("\n", missing));
    }

    [Fact]
    public void No_route_is_documented_twice()
    {
        var dups = ReferenceDocParser.Duplicates(DocumentedRows());
        Assert.True(dups.Count == 0, "Routes documented more than once:\n" + string.Join("\n", dups));
    }

    [Fact]
    public void Every_documented_permission_code_exists_in_the_catalog()
    {
        var codes = PermissionCatalog.Default.All.Select(p => p.Code).ToHashSet(StringComparer.Ordinal);
        var unknown = DocumentedRows().SelectMany(r => r.Permissions.Where(c => !codes.Contains(c)).Select(c => $"{r.File}:{r.Line} {c}")).ToList();
        Assert.True(unknown.Count == 0, "Permission codes not in PermissionCatalog (a code that is not a permission must not be written as one):\n" + string.Join("\n", unknown));
    }

    private static readonly System.Text.RegularExpressions.Regex Literal = new(@"""(company\.[a-z0-9_.]+)""", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly System.Text.RegularExpressions.Regex ConstRef = new(@"Codes\.([A-Za-z0-9_]+)", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly System.Text.RegularExpressions.Regex Gate = new(@"if\s*\(.*(IsAllowedAsync|HoldsAsync|HoldsExportAsync|\.Has\(|RequireAsync|IsForbidden|CanView)", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly System.Text.RegularExpressions.Regex MethodStart = new(@"^    (?:\[[^\]]*\]\s*)?(?:public|private|internal|protected)\s", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Text of the named method of the endpoint class (from its declaration to the next member at class level); null when the source cannot be located.</summary>
    private static string? HandlerSource(string root, Type declaring, string method)
    {
        var simple = declaring.Name;
        var apiDir = Path.Combine(root, "src", "backend", "Hasm.Api");
        var file = Directory.GetFiles(apiDir, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.Combine("bin", ""), StringComparison.Ordinal) && !f.Contains(Path.Combine("obj", ""), StringComparison.Ordinal))
            .FirstOrDefault(f => File.ReadAllText(f).Contains($"class {simple}", StringComparison.Ordinal));
        if (file is null) return null;
        var lines = File.ReadAllLines(file);
        var start = Array.FindIndex(lines, l => MethodStart.IsMatch(l) && l.Contains($" {method}(", StringComparison.Ordinal));
        if (start < 0) return null;
        var end = start + 1;
        while (end < lines.Length && !MethodStart.IsMatch(lines[end])) end++;
        return string.Join('\n', lines[start..end]);
    }

    [Fact]
    public void The_permission_documented_for_a_route_is_the_one_its_handler_references_when_the_handler_names_a_code_directly()
    {
        var root = RepoRoot();
        var constants = typeof(PermissionCatalog.Codes).GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(string)).ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!, StringComparer.Ordinal);
        var all = RealRouteHandlers();
        var checkedRoutes = 0; var delegated = 0; var unlocated = 0;
        var wrong = new List<string>();
        foreach (var row in DocumentedRows().Where(r => r.Permissions.Count > 0))
        {
            if (!all.TryGetValue(row.Key, out var m) || m.DeclaringType is null || m.Name.Contains('<', StringComparison.Ordinal)) { unlocated++; continue; }
            var src = HandlerSource(root, m.DeclaringType, m.Name);
            if (src is null) { unlocated++; continue; }
            // only lines that CHECK a permission count (a handler may also list codes to compute capability flags for the response)
            src = string.Join('\n', src.Split('\n').Where(l => Gate.IsMatch(l)));
            var direct = Literal.Matches(src).Select(x => x.Groups[1].Value).Concat(ConstRef.Matches(src).Select(x => constants.GetValueOrDefault(x.Groups[1].Value)).OfType<string>()).ToHashSet(StringComparer.Ordinal);
            if (direct.Count == 0) { delegated++; continue; }   // the permission is enforced in the service layer: not checkable from the handler text
            checkedRoutes++;
            var missing = row.Permissions.Where(p => !direct.Contains(p)).ToList();
            if (missing.Count > 0) wrong.Add($"{row.File}:{row.Line} {row.Key} documents [{string.Join(", ", missing)}] but the handler {m.DeclaringType.Name}.{m.Name} names [{string.Join(", ", direct.OrderBy(x => x, StringComparer.Ordinal))}]");
        }
        output.WriteLine($"ENFORCEMENT checked={checkedRoutes} delegated_to_service={delegated} handler_not_located={unlocated}");
        Assert.True(wrong.Count == 0, "Documented permission differs from the code the handler names directly:\n" + string.Join("\n", wrong));
        Assert.True(checkedRoutes > 0);
    }

    private Dictionary<string, System.Reflection.MethodInfo> RealRouteHandlers()
    {
        var d = new Dictionary<string, System.Reflection.MethodInfo>(StringComparer.Ordinal);
        foreach (var e in factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>())
        {
            var mi = e.Metadata.GetMetadata<System.Reflection.MethodInfo>();
            if (mi is null) continue;
            foreach (var m in e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? AllMethods) d[$"{m.ToUpperInvariant()} {ReferenceDocParser.Normalise(e.RoutePattern.RawText ?? "")}"] = mi;
        }
        return d;
    }

    [Fact]
    public void A_deliberately_wrong_row_is_rejected_and_an_unmapped_route_is_detected()
    {
        const string bad = "| GET | no-slash | - | - | - | - |\n";
        Assert.Throws<ReferenceDocFormatException>(() => ReferenceDocParser.Parse("fixture.md", bad));
        var fake = ReferenceDocParser.Parse("fixture.md", "| GET | /api/v1/this-route-does-not-exist | - | - | - | - |\n");
        Assert.DoesNotContain(fake[0].Key, RealRoutes());
    }

    [Fact]
    public void Report_only_coverage_counts()
    {
        var real = RealRoutes().Where(k => k.Contains(" /api/", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var documented = DocumentedRows().Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
        var root = RepoRoot();
        var contractsText = string.Concat(Directory.GetFiles(Path.Combine(root, "docs", "api-contracts"), "*.md").Select(File.ReadAllText));
        var coveredByContract = real.Where(k => !documented.Contains(k) && contractsText.Contains(k[(k.IndexOf(' ') + 1)..], StringComparison.OrdinalIgnoreCase)).ToList();
        var undocumented = real.Where(k => !documented.Contains(k) && !coveredByContract.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        output.WriteLine($"COVERAGE real_api_routes={real.Count} documented_in_reference={real.Count(documented.Contains)} covered_by_contract_only={coveredByContract.Count} undocumented={undocumented.Count}");
        foreach (var g in undocumented.GroupBy(k => string.Join('/', k[(k.IndexOf(' ') + 1)..].Split('/', StringSplitOptions.RemoveEmptyEntries).Take(3))).OrderBy(g => g.Key, StringComparer.Ordinal))
            output.WriteLine($"UNDOCUMENTED {g.Key} {g.Count()}");
        Assert.True(real.Count > 100);
    }
}
