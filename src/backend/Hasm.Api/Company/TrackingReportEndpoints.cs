using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Inventory.TrackingReports;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Api.Company;

public static class TrackingReportSetup
{
    /// <summary>Functions only (Cloud calls it after <c>AddHasmStockTracking()</c>, which registers <see cref="TrackingTraceService"/>).</summary>
    public static IServiceCollection AddHasmTrackingReports(this IServiceCollection services)
    {
        services.AddSingleton(sp => new TrackingReportReader(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new TrackingReportManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<TrackingReportReader>(), sp.GetRequiredService<TrackingTraceService>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/stock-tracking/reports (Phase 3.8C reports; contract docs/api-contracts/tracking-reports.md): <c>balances</c>, <c>expiry-register</c> and <c>trace</c> as json, csv, xlsx or pdf. READ ONLY. Read gate: <c>company.stocktracking.view</c> (company scope, checked before validation);
/// exports additionally need <c>company.stockbalance.export</c> per warehouse (the warehouses concerned are intersected with the caller's, <c>partialScope</c> says when anything was excluded; none = 403). Company only from the session; <c>no-store</c>.
/// </summary>
public static class TrackingReportEndpoints
{
    private static readonly string[] BalanceParams = ["itemId", "warehouseId", "kind", "state", "asOf", "skip", "take", "format", "columns", "lang"];
    private static readonly string[] TraceParams = ["kind", "itemId", "lotCode", "serial", "skip", "take", "format", "columns", "lang"];
    public const string PartialHeader = "X-Hasm-Partial-Scope";

    public static void MapTrackingReportEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/stock-tracking/reports").RequireAuthorization();
        g.MapGet("/balances", (HttpContext h, AccessService a, TrackingReportManagementService s, ReportExportService e) => Balances(h, a, s, e, false));
        g.MapGet("/expiry-register", (HttpContext h, AccessService a, TrackingReportManagementService s, ReportExportService e) => Balances(h, a, s, e, true));
        g.MapGet("/trace", Trace);
    }

    private static async Task<IResult> Balances(HttpContext http, AccessService access, TrackingReportManagementService svc, ReportExportService exporter, bool register)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return Results.Json(new { error = "forbidden" }, statusCode: 403);
        var req = http.Request;
        if (Lw14Http.Unknown(req, BalanceParams) is { } u) return Lw14Http.Bad(u);
        var v = new string?[7]; var names = new[] { "itemId", "warehouseId", "kind", "state", "asOf", "skip", "take" };
        for (var i = 0; i < names.Length; i++) { v[i] = Lw14Http.One(req, names[i], out var bad); if (bad) return Lw14Http.Bad(names[i], "repeated"); }
        var format = Lw14Http.One(req, "format", out var badFormat); if (badFormat) return Lw14Http.Bad("format", "repeated");
        if (!Lw14Http.TryGuid(v[0], out var item)) return Lw14Http.Bad("itemId", "invalid_value");
        if (!Lw14Http.TryGuid(v[1], out var warehouse)) return Lw14Http.Bad("warehouseId", "invalid_value");
        if (v[2] is not (null or "lot" or "serial")) return Lw14Http.Bad("kind", "invalid_value");
        if (v[3] is not (null or TrackingExpiryStates.Valid or TrackingExpiryStates.ExpiringSoon or TrackingExpiryStates.Expired)) return Lw14Http.Bad("state", "invalid_value");
        if (!Lw14Http.TryDate(v[4], out var asOf)) return Lw14Http.Bad("asOf", "invalid_value");
        var skip = 0; var take = 50;
        if (v[5] is not null && (!int.TryParse(v[5], NumberStyles.None, CultureInfo.InvariantCulture, out skip) || skip > 1_000_000)) return Lw14Http.Bad("skip", "invalid_value");
        if (v[6] is not null && (!int.TryParse(v[6], NumberStyles.None, CultureInfo.InvariantCulture, out take) || take is < 1 or > TrackingBalanceService.MaxTake)) return Lw14Http.Bad("take", "invalid_value");
        if (Lw14Http.ExportOptionsInvalid(req, format) is { } badOption) return Lw14Http.Bad(badOption);
        // the register lists rows that HAVE an expiry date, soonest first; without a state it is the two non-valid states of the existing vocabulary
        IReadOnlyCollection<string>? states = v[3] is { } s ? [s] : register ? [TrackingExpiryStates.Expired, TrackingExpiryStates.ExpiringSoon] : null;
        var query = new TrackingReportQuery(item, null, v[2], states, register, asOf, register, skip, take);
        if (LedgerReportEndpoints.IsExport(format))
            return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, format!, req.Query["columns"], register ? "tracking-expiry-register" : "tracking-balances",
                async () =>
                {
                    var r = await svc.BalancesAsync(actor.UserId, actor.CompanyId, query, warehouse, true, http.RequestAborted);
                    if (!r.IsOk) return ConfigResult<ReportDocument>.Fail(r.Status, r.Code!);
                    if (r.Value!.PartialScope) http.Response.Headers[PartialHeader] = "true";
                    return ConfigResult<ReportDocument>.Ok(TrackingReportDocuments.Balances(r.Value, register));
                }, req.Query["lang"]);
        var res = await svc.BalancesAsync(actor.UserId, actor.CompanyId, query, warehouse, false, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(res, p => new
        {
            report = register ? "expiry_register" : "balances", total = p.Data.Total, skip, take, expiringSoonDays = p.Data.ExpiringSoonDays, operativeDate = Lw14Http.Day(p.Data.OperativeDate), partialScope = p.PartialScope,
            items = p.Data.Rows.Select(r => new
            {
                kind = r.Kind, itemId = r.ItemId, itemCode = r.ItemCode, warehouseId = r.WarehouseId, warehouseCode = r.WarehouseCode, lotCode = r.LotCode, serial = r.Serial, quantity = Lw14Http.Dec(r.Quantity),
                manufacturedOn = r.ManufacturedOn is { } m ? Lw14Http.Day(m) : null, expiresOn = r.ExpiresOn is { } e ? Lw14Http.Day(e) : null, registeredExpiresOn = r.RegisteredExpiresOn is { } g ? Lw14Http.Day(g) : null,
                expiryCorrected = r.ExpiryCorrected, state = r.State, daysToExpiry = r.DaysToExpiry,
            }),
        });
    }

    private static async Task<IResult> Trace(HttpContext http, AccessService access, TrackingReportManagementService svc, ReportExportService exporter)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return Results.Json(new { error = "forbidden" }, statusCode: 403);
        var req = http.Request;
        if (Lw14Http.Unknown(req, TraceParams) is { } u) return Lw14Http.Bad(u);
        var v = new string?[6]; var names = new[] { "kind", "itemId", "lotCode", "serial", "skip", "take" };
        for (var i = 0; i < names.Length; i++) { v[i] = Lw14Http.One(req, names[i], out var bad); if (bad) return Lw14Http.Bad(names[i], "repeated"); }
        var format = Lw14Http.One(req, "format", out var badFormat); if (badFormat) return Lw14Http.Bad("format", "repeated");
        if (v[0] is not ("lot" or "serial")) return Lw14Http.Bad("kind", v[0] is null ? "required" : "invalid_value");
        if (!Lw14Http.TryGuid(v[1], out var item) || item is null) return Lw14Http.Bad("itemId", v[1] is null ? "required" : "invalid_value");
        var code = v[0] == "lot" ? v[2] : v[3];
        if (v[0] == "lot" && v[3] is not null) return Lw14Http.Bad("serial", "not_applicable");
        if (v[0] == "serial" && v[2] is not null) return Lw14Http.Bad("lotCode", "not_applicable");
        if (string.IsNullOrWhiteSpace(code) || code.Length > 100) return Lw14Http.Bad(v[0] == "lot" ? "lotCode" : "serial", string.IsNullOrWhiteSpace(code) ? "required" : "invalid_value");
        var skip = 0; var take = 50;
        if (v[4] is not null && (!int.TryParse(v[4], NumberStyles.None, CultureInfo.InvariantCulture, out skip) || skip > 1_000_000)) return Lw14Http.Bad("skip", "invalid_value");
        if (v[5] is not null && (!int.TryParse(v[5], NumberStyles.None, CultureInfo.InvariantCulture, out take) || take is < 1 or > TrackingTraceService.MaxTake)) return Lw14Http.Bad("take", "invalid_value");
        if (Lw14Http.ExportOptionsInvalid(req, format) is { } badOption) return Lw14Http.Bad(badOption);
        if (LedgerReportEndpoints.IsExport(format))
            return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, format!, req.Query["columns"], "tracking-trace",
                async () =>
                {
                    var r = await svc.TraceAsync(actor.UserId, actor.CompanyId, v[0]!, item, code, 0, 0, true, http.RequestAborted);
                    if (!r.IsOk) return ConfigResult<ReportDocument>.Fail(r.Status, r.Code!);
                    if (r.Value!.PartialScope) http.Response.Headers[PartialHeader] = "true";
                    return ConfigResult<ReportDocument>.Ok(TrackingReportDocuments.Trace(r.Value));
                }, req.Query["lang"]);
        var res = await svc.TraceAsync(actor.UserId, actor.CompanyId, v[0]!, item, code, skip, take, false, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(res, t => new
        {
            total = t.Total, skip, take, partialScope = t.PartialScope,
            subject = new
            {
                kind = t.Subject.Kind, id = t.Subject.Id, itemId = t.Subject.ItemId, itemCode = t.Subject.ItemCode, lotCode = t.Subject.LotCode, serial = t.Subject.Serial, expiresOn = t.Subject.ExpiresOn is { } e ? Lw14Http.Day(e) : null,
                registeredExpiresOn = t.Subject.RegisteredExpiresOn is { } g ? Lw14Http.Day(g) : null, expiryCorrected = t.Subject.ExpiryCorrected, inStock = t.Subject.InStock, warehouseId = t.Subject.WarehouseId, warehouseCode = t.Subject.WarehouseCode,
            },
            items = t.Rows.Select(m => new
            {
                entryId = m.EntryId, sourceKind = m.SourceKind, sourceId = m.SourceId, sourceNumber = m.SourceNumber, docType = m.DocType, lineNo = m.LineNo, warehouseId = m.WarehouseId, warehouseCode = m.WarehouseCode, direction = m.Direction,
                quantity = Lw14Http.Dec(m.Quantity), effectiveDate = Lw14Http.Day(m.EffectiveDate), recordedAtUtc = m.RecordedAtUtc, isReversal = m.IsReversal, sourceReversed = m.SourceReversed,
            }),
        });
    }
}
