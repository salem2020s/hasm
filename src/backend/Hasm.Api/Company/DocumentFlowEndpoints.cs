using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Commercial.Flow;

namespace Hasm.Api.Company;

public static class DocumentFlowSetup
{
    /// <summary>Functions only (Cloud calls it after the commercial setup, which registers <see cref="DocumentLinkService"/> and <see cref="CommercialDocumentService"/>).</summary>
    public static IServiceCollection AddHasmDocumentFlow(this IServiceCollection services)
    {
        services.AddSingleton(sp => new DocumentFlowManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<DocumentLinkService>(), sp.GetRequiredService<CommercialDocumentService>()));
        return services;
    }
}

/// <summary>
/// GET /api/v1/company/commercial-documents/{id}/flow?depth= (Phase 3.13 document flow; contract docs/api-contracts/document-flow.md). READ ONLY. The root must be viewable by the rules of the document link reads (else 404); a node the caller may not view is returned hidden and
/// its edges are masked. Bounded (depth at most 8, 300 nodes, <c>truncated</c>). Company only from the session; <c>no-store</c>.
/// </summary>
public static class DocumentFlowEndpoints
{
    private static readonly string[] Allowed = ["depth"];

    public static void MapDocumentFlowEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/commercial-documents").RequireAuthorization();
        g.MapGet("/{id}/flow", Get);
    }

    private static async Task<IResult> Get(HttpContext http, AccessService access, DocumentFlowManagementService svc, string id)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAnywhereAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return Results.Json(new { error = "forbidden" }, statusCode: 403);
        if (Lw14Http.Unknown(http.Request, Allowed) is { } u) return Lw14Http.Bad(u);
        if (!Guid.TryParse(id, out var doc) || doc == Guid.Empty) return Lw14Http.Bad("id");
        var d = Lw14Http.One(http.Request, "depth", out var bad); if (bad) return Lw14Http.Bad("depth", "repeated");
        var depth = DocumentFlowManagementService.DefaultDepth;
        if (d is not null && (!int.TryParse(d, NumberStyles.None, CultureInfo.InvariantCulture, out depth) || depth > DocumentFlowBuilder.MaxDepthLimit)) return Lw14Http.Bad("depth", "out_of_range");
        var r = await svc.FlowAsync(actor.UserId, actor.CompanyId, doc, depth, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, f => new
        {
            rootId = f.RootId, maxDepth = f.MaxDepth, maxNodes = DocumentFlowBuilder.MaxNodes, truncated = f.Truncated, hiddenNodes = f.HiddenNodes,
            nodes = f.Nodes.Select(n => n.Hidden ? (object)new { hidden = true, depth = n.Depth }
                : new { hidden = false, depth = n.Depth, id = n.Id, docType = n.DocType, officialNumber = n.OfficialNumber, status = n.Status, documentDate = n.DocumentDate is { } dd ? Lw14Http.Day(dd) : null, partyId = n.PartyId }),
            edges = f.Edges.Select(e => e.Masked ? (object)new { hidden = true, visibleId = e.VisibleId }
                : new { hidden = false, kind = e.Kind, fromId = e.FromId, fromLineNo = e.FromLine, toId = e.ToId, toLineNo = e.ToLine, quantity = Lw14Http.Dec(e.Quantity!.Value) }),
        });
    }
}
