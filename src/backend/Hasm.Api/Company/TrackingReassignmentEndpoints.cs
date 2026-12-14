using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Company;

/// <summary>
/// /api/v1/company/stock-tracking/reassignments (Phase 3.8C S4b wiring; D-485 = OQ-7 option (a); contract <c>docs/api-contracts/tracking-reassignment.md</c>): the HTTP surface of the tracking reassignment document, a QUANTITY-ONLY
/// document that moves quantity between two lots of one item in one warehouse (no cost entry, no journal, no cost effect). The company comes ONLY from the server-side session; every call is authorized inside
/// <see cref="TrackingReassignmentManagementService"/> with the company-wide, privileged <c>company.stockreassignment.*</c> permissions (in NO preset role): view for the reads, create for create, edit and cancel, submit for submit,
/// approve for approve (which also posts) and reject. Maker-checker is the service's rule (the approver must differ from creator, last editor and submitter) and is not repeated or relaxed here. Create, edit, submit and approve
/// stay refused with <c>409 reassignment_tracking_not_active</c> while the per-company tracked-posting gate is OFF (its default; nothing in this API switches it). State changes carry <c>If-Match</c> (the document revision);
/// responses are <c>no-store</c> and state changes pass the anti-CSRF middleware. Both clients use exactly these endpoints.
/// </summary>
public static class TrackingReassignmentEndpoints
{
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => 4 * 1024; }
    private sealed class CreateLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => 64 * 1024; }

    public sealed record LineBody(Guid? ItemId, string? FromLot, string? ToLot, decimal? Quantity);
    public sealed record CreateBody(Guid? WarehouseId, DateOnly? DocumentDate, string? Reference, string? Reason, List<LineBody>? Lines);
    public sealed record EditBody(string? Reference, string? Reason);
    public sealed record ReasonBody(string? Reason);
    public sealed record NoteBody(string? Note);

    public static void MapTrackingReassignmentEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/stock-tracking/reassignments").RequireAuthorization();
        g.MapGet("/", List);
        g.MapGet("/{id:guid}", Get);
        g.MapPost("/", Create).WithMetadata(new CreateLimit());
        g.MapPut("/{id:guid}", Update).WithMetadata(new BodyLimit());
        g.MapPost("/{id:guid}/submit", Submit).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/{id:guid}/cancel", Cancel).WithMetadata(new BodyLimit());
        g.MapPost("/{id:guid}/approve", Approve).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/{id:guid}/reject", Reject).WithMetadata(new BodyLimit());
    }

    private static string StatusName(int s) => Enum.IsDefined(typeof(TrackingReassignmentStatus), (short)s) ? ((TrackingReassignmentStatus)(short)s).ToString().ToLowerInvariant() : "unknown";

    internal static object Json(TrackingReassignmentView v) => new
    {
        id = v.Id, status = v.Status, statusName = StatusName(v.Status), number = v.Number, warehouseId = v.WarehouseId, documentDate = v.DocumentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        reference = v.Reference, reason = v.Reason, revision = v.Revision, createdBy = v.CreatedBy, lastEditedBy = v.LastEditedBy, submittedBy = v.SubmittedBy, decidedBy = v.DecidedBy, decidedAtUtc = v.DecidedAtUtc,
        decisionNote = v.DecisionNote, cancelReason = v.CancelReason,
        lines = v.Lines.Select(l => new { lineNo = l.LineNo, itemId = l.ItemId, itemCode = l.ItemCode, fromLot = l.FromLot, toLot = l.ToLot, quantity = l.Quantity }),
    };

    private static IResult Mapped(ConfigResult<TrackingReassignmentView> r) => CompanyConfigurationEndpoints.Map(r, Json, v => v.Revision);

    private static IResult Bad(string field, string code) => Results.Json(new { error = "validation_failed", fields = new[] { new { field, code } } }, statusCode: 400);

    private static async Task<IResult> List(HttpContext http, AccessService access, TrackingReassignmentManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var q = http.Request.Query;
        int? status = null;
        if (!string.IsNullOrEmpty(q["status"]))
        {
            if (!int.TryParse(q["status"], NumberStyles.None, CultureInfo.InvariantCulture, out var s) || s is < 1 or > 5) return Bad("status", "invalid_value");
            status = s;
        }
        if (!TryInt(q["skip"], "skip", 0, out var skip, out var bad) || !TryInt(q["take"], "take", 50, out var take, out bad)) return bad!;
        return CompanyConfigurationEndpoints.Map(await svc.ListAsync(actor!.UserId, actor.CompanyId, status, skip, take, http.RequestAborted), list => new { items = list.Select(Json) });
    }

    private static bool TryInt(string? v, string name, int fallback, out int value, out IResult? bad)
    {
        value = fallback; bad = null;
        if (string.IsNullOrEmpty(v)) return true;
        if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out value)) { bad = Bad(name, "invalid_value"); return false; }
        return true;
    }

    private static async Task<IResult> Get(Guid id, HttpContext http, AccessService access, TrackingReassignmentManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        return Mapped(await svc.GetAsync(actor!.UserId, actor.CompanyId, id, http.RequestAborted));
    }

    private static async Task<IResult> Create(CreateBody? body, HttpContext http, AccessService access, TrackingReassignmentManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var input = body is null ? null : new TrackingReassignmentInput(body.WarehouseId, body.DocumentDate, body.Reference, body.Reason, body.Lines?.Select(l => l is null ? new TrackingReassignmentLineInput(null, null, null, null) : new TrackingReassignmentLineInput(l.ItemId, l.FromLot, l.ToLot, l.Quantity)).ToList());
        var r = await svc.CreateAsync(actor!.UserId, actor.CompanyId, input, http.RequestAborted);
        if (!r.IsOk) return Mapped(r);
        http.Response.StatusCode = StatusCodes.Status201Created;
        http.Response.Headers.Location = $"/api/v1/company/stock-tracking/reassignments/{r.Value!.Id}";
        return Mapped(r);
    }

    private static async Task<IResult> Update(Guid id, EditBody? body, HttpContext http, AccessService access, TrackingReassignmentManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return Mapped(await svc.UpdateAsync(actor!.UserId, actor.CompanyId, id, expected, body?.Reference, body?.Reason, http.RequestAborted));
    }

    private static async Task<IResult> Submit(Guid id, HttpContext http, AccessService access, TrackingReassignmentManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return Mapped(await svc.SubmitAsync(actor!.UserId, actor.CompanyId, id, expected, http.RequestAborted));
    }

    private static async Task<IResult> Cancel(Guid id, ReasonBody? body, HttpContext http, AccessService access, TrackingReassignmentManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return Mapped(await svc.CancelAsync(actor!.UserId, actor.CompanyId, id, expected, body?.Reason, http.RequestAborted));
    }

    private static async Task<IResult> Approve(Guid id, HttpContext http, AccessService access, TrackingReassignmentManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return Mapped(await svc.ApproveAsync(actor!.UserId, actor.CompanyId, id, expected, http.RequestAborted));
    }

    private static async Task<IResult> Reject(Guid id, NoteBody? body, HttpContext http, AccessService access, TrackingReassignmentManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return Mapped(await svc.RejectAsync(actor!.UserId, actor.CompanyId, id, expected, body?.Note, http.RequestAborted));
    }
}
