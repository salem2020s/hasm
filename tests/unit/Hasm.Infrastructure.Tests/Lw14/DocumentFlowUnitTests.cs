using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Commercial.Flow;

namespace Hasm.Infrastructure.Tests.Lw14;

/// <summary>LW-M14 M-I: bounds, cycle safety, determinism and masking of the flow builder over stub graphs (no database).</summary>
public class DocumentFlowUnitTests
{
    private static Guid G(int n) => new($"00000000-0000-0000-0000-{n:D12}");
    private static DocumentLinkView L(int id, int from, int to, CommercialLinkKind kind = CommercialLinkKind.Fulfils, decimal q = 1m) =>
        new(G(1000 + id), G(from), 1, G(to), 1, kind, q, Guid.Empty, default);

    private static Task<DocumentFlow> Build(int root, int depth, IReadOnlyList<DocumentLinkView> graph, Func<int, bool>? visible = null)
    {
        visible ??= _ => true;
        FlowNodeInfo Info(int n) => new(G(n), "t", $"N{n:D4}", "approved", new DateOnly(2026, 1, 1), G(9000), visible(n));
        return DocumentFlowBuilder.BuildAsync(Info(root), depth,
            id => Task.FromResult<IReadOnlyList<DocumentLinkView>>([.. graph.Where(l => l.FromDocumentId == id || l.ToDocumentId == id)]),
            id => Task.FromResult<FlowNodeInfo?>(Info(int.Parse(id.ToString()[^12..]))));
    }

    [Fact]
    public async Task A_chain_is_walked_in_both_directions_and_the_result_does_not_depend_on_the_link_order()
    {
        var graph = new[] { L(1, 1, 2), L(2, 2, 3, CommercialLinkKind.Invoices), L(3, 3, 4, CommercialLinkKind.Returns) };
        var a = await Build(3, 8, graph);
        var b = await Build(3, 8, [.. graph.Reverse()]);
        Assert.Equal([G(3), G(2), G(4), G(1)], a.Nodes.Select(n => n.Id!.Value));   // depth, then number
        Assert.Equal(["fulfils", "invoices", "returns"], a.Edges.Select(e => e.Kind));
        Assert.False(a.Truncated);
        Assert.Equal(a.Nodes.Select(n => n.Id), b.Nodes.Select(n => n.Id));
        Assert.Equal(a.Edges, b.Edges);
    }

    [Fact]
    public async Task Cycles_terminate_and_the_depth_bound_truncates_and_says_so()
    {
        var cycle = new[] { L(1, 1, 2), L(2, 2, 3), L(3, 3, 1, CommercialLinkKind.Amends) };
        var c = await Build(1, 8, cycle);
        Assert.Equal(3, c.Nodes.Count); Assert.Equal(3, c.Edges.Count); Assert.False(c.Truncated);
        var chain = Enumerable.Range(1, 12).Select(i => L(i, i, i + 1)).ToList();
        var cut = await Build(1, 3, chain);
        Assert.Equal(4, cut.Nodes.Count); Assert.True(cut.Truncated); Assert.Equal(3, cut.Edges.Count);
        Assert.Equal(1, (await Build(1, 0, chain)).Nodes.Count);
        Assert.Equal(9, (await Build(1, 8, chain)).Nodes.Count);      // depth is clamped to 8 even when more is asked
        Assert.Equal(8, (await Build(1, 99, chain)).MaxDepth);
    }

    [Fact]
    public async Task The_node_cap_stops_a_wide_graph_with_the_truncated_flag()
    {
        var star = Enumerable.Range(2, 400).Select(i => L(i, 1, i)).ToList();
        var f = await Build(1, 8, star);
        Assert.Equal(DocumentFlowBuilder.MaxNodes, f.Nodes.Count);
        Assert.True(f.Truncated);
        Assert.Equal(DocumentFlowBuilder.MaxNodes - 1, f.Edges.Count);
        Assert.Equal(f.Nodes.Select(n => n.Id), (await Build(1, 8, star)).Nodes.Select(n => n.Id));
    }

    [Fact]
    public async Task A_hidden_node_has_no_identity_is_not_expanded_and_its_edge_carries_only_the_visible_endpoint()
    {
        // 1 -> 2 (hidden) -> 3: the walk must stop at 2, never revealing 3 through it
        var graph = new[] { L(1, 1, 2, CommercialLinkKind.Invoices, 7m), L(2, 2, 3), L(3, 1, 4) };
        var f = await Build(1, 8, graph, n => n != 2);
        Assert.Equal(1, f.HiddenNodes);
        var hidden = Assert.Single(f.Nodes, n => n.Hidden);
        Assert.Null(hidden.Id); Assert.Null(hidden.DocType); Assert.Null(hidden.OfficialNumber); Assert.Null(hidden.PartyId); Assert.Null(hidden.DocumentDate); Assert.Null(hidden.Status);
        Assert.DoesNotContain(f.Nodes, n => n.Id == G(2) || n.Id == G(3));
        var masked = Assert.Single(f.Edges, e => e.Masked);
        Assert.Equal(G(1), masked.VisibleId);
        Assert.Null(masked.Kind); Assert.Null(masked.Quantity); Assert.Null(masked.FromId); Assert.Null(masked.ToId); Assert.Null(masked.FromLine); Assert.Null(masked.ToLine);
        var open = Assert.Single(f.Edges, e => !e.Masked);
        Assert.Equal((G(1), G(4), "fulfils"), (open.FromId, open.ToId, open.Kind));
        Assert.Equal(2, f.Nodes.Count(n => !n.Hidden));
        // a hidden node on the incoming side masks the same way
        var inbound = await Build(1, 8, [L(1, 2, 1)], n => n != 2);
        Assert.Equal(G(1), Assert.Single(inbound.Edges).VisibleId);
    }
}
