using Hasm.Api.LocalWork;
using Xunit;

namespace Hasm.Api.Tests.Lw21;

/// <summary>LW-M21 M-D: the allocation write endpoints are mapped by Program.cs but stay closed (501), the gate is closed by default and the route set is exactly the documented four.</summary>
public sealed class AllocationEndpointsInertTests
{
    private static string Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Fact]
    public void Program_maps_and_registers_the_allocation_write_endpoints_only_with_the_closed_gate()
    {
        // CLOUD-NIGHT-FIN (FIN-02): wired by the lead's integration slot, fail closed: every route answers 501 allocation_writes_not_enabled while the gate is closed (pinned by FinanceWiringTests and the PostgreSQL FinanceWiringEndpointTests)
        var program = File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "Program.cs"));
        Assert.Contains("MapAllocationEndpoints", program);
        Assert.Contains("AddHasmAllocationWrites", program);
        Assert.DoesNotContain("FixedAllocationWriteGate", program);
        Assert.DoesNotContain("FixedAllocationApprovalAuthority", program);
    }

    [Fact]
    public void The_endpoint_file_declares_exactly_four_post_routes_and_no_other_verb()
    {
        var text = File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "LocalWork", "AllocationEndpoints.cs"));
        Assert.Equal(4, text.Split("g.MapPost(").Length - 1);
        Assert.DoesNotContain("g.MapGet(", text);
        Assert.DoesNotContain("g.MapPut(", text);
        Assert.DoesNotContain("g.MapDelete(", text);
        Assert.DoesNotContain("g.MapPatch(", text);
    }

    [Fact]
    public void The_setup_function_composes_the_closed_gate_by_default()
    {
        var text = File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "LocalWork", "AllocationEndpoints.cs"));
        Assert.Contains("TryAddSingleton<IAllocationWriteGate>(ClosedAllocationWriteGate.Instance)", text);
        Assert.DoesNotContain("FixedAllocationWriteGate", text);
        Assert.NotNull(typeof(AllocationWriteSetup));
    }

    [Fact]
    public void The_group_carries_the_canonical_id_filter_and_every_route_the_action_body_limit()
    {
        var text = File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "LocalWork", "AllocationEndpoints.cs"));
        Assert.Contains("g.AddEndpointFilter(StrictJson.CanonicalIdFilter)", text);   // Opus L-1, as the sibling write groups
        var routes = text.Split('\n').Where(l => l.Contains("g.MapPost(")).ToList();
        Assert.Equal(4, routes.Count);
        Assert.All(routes, l => Assert.Contains(".WithMetadata(Hasm.Api.Hosting.RequestLimits.Action)", l));
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("{6f9619ff-8b86-d011-b42d-00c04fc964ff}")]
    [InlineData("6f9619ff8b86d011b42d00c04fc964ff")]
    public async Task The_canonical_id_filter_rejects_a_non_canonical_id_and_the_action_limit_is_16_KiB(string id)
    {
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Request.RouteValues["id"] = id;
        var called = false;
        var result = await Hasm.Api.Company.StrictJson.CanonicalIdFilter(new Microsoft.AspNetCore.Http.DefaultEndpointFilterInvocationContext(http), _ => { called = true; return ValueTask.FromResult<object?>(null); });   // Opus L-1r: runtime check without mapping the routes
        Assert.False(called);
        Assert.NotNull(result);
        Assert.Equal(16 * 1024, Hasm.Api.Hosting.RequestLimits.Action.MaxRequestBodySize);
    }
}
