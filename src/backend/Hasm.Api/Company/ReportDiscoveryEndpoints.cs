using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Api.Company;

/// <summary>
/// GET /api/v1/company/reports/discovery: the read-only list of reports the caller may open in the session company (the ledger family and the registered B-1 families), each with its own export flag.
/// Authenticated session and company from the session only (never a parameter); no write, no audit, no-store. A caller without any grant gets an empty list (like <c>/reports/definitions</c>); the reports still enforce their own scope and export gates.
/// </summary>
public static class ReportDiscoveryEndpoints
{
    public static void MapReportDiscoveryEndpoints(this WebApplication app) =>
        app.MapGroup("/api/v1/company/reports").RequireAuthorization().MapGet("/discovery", Discover);

    private static async Task<IResult> Discover(HttpContext http, AccessService access, ReportDiscoveryService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        var list = await svc.DiscoverAsync(actor!.UserId, actor.CompanyId, http.RequestAborted);
        return Results.Json(new
        {
            reports = list.Select(x => new
            {
                family = x.Family, id = x.Definition.Id, titleAr = x.Definition.TitleAr, titleEn = x.Definition.TitleEn, canExport = x.CanExport, formats = x.Definition.Formats,
                parameters = x.Definition.Parameters.Select(p => new { name = p.Name, kind = p.Kind, required = p.Required, titleAr = p.TitleAr, titleEn = p.TitleEn }),
                columns = x.Definition.Columns.Select(c => new { key = c.Key, titleAr = c.TitleAr, titleEn = c.TitleEn, type = c.Type.ToString().ToLowerInvariant(), @default = c.Default }),
            }),
        });
    }
}
