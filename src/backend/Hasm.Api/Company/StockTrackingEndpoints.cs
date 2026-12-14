using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Company;

public static class StockTrackingSetup
{
    public static IServiceCollection AddHasmStockTracking(this IServiceCollection services)
    {
        services.AddSingleton(sp => new TrackingSettingsService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new TrackingBalanceService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new TrackingBalanceManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<TrackingBalanceService>(), sp.GetRequiredService<TrackingSettingsService>()));
        services.AddSingleton(sp => new TrackingTraceService(sp.GetRequiredService<CompanyDatabaseResolver>()));
        services.AddSingleton(sp => new TrackingTraceManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<TrackingTraceService>()));
        services.AddSingleton(sp => new ExpiryCorrectionService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>()));   // Phase 3.8C S3b wiring
        services.AddSingleton(sp => new ExpiryCorrectionManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<ExpiryCorrectionService>()));
        services.AddSingleton(sp => new TrackingReassignmentService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>(), sp.GetService<Microsoft.Extensions.Logging.ILogger<TrackingReassignmentService>>()));   // Phase 3.8C S4b wiring
        services.AddSingleton(sp => new TrackingReassignmentManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<TrackingReassignmentService>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/stock-tracking (Phase 3.8C S5, D-489): the READ side of lot, serial and expiry tracking and the "expiring soon" window. Balance per lot or serial with the derived expiry state, the trace from a lot or serial to
/// every movement and source document and from a document line to its lots and serials (T8, CT19), and the tracking settings. The company comes ONLY from the server-side session; every call needs the company-wide, privileged
/// <c>company.stocktracking.view</c> (the setting change needs <c>company.stocktracking.configure</c>), both in NO preset role; responses are <c>no-store</c>. Nothing here posts, activates or reassigns anything: the activation
/// of tracking is offline Admin only (S2f, OQ-3) and the reassignment document has its own routes (<see cref="TrackingReassignmentEndpoints"/>, privileged, gate-bound). Both clients use exactly these endpoints.
/// </summary>
public static class StockTrackingEndpoints
{
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => 4 * 1024; }
    public sealed record SettingsBody(int? ExpiringSoonDays);

    public static void MapStockTrackingEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/stock-tracking").RequireAuthorization();
        g.MapGet("/settings", GetSettings);
        g.MapPut("/settings", PutSettings).WithMetadata(new BodyLimit());
        g.MapGet("/balances", Balances);
        g.MapGet("/trace/lot", TraceLot);
        g.MapGet("/trace/serial", TraceSerial);
        g.MapGet("/trace/line", TraceLine);
        app.MapTrackingReassignmentEndpoints();   // Phase 3.8C S4b: the reassignment document (maker-checker, gate-bound; no extra Program.cs line)
        app.MapExpiryCorrectionEndpoints();   // Phase 3.8C S3b: the privileged, audited expiry correction (one call from the existing Program.cs line)
    }

    private static IResult Bad(string field, string code) => Results.Json(new { error = "validation_failed", fields = new[] { new { field, code } } }, statusCode: 400);

    /// <summary>A mistyped parameter is refused, never silently dropped: absent is fine, present and unparsable is <c>invalid_value</c>.</summary>
    private static bool TryGuid(string? v, string name, out Guid? value, out IResult? bad)
    {
        value = null; bad = null;
        if (string.IsNullOrEmpty(v)) return true;
        if (!Guid.TryParse(v, out var g) || g == Guid.Empty) { bad = Bad(name, "invalid_value"); return false; }
        value = g; return true;
    }

    private static bool TryInt(string? v, string name, int fallback, out int value, out IResult? bad)
    {
        value = fallback; bad = null;
        if (string.IsNullOrEmpty(v)) return true;
        if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out value)) { bad = Bad(name, "invalid_value"); return false; }
        return true;
    }

    private static object SettingsJson(TrackingSettingsView s) => new { expiringSoonDays = s.ExpiringSoonDays, revision = s.Revision, isDefault = s.IsDefault, updatedAtUtc = s.UpdatedAtUtc, updatedBy = s.UpdatedBy };

    private static async Task<IResult> GetSettings(HttpContext http, AccessService access, TrackingBalanceManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        return CompanyConfigurationEndpoints.Map(await svc.GetSettingsAsync(actor!.UserId, actor.CompanyId, http.RequestAborted), SettingsJson, s => s.Revision);
    }

    private static async Task<IResult> PutSettings(SettingsBody? body, HttpContext http, AccessService access, TrackingBalanceManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await svc.SetSettingsAsync(actor!.UserId, actor.CompanyId, expected, body?.ExpiringSoonDays, http.RequestAborted), SettingsJson, s => s.Revision);
    }

    private static async Task<IResult> Balances(HttpContext http, AccessService access, TrackingBalanceManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var q = http.Request.Query;
        if (!TryGuid(q["itemId"], "itemId", out var item, out var bad) || !TryGuid(q["warehouseId"], "warehouseId", out var wh, out bad)) return bad!;
        DateOnly? asOf = null;
        if (!string.IsNullOrEmpty(q["asOf"]))
        {
            if (!DateOnly.TryParseExact(q["asOf"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return Bad("asOf", "invalid_value");
            asOf = d;
        }
        if (!TryInt(q["skip"], "skip", 0, out var skip, out bad) || !TryInt(q["take"], "take", 50, out var take, out bad)) return bad!;
        string? kind = string.IsNullOrEmpty(q["kind"]) ? null : q["kind"].ToString(), state = string.IsNullOrEmpty(q["state"]) ? null : q["state"].ToString();
        return CompanyConfigurationEndpoints.Map(await svc.ListAsync(actor!.UserId, actor.CompanyId, new TrackingBalanceQuery(item, wh, kind, state, asOf, skip, take), http.RequestAborted),
            p => new
            {
                total = p.Total, expiringSoonDays = p.ExpiringSoonDays, operativeDate = p.OperativeDate,
                items = p.Items.Select(r => new { kind = r.Kind, itemId = r.ItemId, itemCode = r.ItemCode, warehouseId = r.WarehouseId, warehouseCode = r.WarehouseCode, lotCode = r.LotCode, serial = r.Serial, quantity = r.Quantity,
                    manufacturedOn = r.ManufacturedOn, expiresOn = r.ExpiresOn, registeredExpiresOn = r.RegisteredExpiresOn, expiryCorrected = r.ExpiryCorrected, state = r.State, daysToExpiry = r.DaysToExpiry }),
            });
    }

    private static object TraceJson(TrackingTracePage p) => new
    {
        total = p.Total,
        subject = new { kind = p.Subject.Kind, id = p.Subject.Id, itemId = p.Subject.ItemId, itemCode = p.Subject.ItemCode, lotCode = p.Subject.LotCode, serial = p.Subject.Serial, manufacturedOn = p.Subject.ManufacturedOn, expiresOn = p.Subject.ExpiresOn,
            registeredExpiresOn = p.Subject.RegisteredExpiresOn, expiryCorrected = p.Subject.ExpiryCorrected, inStock = p.Subject.InStock, warehouseId = p.Subject.WarehouseId, warehouseCode = p.Subject.WarehouseCode },
        items = p.Items.Select(m => new { entryId = m.EntryId, sourceKind = m.SourceKind, sourceId = m.SourceId, sourceNumber = m.SourceNumber, docType = m.DocType, lineNo = m.LineNo, warehouseId = m.WarehouseId, warehouseCode = m.WarehouseCode,
            direction = m.Direction, quantity = m.Quantity, effectiveDate = m.EffectiveDate, recordedAtUtc = m.RecordedAtUtc, isReversal = m.IsReversal, sourceReversed = m.SourceReversed }),
    };

    private static async Task<IResult> TraceLot(HttpContext http, AccessService access, TrackingTraceManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var q = http.Request.Query;
        if (!TryGuid(q["itemId"], "itemId", out var item, out var bad) || !TryInt(q["skip"], "skip", 0, out var skip, out bad) || !TryInt(q["take"], "take", 50, out var take, out bad)) return bad!;
        return CompanyConfigurationEndpoints.Map(await svc.TraceLotAsync(actor!.UserId, actor.CompanyId, item, q["lotCode"], skip, take, http.RequestAborted), TraceJson);
    }

    private static async Task<IResult> TraceSerial(HttpContext http, AccessService access, TrackingTraceManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var q = http.Request.Query;
        if (!TryGuid(q["itemId"], "itemId", out var item, out var bad) || !TryInt(q["skip"], "skip", 0, out var skip, out bad) || !TryInt(q["take"], "take", 50, out var take, out bad)) return bad!;
        return CompanyConfigurationEndpoints.Map(await svc.TraceSerialAsync(actor!.UserId, actor.CompanyId, item, q["serial"], skip, take, http.RequestAborted), TraceJson);
    }

    private static async Task<IResult> TraceLine(HttpContext http, AccessService access, TrackingTraceManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var q = http.Request.Query;
        int? lineNo = null;
        if (!string.IsNullOrEmpty(q["lineNo"]))
        {
            if (!int.TryParse(q["lineNo"], NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return Bad("lineNo", "invalid_value");
            lineNo = n;
        }
        if (!TryGuid(q["documentId"], "documentId", out var doc, out var bad) || !TryInt(q["skip"], "skip", 0, out var skip, out bad) || !TryInt(q["take"], "take", 50, out var take, out bad)) return bad!;
        return CompanyConfigurationEndpoints.Map(await svc.TraceLineAsync(actor!.UserId, actor.CompanyId, doc, lineNo, skip, take, http.RequestAborted),
            t => new
            {
                documentId = t.DocumentId, number = t.Number, docType = t.DocType, status = t.Status, lineNo = t.LineNo, itemId = t.ItemId, itemCode = t.ItemCode, baseQuantity = t.BaseQuantity, posted = t.Posted, reversed = t.Reversed, total = t.Total,
                items = t.Items.Select(r => new { lotCode = r.LotCode, serial = r.Serial, quantity = r.Quantity, expiresOn = r.ExpiresOn, manufacturedOn = r.ManufacturedOn, registered = r.Registered }),
            });
    }
}
