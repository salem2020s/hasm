namespace Hasm.Infrastructure.Commercial.Flow;

/// <summary>What the builder needs to know about a node. <see cref="Visible"/> is the caller's right to see it; an invisible node's other fields are NEVER copied into the answer.</summary>
public sealed record FlowNodeInfo(Guid Id, string DocType, string? OfficialNumber, string Status, DateOnly DocumentDate, Guid PartyId, bool Visible);

/// <summary>A node of the flow. A hidden node carries nothing but <see cref="Hidden"/> and its depth (no id, type, number, party or amount).</summary>
public sealed record FlowNode(Guid? Id, string? DocType, string? OfficialNumber, string? Status, DateOnly? DocumentDate, Guid? PartyId, int Depth, bool Hidden);

/// <summary>An edge. An edge with a hidden endpoint is MASKED: no kind, quantity, line numbers or hidden id, only the visible endpoint and the fact that a link exists.</summary>
public sealed record FlowEdge(Guid? FromId, int? FromLine, Guid? ToId, int? ToLine, string? Kind, decimal? Quantity, Guid? VisibleId, bool Masked);

public sealed record DocumentFlow(Guid RootId, int MaxDepth, IReadOnlyList<FlowNode> Nodes, IReadOnlyList<FlowEdge> Edges, bool Truncated, int HiddenNodes);

/// <summary>
/// The connected chain of one commercial document through the existing links (order, delivery, invoice, return, amendment), breadth first with HARD bounds (depth <see cref="MaxDepthLimit"/>, <see cref="MaxNodes"/> nodes; <c>Truncated</c> when a bound
/// stopped the walk), cycle safe and deterministic (neighbours in link id order, results ordered). A node the caller may not view is not expanded: its own links stay unseen. Pure over two delegates so the bounds and the masking are testable without a database.
/// </summary>
public static class DocumentFlowBuilder
{
    public const int MaxDepthLimit = 8, MaxNodes = 300;

    public static async Task<DocumentFlow> BuildAsync(FlowNodeInfo root, int maxDepth, Func<Guid, Task<IReadOnlyList<DocumentLinkView>>> linksOf, Func<Guid, Task<FlowNodeInfo?>> load)
    {
        maxDepth = Math.Clamp(maxDepth, 0, MaxDepthLimit);
        var seen = new Dictionary<Guid, (FlowNodeInfo? Info, int Depth)> { [root.Id] = (root, 0) };
        var order = new List<Guid> { root.Id };
        var queue = new Queue<Guid>(); queue.Enqueue(root.Id);
        var edges = new Dictionary<Guid, DocumentLinkView>();
        var truncated = false;
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            var (_, depth) = seen[id];
            foreach (var l in (await linksOf(id)).OrderBy(x => x.Id))
            {
                var other = l.FromDocumentId == id ? l.ToDocumentId : l.FromDocumentId;
                if (other == id) continue;
                if (!seen.ContainsKey(other))
                {
                    if (depth >= maxDepth || seen.Count >= MaxNodes) { truncated = true; continue; }
                    var info = await load(other);
                    seen[other] = (info is { Visible: true } ? info : null, depth + 1);
                    order.Add(other);
                    if (seen[other].Info is not null) queue.Enqueue(other);
                }
                edges[l.Id] = l;
            }
        }
        var nodes = order.Select(i => seen[i] is ({ } info, var d)
                ? new FlowNode(info.Id, info.DocType, info.OfficialNumber, info.Status, info.DocumentDate, info.PartyId, d, false)
                : new FlowNode(null, null, null, null, null, null, seen[i].Depth, true))
            .OrderBy(n => n.Depth).ThenBy(n => n.Hidden).ThenBy(n => n.DocumentDate).ThenBy(n => n.OfficialNumber, StringComparer.Ordinal).ThenBy(n => n.Id).ToList();
        var result = new List<FlowEdge>();
        foreach (var l in edges.Values.OrderBy(e => e.FromDocumentId).ThenBy(e => e.FromLineNo).ThenBy(e => e.ToDocumentId).ThenBy(e => e.ToLineNo).ThenBy(e => e.Kind))
        {
            var fromHidden = seen[l.FromDocumentId].Info is null; var toHidden = seen[l.ToDocumentId].Info is null;
            if (fromHidden || toHidden) result.Add(new FlowEdge(null, null, null, null, null, null, fromHidden ? l.ToDocumentId : l.FromDocumentId, true));
            else result.Add(new FlowEdge(l.FromDocumentId, l.FromLineNo, l.ToDocumentId, l.ToLineNo, l.Kind.ToString().ToLowerInvariant(), l.Quantity, null, false));
        }
        result = [.. result.Where(e => !e.Masked).Concat(result.Where(e => e.Masked).OrderBy(e => e.VisibleId))];
        return new DocumentFlow(root.Id, maxDepth, nodes, result, truncated, nodes.Count(n => n.Hidden));
    }
}
