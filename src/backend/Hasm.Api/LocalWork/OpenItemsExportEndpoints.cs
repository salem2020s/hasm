using Hasm.Api.Access;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Reports;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Api.LocalWork;

/// <summary>
/// LW-M17 M-B (inert, UNMAPPED: Cloud wires it, see docs/evidence/lw-batch1/lw-m17/WIRING-REQUEST.md): GET /api/v1/company/receivables/open-items/export. Same order of checks as the ageing export of
/// <c>ReceivablesStatementEndpoints</c>: 401, 409 company_not_selected, 403 forbidden BEFORE any parameter, 400 invalid_request for an unknown or malformed parameter, then the service (branch scoped company.receivables.view). No new permission code.
/// </summary>
public static class OpenItemsExportEndpoints
{
    private static readonly string[] Params = ["kind", "asOf", "partyId", "branchId", "format", "columns", "lang"];

    public static void MapOpenItemsExportEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/receivables").RequireAuthorization();
        g.MapGet("/open-items/export", Export);
    }

    private static IResult Invalid(string field) => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code = "invalid" } } }, statusCode: 400);
    private static string? Opt(IQueryCollection q, string name) => q[name].ToString() is { Length: > 0 } v ? v : null;

    private static async Task<IResult> Export(HttpContext http, AccessService access, ReceivablesReadService read, OpenItemsExportService svc, ReportExportService exporter, TimeProvider clock)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await read.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return CompanyConfigurationEndpoints.Error(403, "forbidden");
        if (ChequeReadEndpoints.Unknown(http.Request, Params) is { } u) return Invalid(u);
        var q = http.Request.Query;
        var kind = Opt(q, "kind");
        if (kind is not (ReceivablesReadService.Receivable or ReceivablesReadService.Payable)) return Invalid("kind");
        if (!ChequeReadEndpoints.TryDate(Opt(q, "asOf"), out var asOf)) return Invalid("asOf");
        if (!ChequeReadEndpoints.TryGuid(Opt(q, "partyId"), out var party)) return Invalid("partyId");
        if (!ChequeReadEndpoints.TryGuid(Opt(q, "branchId"), out var branch)) return Invalid("branchId");
        var format = Opt(q, "format"); var columns = Opt(q, "columns"); var lang = Opt(q, "lang");
        if (format is { Length: > 8 }) return Invalid("format");
        if (columns is { Length: > 500 }) return Invalid("columns");
        if (lang is not null && lang is not ("ar" or "en")) return Invalid("lang");
        if (!LedgerReportEndpoints.IsExport(format)) return CompanyConfigurationEndpoints.Error(400, "format_required");
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (asOf is { } given && given != today) return Invalid("asOf");   // no historical computation exists: current amounts only (intake M-1)
        var day = today;
        return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, format!, columns, $"{kind}-open-items-{day:yyyy-MM-dd}",
            () => svc.BuildAsync(actor.UserId, actor.CompanyId, kind, day, party, branch, http.RequestAborted), lang);
    }
}
