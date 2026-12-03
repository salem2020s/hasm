using Microsoft.AspNetCore.Http.Metadata;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Api.Company;

public static class MinStockSetup
{
    public static IServiceCollection AddHasmMinStock(this IServiceCollection services)
    {
        services.AddSingleton(sp => new MinStockService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new MinStockManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<StockBalanceManagementService>(), sp.GetRequiredService<MinStockService>()));
        return services;
    }
}

public sealed record MinStockBody(decimal? MinQuantity);

/// <summary>
/// /api/v1/company/min-stock: minimum stock thresholds per item and warehouse and the low-stock list (owner decision D-296 P3). The company comes ONLY from the server-side session; viewing needs <c>company.stockbalance.view</c> on the warehouse
/// (applied inside every query), changing needs <c>company.items.update</c> plus that view; responses are <c>no-store</c>; state-changing requests pass the anti-CSRF middleware; a change of an existing threshold uses <c>If-Match</c> with its
/// revision (428 missing, 412 stale; a missing header on PUT creates, 428 when one exists). An unset threshold disables the alert. Nothing here creates a stock movement, a reservation or a purchase document.
/// </summary>
public static class MinStockEndpoints
{
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => 4 * 1024; }

    public static void MapMinStockEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/min-stock").RequireAuthorization();
        g.MapGet("/low-stock", LowStock);
        g.MapGet("/thresholds", List);
        g.MapPut("/thresholds/{itemId:guid}/{warehouseId:guid}", Put).WithMetadata(new BodyLimit());
        g.MapDelete("/thresholds/{itemId:guid}/{warehouseId:guid}", Delete).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
    }

    private static Guid? Id(string? v) => Guid.TryParse(v, out var g) && g != Guid.Empty ? g : null;
    private static IResult Bad(string field, string code) => Results.Json(new { error = "validation_failed", fields = new[] { new { field, code } } }, statusCode: 400);

    private static object Body(MinStockView v) => new { itemId = v.ItemId, itemCode = v.ItemCode, warehouseId = v.WarehouseId, warehouseCode = v.WarehouseCode, baseUnitCode = v.BaseUnitCode, minQuantity = v.MinQuantity, revision = v.Revision, createdAtUtc = v.CreatedAtUtc, updatedAtUtc = v.UpdatedAtUtc };

    private static bool TryFilters(HttpContext http, out Guid? item, out Guid? wh, out int offset, out int limit, out IResult? error)
    {
        var q = http.Request.Query; error = null; offset = 0; limit = 50;
        item = Id(q["itemId"]); wh = Id(q["warehouseId"]);
        foreach (var name in new[] { "itemId", "warehouseId" }) if (!string.IsNullOrEmpty(q[name]) && Id(q[name]) is null) { error = Bad(name, "invalid_guid"); return false; }   // a mistyped filter is refused, never silently dropped
        if (ListParameters.TryParsePage(q["offset"], q["limit"], ListPaging.DefaultLimit, ListPaging.StockReportMaxLimit, out offset, out limit) is { } badPage) { error = ListParameters.Invalid(badPage); return false; }
        return true;
    }

    private static async Task<IResult> LowStock(HttpContext http, AccessService access, MinStockManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!TryFilters(http, out _, out var wh, out var offset, out var limit, out var error)) return error!;
        return CompanyConfigurationEndpoints.Map(await svc.LowStockAsync(actor!.UserId, actor.CompanyId, wh, offset, limit, http.RequestAborted),
            p => new
            {
                total = p.Total, offset, limit,
                items = p.Items.Select(r => new
                {
                    itemId = r.ItemId, itemCode = r.ItemCode, itemNameAr = r.ItemNameAr, itemNameEn = r.ItemNameEn, warehouseId = r.WarehouseId, warehouseCode = r.WarehouseCode, warehouseNameAr = r.WarehouseNameAr, warehouseNameEn = r.WarehouseNameEn,
                    baseUnitCode = r.BaseUnitCode, minQuantity = r.MinQuantity, onHandQuantity = r.OnHandQuantity, availableQuantity = r.AvailableQuantity, availableQuantityReason = r.AvailabilityReason, shortfall = r.Shortfall, thresholdRevision = r.ThresholdRevision,
                }),
            });
    }

    private static async Task<IResult> List(HttpContext http, AccessService access, MinStockManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!TryFilters(http, out var item, out var wh, out var offset, out var limit, out var error)) return error!;
        return CompanyConfigurationEndpoints.Map(await svc.ListAsync(actor!.UserId, actor.CompanyId, item, wh, offset, limit, http.RequestAborted), p => new Paged<object>(p.Items.Select(Body).ToList(), p.Total, offset, limit));
    }

    private static async Task<IResult> Put(Guid itemId, Guid warehouseId, MinStockBody? body, HttpContext http, AccessService access, MinStockManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await svc.SetAsync(actor!.UserId, actor.CompanyId, itemId, warehouseId, expected, body?.MinQuantity, http.RequestAborted), Body, v => v.Revision);
    }

    private static async Task<IResult> Delete(Guid itemId, Guid warehouseId, HttpContext http, AccessService access, MinStockManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await svc.ClearAsync(actor!.UserId, actor.CompanyId, itemId, warehouseId, expected, http.RequestAborted), Body, v => v.Revision);
    }
}
