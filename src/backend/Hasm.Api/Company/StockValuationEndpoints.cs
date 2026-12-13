using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Api.Company;

/// <summary>
/// GET /api/v1/company/stock-balances/valuation (Phase 3.8E; contract <c>docs/api-contracts/stock-valuation-export.md</c>). The stock valuation as of a date as a downloadable file (csv, xlsx, pdf) through the shared export service
/// (audit, export gate, row limits, <c>409 export_too_large</c>). READ-ONLY, non-posting, no-store, the company only from the session. Authorization is inside <see cref="StockValuationReportService"/>: per warehouse BOTH
/// <c>company.stockbalance.view</c> and <c>company.stockbalance.export</c> (a warehouse the caller does not hold both for is simply absent). The permission is checked BEFORE the parameters (403 before 400). The on-screen
/// valuation stays <c>GET /stock-balances</c>. It is a separate route because the existing <c>StockBalanceEndpoints.cs</c> is not part of this package's write scope.
/// </summary>
public static class StockValuationEndpoints
{
    private static readonly string[] Allowed = ["asOf", "itemId", "groupId", "warehouseId", "search", "includeZero", "format", "columns", "lang"];

    public static void MapStockValuationEndpoints(this WebApplication app)
    {
        app.MapGroup("/api/v1/company/stock-balances").RequireAuthorization().MapGet("/valuation", Valuation);
    }

    private static IResult Invalid(string field) => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code = "invalid" } } }, statusCode: 400);

    private static async Task<IResult> Valuation(HttpContext http, AccessService access, StockValuationReportService svc, ReportExportService exporter)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        var eff = await access.GetEffectivePermissionsAsync(actor!.UserId, actor.CompanyId, http.RequestAborted);
        bool Holds(string code) => eff.Has(code, ScopeTarget.Company) || eff.Grants.Any(g => g.Permissions.Contains(code));
        if (!Holds(PermissionCatalog.Codes.StockBalanceView) || !Holds(PermissionCatalog.Codes.StockBalanceExport)) return CompanyConfigurationEndpoints.Error(403, "forbidden");
        var r = http.Request;
        if (ChequeReadEndpoints.Unknown(r, Allowed) is { } u) return Invalid(u);
        var q = r.Query;
        if (!ChequeReadEndpoints.TryDate(q["asOf"].ToString() is { Length: > 0 } a ? a : null, out var asOf)) return Invalid("asOf");
        if (!ChequeReadEndpoints.TryGuid(q["itemId"].ToString() is { Length: > 0 } i ? i : null, out var item)) return Invalid("itemId");
        if (!ChequeReadEndpoints.TryGuid(q["groupId"].ToString() is { Length: > 0 } g ? g : null, out var group)) return Invalid("groupId");
        if (!ChequeReadEndpoints.TryGuid(q["warehouseId"].ToString() is { Length: > 0 } w ? w : null, out var warehouse)) return Invalid("warehouseId");
        if (item == Guid.Empty || group == Guid.Empty || warehouse == Guid.Empty) return Invalid("id");
        var search = q["search"].ToString() is { Length: > 0 } s ? s : null;
        if (search is { Length: > 100 }) return Invalid("search");
        var includeZero = false;
        if (q["includeZero"].ToString() is { Length: > 0 } z && !bool.TryParse(z, out includeZero)) return Invalid("includeZero");
        var format = q["format"].ToString();
        if (!LedgerReportEndpoints.IsExport(format)) return CompanyConfigurationEndpoints.Error(400, "format_required");   // the on-screen valuation is GET /stock-balances
        var columns = q["columns"].ToString() is { Length: > 0 } c ? c : null;
        if (columns is { Length: > 500 } || format.Length > 8) return Invalid("columns");
        var lang = q["lang"].ToString() is { Length: > 0 } l ? l : null;
        if (lang is not null && lang is not ("ar" or "en")) return Invalid("lang");
        var filter = new StockBalanceFilter(item, group, warehouse, search, asOf, includeZero, [], 0, 1);
        var stem = $"stock-valuation-{(asOf is { } d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "current")}";
        return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, format, columns, stem, () => svc.ExportAsync(actor.UserId, actor.CompanyId, filter, http.RequestAborted), lang);
    }
}
