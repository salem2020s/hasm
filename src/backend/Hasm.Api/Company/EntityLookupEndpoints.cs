using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Lookup;

namespace Hasm.Api.Company;

/// <summary>Registration of the N-4 entity lookup. INERT: nothing calls it yet (the wiring in Program.cs, the endpoint permission matrix row and the route inventory are a lead follow-up, see the N-4 report).</summary>
public static class EntityLookupSetup
{
    public static IServiceCollection AddHasmEntityLookup(this IServiceCollection services)
    {
        services.AddSingleton<IEntityLookupStore>(sp => new PostgresEntityLookupStore(sp.GetRequiredService<CompanyDatabaseResolver>()));
        services.AddSingleton<IEntityLookupPermissions>(sp => new AccessEntityLookupPermissions(sp.GetRequiredService<AccessService>()));
        services.AddSingleton(sp => new EntityLookupService(sp.GetRequiredService<IEntityLookupPermissions>(), sp.GetRequiredService<IEntityLookupStore>()));
        return services;
    }
}

/// <summary>
/// GET /api/v1/company/lookup/{kind}?q=&amp;limit=&amp;cursor=&amp;scope=&amp;lang= and GET /api/v1/company/lookup/{kind}/labels?ids=&amp;scope=&amp;lang= (N-4; contract docs/review-records/n4-entity-lookup-report-2026-12-15.md). READ-ONLY; the company comes only from the session;
/// authorization lives in <see cref="EntityLookupService"/> and runs inside the query; every refusal is the same 403 <c>forbidden</c>; <c>no-store</c>. NOT MAPPED until the lead wires it.
/// </summary>
public static class EntityLookupEndpoints
{
    private static readonly string[] SearchAllowed = ["q", "limit", "cursor", "scope", "lang"];
    private static readonly string[] LabelsAllowed = ["ids", "scope", "lang"];

    public static void MapEntityLookupEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/lookup").RequireAuthorization();
        g.MapGet("/{kind}", Search);
        g.MapGet("/{kind}/labels", Labels);
    }

    private static async Task<IResult> Search(string kind, HttpContext http, AccessService access, EntityLookupService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        var req = http.Request;
        // transport-shape errors (unknown or repeated parameter, non-numeric limit) do not depend on the kind or the caller; every judgement of kind, scope, permission and text happens in the service, refusal first
        if (Lw14Http.Unknown(req, SearchAllowed) is { } u) return Lw14Http.Bad(u);
        var v = new string?[SearchAllowed.Length];
        for (var i = 0; i < SearchAllowed.Length; i++) { v[i] = Lw14Http.One(req, SearchAllowed[i], out var bad); if (bad) return Lw14Http.Bad(SearchAllowed[i], "repeated"); }
        int? limit = null;
        if (v[1] is not null) { if (!int.TryParse(v[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var l)) return Lw14Http.Bad("limit"); limit = l; }
        var r = await svc.SearchAsync(actor!.UserId, actor.CompanyId, new EntityLookupRequest(kind, v[0], limit, v[2], v[3], v[4]), http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, p => new { items = p.Items.Select(o => new { id = o.Id, label = o.Label }).ToList(), nextCursor = p.NextCursor, scope = p.Scope });
    }

    private static async Task<IResult> Labels(string kind, HttpContext http, AccessService access, EntityLookupService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        var req = http.Request;
        if (Lw14Http.Unknown(req, LabelsAllowed) is { } u) return Lw14Http.Bad(u);
        var scope = Lw14Http.One(req, "scope", out var b1); if (b1) return Lw14Http.Bad("scope", "repeated");
        var lang = Lw14Http.One(req, "lang", out var b2); if (b2) return Lw14Http.Bad("lang", "repeated");
        if (!Lw14Http.TryGuids(req.Query["ids"], Hasm.Infrastructure.CompanyConfiguration.ListPaging.MaxIds, out var ids)) return Lw14Http.Bad("ids");
        var r = await svc.LabelsAsync(actor!.UserId, actor.CompanyId, kind, ids, lang, scope, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, labels => new { labels = labels.Select(p => new { id = p.Key, label = p.Value }).OrderBy(x => x.id).ToList() });
    }
}
