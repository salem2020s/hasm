using Hasm.Api.Auth;
using Hasm.Api.Company;
using Hasm.Infrastructure.CompanySelection;
using Hasm.Infrastructure.Identity;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Licensing;

/// <summary>
/// Q-L42 (D-595 option A, D-677): /api/v1/admin/license/company-selection. Installation administrators only (the existing identity-administrator policy; `system.license.manage` is not a catalogue permission and none is invented here).
/// GET reads the limit, the companies, which are writable and whether a selection is required (ETag = revision). PUT records the customer's EXPLICIT selection: `{companyIds, confirmed:true}` with If-Match (the revision read) and an
/// Idempotency-Key; it needs a fresh second-factor proof where MFA applies (step-up). INERT: the routes answer 503 `company_selection_unavailable` until a host registers <see cref="ICompanySelectionApi"/>, which nothing does
/// (licensing activation stays closed, D-569). Nothing is ever selected automatically.
/// </summary>
public static class CompanySelectionEndpoints
{
    private const long MaxBodyBytes = 16 * 1024;
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => MaxBodyBytes; }

    public sealed record SelectionBody(List<Guid>? CompanyIds, bool Confirmed);

    public static void MapCompanySelectionEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/admin/license/company-selection").RequireAuthorization(AuthDefaults.AdministratorPolicy, AuthDefaults.AuthenticatedPolicy);
        g.MapGet("", Read);
        g.MapPut("", Put).RequireAuthorization(AuthDefaults.AuthenticatedFreshPolicy).WithMetadata(new BodyLimit());
    }

    private static IResult Error(int status, string code) => Results.Json(new { error = code }, statusCode: status);

    private static async Task<IResult> Read(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (http.RequestServices.GetService<ICompanySelectionApi>() is not { } api) return Error(503, CompanySelectionService.Unavailable);
        return Map(http, await api.GetAsync(http.RequestAborted));
    }

    private static async Task<IResult> Put(SelectionBody? body, HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (http.RequestServices.GetService<ICompanySelectionApi>() is not { } api) return Error(503, CompanySelectionService.Unavailable);
        if (http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession actor) return Error(401, "unauthenticated");
        if (body is null) return Error(400, "invalid_request");
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return Error(400, "invalid_request");
        var key = http.Request.Headers["Idempotency-Key"].ToString();
        return Map(http, await api.SetAsync(actor.UserId, new SetCompanySelectionRequest(body.CompanyIds, body.Confirmed, key, expected), http.RequestAborted));
    }

    private static IResult Map(HttpContext http, CompanySelectionResult r)
    {
        if (r.Ok && r.View is { } v)
        {
            http.Response.Headers.ETag = $"\"{v.Revision}\"";
            return Results.Json(Body(v));
        }
        var status = r.Outcome switch
        {
            WritableSelectionOutcome.Unavailable => 503,
            WritableSelectionOutcome.Forbidden => 403,
            WritableSelectionOutcome.ConfirmationRequired or WritableSelectionOutcome.KeyInvalid or WritableSelectionOutcome.SelectionInvalid => 400,
            WritableSelectionOutcome.PreconditionRequired => 428,
            _ => 409,   // not required, revision conflict, key reused
        };
        if (r.View is { } cur) http.Response.Headers.ETag = $"\"{cur.Revision}\"";
        return Error(status, r.Code ?? "invalid_request");
    }

    private static object Body(CompanySelectionView v) => new
    {
        state = v.State, selectionRequired = v.SelectionRequired, limit = v.Limit, existing = v.Existing, revision = v.Revision, selectedBy = v.SelectedBy, selectedAtUtc = v.SelectedAtUtc,
        companies = v.Companies.Select(c => new { id = c.Id, writable = c.Writable }),
    };
}
