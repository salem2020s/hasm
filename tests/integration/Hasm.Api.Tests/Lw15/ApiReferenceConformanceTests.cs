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
        if (!Directory.Exists(baseDir)) return rows;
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
