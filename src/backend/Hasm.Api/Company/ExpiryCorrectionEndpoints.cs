using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Company;

/// <summary>
/// /api/v1/company/stock-tracking/expiry-corrections (Phase 3.8C S3b wiring; D-256 CQ-5/CQ-17, D-483; contract <c>docs/api-contracts/expiry-correction.md</c>): the ONE privileged, reasoned, audited way an expiry date of a lot or serial changes
/// (a new append-only correction row; the registers never change). The company comes ONLY from the server-side session; both calls need the company-wide, privileged <c>company.stockexpiry.correct</c> (in NO preset role), checked by
/// <see cref="ExpiryCorrectionManagementService"/> before anything else. Nothing here posts or touches a cost: a correction is tracking evidence and an audit event only. Both clients use exactly these endpoints.
/// </summary>
public static class ExpiryCorrectionEndpoints
{
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => 4 * 1024; }

    /// <summary>The wire body: exactly one of <c>lotCode</c> or <c>serial</c>; <c>expectedExpiry</c> (optional) is the effective date the caller saw (a stale view is refused).</summary>
    public sealed record CorrectionBody(Guid? ItemId, string? LotCode, string? Serial, DateOnly? NewExpiry, string? Reason, DateOnly? ExpectedExpiry);

    public static void MapExpiryCorrectionEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/stock-tracking/expiry-corrections").RequireAuthorization();
        g.MapPost("/", Correct).WithMetadata(new BodyLimit());
        g.MapGet("/", List);
    }

    private static object Json(ExpiryCorrectionView v) => new
    {
        id = v.Id, seq = v.Seq, itemId = v.ItemId, itemCode = v.ItemCode, lotCode = v.LotCode, serial = v.Serial,
        oldExpiry = v.OldExpiry.ToString("yyyy-MM-dd"), newExpiry = v.NewExpiry.ToString("yyyy-MM-dd"), reason = v.Reason, correctedBy = v.CorrectedBy, createdAtUtc = v.CreatedAtUtc,
    };

    private static async Task<IResult> Correct(CorrectionBody? body, HttpContext http, AccessService access, ExpiryCorrectionManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var input = body is null ? null : new ExpiryCorrectionInput(body.ItemId, body.LotCode, body.Serial, body.NewExpiry, body.Reason, body.ExpectedExpiry);
        var r = await svc.CorrectAsync(actor!.UserId, actor.CompanyId, input, http.RequestAborted);
        return r.IsOk ? Results.Json(Json(r.Value!), statusCode: StatusCodes.Status201Created) : CompanyConfigurationEndpoints.Map(r, Json);
    }

    private static async Task<IResult> List(HttpContext http, AccessService access, ExpiryCorrectionManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var q = http.Request.Query;
        Guid? item = null;
        if (!string.IsNullOrEmpty(q["itemId"]))
        {
            if (!Guid.TryParse(q["itemId"], out var g) || g == Guid.Empty) return Results.Json(new { error = "validation_failed", fields = new[] { new { field = "itemId", code = "invalid_value" } } }, statusCode: 400);
            item = g;
        }
        return CompanyConfigurationEndpoints.Map(await svc.ListAsync(actor!.UserId, actor.CompanyId, item, q["lotCode"], q["serial"], http.RequestAborted), list => new { items = list.Select(Json) });
    }
}
