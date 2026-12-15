using Hasm.Api.LocalWork;
using Xunit;

namespace Hasm.Api.Tests.Lw21;

/// <summary>LW-M21 M-D: the allocation write endpoints are inert (unmapped), the gate is closed by default and the route set is exactly the documented four.</summary>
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
    public void Program_does_not_map_or_register_the_allocation_write_endpoints()
    {
        var program = File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "Program.cs"));
        Assert.DoesNotContain("MapAllocationEndpoints", program);
        Assert.DoesNotContain("AddHasmAllocationWrites", program);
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
}
