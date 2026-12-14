using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.NumberingRegister;
using Hasm.Infrastructure.Reporting;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasm.Api.Company;

public static class NumberingRegisterSetup
{
    /// <summary>Functions only. Needs the company database resolver, access service and (for the rule flags) <see cref="NumberingService"/>, registered by the ledger setup.</summary>
    public static IServiceCollection AddHasmNumberingRegister(this IServiceCollection services)
    {
        services.AddSingleton(sp => new NumberingRegisterService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<NumberingService>()));
        services.AddSingleton(sp => new NumberingRegisterManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<NumberingRegisterService>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/numbering-register (Phase 3.2 register; contract docs/api-contracts/numbering-register.md): the issued document numbers and the continuity facts per counter scope. READ ONLY. <c>company.numbering.view</c> (company scope), checked before validation;
/// company only from the session; <c>no-store</c>; unknown or repeated parameters are <c>400 validation_failed</c>. Exports (csv, xlsx, pdf) go through the shared exporter.
/// </summary>
public static class NumberingRegisterEndpoints
{
    private static readonly string[] ListParams = ["docType", "branchId", "fiscalYearId", "state", "offset", "limit", "format", "columns", "lang"];
    private static readonly string[] SummaryParams = ["docType", "branchId", "fiscalYearId", "format", "columns", "lang"];

    public static void MapNumberingRegisterEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/numbering-register").RequireAuthorization();
        g.MapGet("", List);
        g.MapGet("/summary", Summary);
    }

    private static async Task<IResult> List(HttpContext http, AccessService access, NumberingRegisterManagementService svc, ReportExportService exporter)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return Results.Json(new { error = "forbidden" }, statusCode: 403);
        var req = http.Request;
        if (Lw14Http.Unknown(req, ListParams) is { } u) return Lw14Http.Bad(u);
        var v = new string?[6]; var names = new[] { "docType", "branchId", "fiscalYearId", "state", "offset", "limit" };
        for (var i = 0; i < names.Length; i++) { v[i] = Lw14Http.One(req, names[i], out var bad); if (bad) return Lw14Http.Bad(names[i], "repeated"); }
        var format = Lw14Http.One(req, "format", out var badFormat); if (badFormat) return Lw14Http.Bad("format", "repeated");
        if (!Lw14Http.TryGuid(v[1], out var branch)) return Lw14Http.Bad("branchId", "invalid_value");
        if (!Lw14Http.TryGuid(v[2], out var year)) return Lw14Http.Bad("fiscalYearId", "invalid_value");
        var offset = 0; var limit = 50;
        if (v[4] is not null && !int.TryParse(v[4], NumberStyles.None, CultureInfo.InvariantCulture, out offset)) return Lw14Http.Bad("offset", "invalid_value");
        if (v[5] is not null && !int.TryParse(v[5], NumberStyles.None, CultureInfo.InvariantCulture, out limit)) return Lw14Http.Bad("limit", "invalid_value");
        if (Lw14Http.ExportOptionsInvalid(req, format) is { } badOption) return Lw14Http.Bad(badOption);
        var query = new NumberRegisterQuery(v[0], branch, year, v[3] ?? "all");
        if (LedgerReportEndpoints.IsExport(format) && !await Lw14Http.HoldsExportAsync(access, actor.UserId, actor.CompanyId, "company.numbering.export", false, http.RequestAborted)) return Results.Json(new { error = "forbidden" }, statusCode: 403);
        if (LedgerReportEndpoints.IsExport(format))
            return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, format!, req.Query["columns"], "numbering-register",
                async () =>
                {
                    var r = await svc.ListAsync(actor.UserId, actor.CompanyId, query, 0, null, http.RequestAborted);
                    return r.IsOk ? ConfigResult<ReportDocument>.Ok(NumberingRegisterDocuments.Register(r.Value!, $"docType={v[0]};state={query.State}")) : ConfigResult<ReportDocument>.Fail(r.Status, r.Code!);
                }, req.Query["lang"]);
        var res = await svc.ListAsync(actor.UserId, actor.CompanyId, query, offset, limit, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(res, p => new
        {
            total = p.Total, offset = p.Offset, limit = p.Limit,
            items = p.Items.Select(r => new
            {
                id = r.Id, docType = r.DocType, number = r.Number, value = r.Value, branchId = r.BranchId, fiscalYearId = r.FiscalYearId, documentId = r.DocumentId, issuedAtUtc = r.IssuedAtUtc, issuedBy = r.IssuedBy,
                state = r.VoidedAtUtc is null ? "issued" : "voided", voidedAtUtc = r.VoidedAtUtc, voidedBy = r.VoidedBy, voidReason = r.VoidReason,
            }),
        });
    }

    private static async Task<IResult> Summary(HttpContext http, AccessService access, NumberingRegisterManagementService svc, ReportExportService exporter)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return Results.Json(new { error = "forbidden" }, statusCode: 403);
        var req = http.Request;
        if (Lw14Http.Unknown(req, SummaryParams) is { } u) return Lw14Http.Bad(u);
        var v = new string?[3]; var names = new[] { "docType", "branchId", "fiscalYearId" };
        for (var i = 0; i < names.Length; i++) { v[i] = Lw14Http.One(req, names[i], out var bad); if (bad) return Lw14Http.Bad(names[i], "repeated"); }
        var format = Lw14Http.One(req, "format", out var badFormat); if (badFormat) return Lw14Http.Bad("format", "repeated");
        if (!Lw14Http.TryGuid(v[1], out var branch)) return Lw14Http.Bad("branchId", "invalid_value");
        if (!Lw14Http.TryGuid(v[2], out var year)) return Lw14Http.Bad("fiscalYearId", "invalid_value");
        if (Lw14Http.ExportOptionsInvalid(req, format) is { } badOption) return Lw14Http.Bad(badOption);
        var query = new NumberRegisterQuery(v[0], branch, year);
        if (LedgerReportEndpoints.IsExport(format) && !await Lw14Http.HoldsExportAsync(access, actor.UserId, actor.CompanyId, "company.numbering.export", false, http.RequestAborted)) return Results.Json(new { error = "forbidden" }, statusCode: 403);
        if (LedgerReportEndpoints.IsExport(format))
            return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, format!, req.Query["columns"], "numbering-continuity",
                async () =>
                {
                    var r = await svc.SummaryAsync(actor.UserId, actor.CompanyId, query, http.RequestAborted);
                    return r.IsOk ? ConfigResult<ReportDocument>.Ok(NumberingRegisterDocuments.Continuity(r.Value!, $"docType={v[0]}")) : ConfigResult<ReportDocument>.Fail(r.Status, r.Code!);
                }, req.Query["lang"]);
        var res = await svc.SummaryAsync(actor.UserId, actor.CompanyId, query, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(res, groups => new
        {
            missingCap = NumberingRegisterService.MissingCap,
            groups = groups.Select(g => new
            {
                docType = g.DocType, branchId = g.BranchId, fiscalYearId = g.FiscalYearId, perBranch = g.PerBranch, perFiscalYear = g.PerFiscalYear, issued = g.Issued, voided = g.Voided, minValue = g.MinValue, maxValue = g.MaxValue,
                firstValueIsOne = g.FirstValueIsOne, missingCount = g.MissingCount, missingValues = g.MissingValues, missingTruncated = g.MissingTruncated,
            }),
        });
    }
}
