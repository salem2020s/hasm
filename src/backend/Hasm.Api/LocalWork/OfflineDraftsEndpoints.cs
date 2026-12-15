using Hasm.Api.Access;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.OfflineDrafts;

namespace Hasm.Api.LocalWork;

/// <summary>
/// LB-3 S0 (inert, UNMAPPED: Cloud wires it, see docs/evidence/lb-3/REQUEST-001-wiring.md): GET /api/v1/company/drafts/eligible-types and POST /api/v1/company/drafts/validate (docs/api-contracts/offline-drafts.md).
/// Order of checks as the other company endpoints: 401, 409 company_not_selected, then the service (403 forbidden before any state is read). The validate route PERSISTS NOTHING. No new permission code.
/// </summary>
public static class OfflineDraftsEndpoints
{
    public const string EligibleTypesRoute = "/api/v1/company/drafts/eligible-types";
    public const string ValidateRoute = "/api/v1/company/drafts/validate";

    public static void MapOfflineDraftsEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/drafts").RequireAuthorization();
        g.MapGet("/eligible-types", EligibleTypes);
        g.MapPost("/validate", Validate).WithMetadata(new BodyLimit());   // the same 1 MiB as the commercial create (a draft may carry up to 5000 lines)
    }

    private sealed class BodyLimit : Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata { public long? MaxRequestBodySize => 1024 * 1024; }

    private static async Task<IResult> EligibleTypes(HttpContext http, AccessService access, OfflineDraftService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        var r = await svc.EligibleTypesAsync(actor!.UserId, actor.CompanyId, http.RequestAborted);
        return r.IsOk ? Results.Json(new { types = r.Value }) : CompanyConfigurationEndpoints.Error(403, OfflineDraftCodes.Forbidden);
    }

    private static async Task<IResult> Validate(HttpContext http, AccessService access, OfflineDraftService svc, OfflineDraftRequest? body)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        var v = await svc.ValidateAsync(actor!.UserId, actor.CompanyId, body, http.RequestAborted);
        return v.Code switch
        {
            OfflineDraftCodes.Forbidden => CompanyConfigurationEndpoints.Error(403, OfflineDraftCodes.Forbidden),
            OfflineDraftCodes.InvalidRequest or OfflineDraftCodes.TypeNotEligible or OfflineDraftCodes.SourcesUnsupported => Results.Json(new { error = v.Code, fields = v.Fields }, statusCode: 400),
            OfflineDraftCodes.NotFound => Results.Json(new { error = v.Code }, statusCode: 404),
            OfflineDraftCodes.Conflict => Results.Json(new { error = v.Code, fields = v.Fields, currentRevision = v.CurrentRevision }, statusCode: 409),
            OfflineDraftCodes.NeedsReview or OfflineDraftCodes.LicenseReadOnly => Results.Json(new { error = v.Code, fields = v.Fields }, statusCode: 409),
            _ => Results.Json(new { accepted = v.Accepted, code = v.Code, replayOfDocumentId = v.ReplayOfDocumentId }),
        };
    }
}
