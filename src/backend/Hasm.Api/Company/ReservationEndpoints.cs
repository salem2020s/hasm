using Microsoft.AspNetCore.Http.Metadata;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Api.Company;

public sealed record ReservationBody(Guid? ItemId, Guid? WarehouseId, decimal? Quantity, string? PurposeRef, string? Reason, decimal? Hours);
public sealed record ReservationReleaseBody(string? Reason);

/// <summary>
/// /api/v1/company/reservations (docs/api-contracts/reservations.md). INERT: <see cref="MapReservationEndpoints"/> is deliberately NOT called from Program.cs, no <see cref="ReservationService"/> is registered (there is no production store: no table, no
/// migration), and the gate defaults OFF. The company comes only from the server session; every query is warehouse-scoped; creation takes an optional <c>Idempotency-Key</c> header that is keyed on the FULL request.
/// </summary>
public static class ReservationEndpoints
{
    public const string Prefix = "/api/v1/company/reservations";
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => 4 * 1024; }

    public static void MapReservationEndpoints(this WebApplication app)
    {
        var g = app.MapGroup(Prefix).RequireAuthorization();
        g.MapGet("", List);
        g.MapGet("/available/{itemId:guid}/{warehouseId:guid}", Available);
        g.MapPost("", Create).WithMetadata(new BodyLimit());
        g.MapPost("/{id:guid}/release", Release).WithMetadata(new BodyLimit());
    }

    internal static object Body(StockReservation r) => new
    {
        id = r.Id, itemId = r.ItemId, warehouseId = r.WarehouseId, quantity = r.Quantity, status = r.Status.ToString().ToLowerInvariant(), purposeRef = r.PurposeRef, reason = r.Reason,
        createdBy = r.CreatedBy, createdAtUtc = r.CreatedAtUtc, expiresAtUtc = r.ExpiresAtUtc, releasedBy = r.ReleasedBy, releasedAtUtc = r.ReleasedAtUtc, releaseReason = r.ReleaseReason, revision = r.Revision,
    };

    private static IResult Bad(string field, string code) => Results.Json(new { error = "validation_failed", fields = new[] { new { field, code } } }, statusCode: 400);

    private static async Task<IResult> List(HttpContext http, AccessService access, ReservationService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var q = http.Request.Query;
        Guid? item = null, wh = null;
        foreach (var name in new[] { "itemId", "warehouseId" })
        {
            if (string.IsNullOrEmpty(q[name])) continue;
            if (!Guid.TryParse(q[name], out var g) || g == Guid.Empty) return Bad(name, "invalid_guid");   // a mistyped filter is refused, never dropped
            if (name == "itemId") item = g; else wh = g;
        }
        if (ListParameters.TryParsePage(q["offset"], q["limit"], ListPaging.DefaultLimit, ListPaging.StockReportMaxLimit, out var offset, out var limit) is { } badPage) return ListParameters.Invalid(badPage);
        if (!string.IsNullOrEmpty(q["status"]) && !string.Equals(q["status"], "active", StringComparison.Ordinal)) return Bad("status", "invalid_value");
        var activeOnly = string.Equals(q["status"], "active", StringComparison.Ordinal);
        return CompanyConfigurationEndpoints.Map(await svc.ListAsync(actor!.UserId, actor.CompanyId, item, wh, activeOnly, offset, limit, http.RequestAborted),
            p => new Paged<object>(p.Items.Select(Body).ToList(), p.Total, offset, limit));
    }

    private static async Task<IResult> Available(Guid itemId, Guid warehouseId, HttpContext http, AccessService access, ReservationService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        return CompanyConfigurationEndpoints.Map(await svc.AvailableAsync(actor!.UserId, actor.CompanyId, itemId, warehouseId, http.RequestAborted),
            v => new { itemId = v.ItemId, warehouseId = v.WarehouseId, onHand = v.OnHand, reserved = v.Reserved, available = v.Available });
    }

    private static async Task<IResult> Create(ReservationBody? body, HttpContext http, AccessService access, ReservationService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (body?.ItemId is not { } item || item == Guid.Empty) return Bad("itemId", "required");
        if (body.WarehouseId is not { } wh || wh == Guid.Empty) return Bad("warehouseId", "required");
        if (body.Quantity is not { } qty) return Bad("quantity", "required");
        var key = http.Request.Headers["Idempotency-Key"].ToString();
        var req = new ReservationRequest(item, wh, qty, body.PurposeRef, body.Reason, body.Hours, string.IsNullOrWhiteSpace(key) ? null : key);
        return CompanyConfigurationEndpoints.Map(await svc.CreateAsync(actor!.UserId, actor.CompanyId, req, http.RequestAborted), Body, r => r.Revision);
    }

    private static async Task<IResult> Release(Guid id, ReservationReleaseBody? body, HttpContext http, AccessService access, ReservationService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        return CompanyConfigurationEndpoints.Map(await svc.ReleaseAsync(actor!.UserId, actor.CompanyId, id, body?.Reason, http.RequestAborted), Body, r => r.Revision);
    }
}
