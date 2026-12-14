using System.Globalization;
using System.Text.RegularExpressions;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Api.Company;

/// <summary>
/// Registration of the LW-M6 report endpoint groups (operational reports, stock valuation, receivables statement, cheque report, report designer). Kept in this file so <c>Program.cs</c> needs exactly one
/// service line and one map line for the whole package. Services created here are the audited engines that already exist, never a second implementation.
/// </summary>
public static class Lw6ReportSetup
{
    public static IServiceCollection AddHasmReportEndpoints(this IServiceCollection services)
    {
        services.AddSingleton(sp => new TaxReportService(sp.GetRequiredService<CompanyDatabaseResolver>()));
        services.AddSingleton(sp => new TaxReportManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<TaxReportService>()));
        services.AddSingleton(sp => new Hasm.Infrastructure.Inventory.StockValuationReportService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<Hasm.Infrastructure.Inventory.StockDocumentService>(), sp.GetRequiredService<Hasm.Infrastructure.Inventory.StockBalanceService>()));
        services.AddSingleton(sp => new Hasm.Infrastructure.Reporting.ChequeReportService(sp.GetRequiredService<Hasm.Infrastructure.Cheques.ChequeReadService>()));
        // production registers NO statement entry source (Q-PT-4: sign convention and classification belong to the 3.15/3.16 registrations); a test or a later registration replaces this one
        services.AddSingleton<Hasm.Infrastructure.Reporting.IStatementEntrySource>(Hasm.Infrastructure.Reporting.NoStatementEntrySource.Instance);
        services.AddHasmReportDesigner();
        return services;
    }

    public static void MapHasmReportEndpoints(this WebApplication app)
    {
        app.MapReportDesignerEndpoints();
        app.MapOperationalReportEndpoints();
        app.MapStockValuationEndpoints();
        app.MapReceivablesStatementEndpoints();
        app.MapChequeReportEndpoints();
    }
}

/// <summary>
/// /api/v1/company/reports/{branch-summary|cost-center-summary|tax-report} (Phase 3.23 a, b; contract <c>docs/api-contracts/operational-reports.md</c>). READ-ONLY and non-posting. The company comes ONLY from the session; every call is
/// authorized inside the engine (<c>company.ledgerreports.view</c> / <c>.export</c> branch- and cost-centre-scoped, tax: <c>company.tax.view</c> + document views) and repeated on every call; responses are <c>no-store</c>; an unknown query
/// parameter is <c>400 invalid_request</c>. <c>format=csv|xlsx|pdf</c> downloads the COMPLETE authorized result through the shared export service (audit, export gate, row limits). Permission is checked BEFORE parameter validation
/// (a caller without the permission gets 403 for any request, never a 400 that reveals the route's rules).
/// </summary>
public static class OperationalReportEndpoints
{
    private static readonly string[] SummaryParams = ["from", "to", "branchId", "excludeClosing", "format", "columns", "lang"];
    private static readonly string[] CostCenterParams = ["from", "to", "branchId", "costCenterId", "excludeClosing", "format", "columns", "lang"];
    private static readonly string[] TaxParams = ["from", "to", "branchId", "docType", "format", "columns", "lang"];
    private static readonly Regex DocTypePattern = new("^[a-z0-9_]{1,40}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static void MapOperationalReportEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/reports").RequireAuthorization();
        g.MapGet("/branch-summary", BranchSummary);
        g.MapGet("/cost-center-summary", CostCenterSummary);
        g.MapGet("/tax-report", Tax);
    }

    private static string M(decimal v) => v.ToString("0.0000", CultureInfo.InvariantCulture);
    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static IResult Invalid(string field) => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code = "invalid" } } }, statusCode: 400);

    /// <summary>True when the caller holds the permission at ANY scope. A pre-check for the order "403 before 400" only: the engine authorizes (scope included) on every call afterwards.</summary>
    private static async Task<bool> HoldsAnywhereAsync(AccessService access, Guid userId, Guid companyId, string code, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        return eff.Has(code, ScopeTarget.Company) || eff.Grants.Any(g => g.Permissions.Contains(code));
    }

    private sealed record Query(DateOnly From, DateOnly To, Guid? BranchId, Guid? CostCenterId, bool ExcludeClosing, string? DocType, string? Format, string? Columns, string? Lang);

    private static IResult? Parse(HttpRequest r, string[] allowed, bool needsRange, out Query q)
    {
        q = null!;
        if (ChequeReadEndpoints.Unknown(r, allowed) is { } u) return Invalid(u);
        var s = r.Query;
        if (!ChequeReadEndpoints.TryDate(s["from"], out var from)) return Invalid("from");
        if (!ChequeReadEndpoints.TryDate(s["to"], out var to)) return Invalid("to");
        if (!ChequeReadEndpoints.TryGuid(s["branchId"], out var branch)) return Invalid("branchId");
        if (!ChequeReadEndpoints.TryGuid(s["costCenterId"], out var cc)) return Invalid("costCenterId");
        var exclude = false;
        if (s["excludeClosing"].ToString() is { Length: > 0 } e && !bool.TryParse(e, out exclude)) return Invalid("excludeClosing");
        string? docType = s["docType"].ToString() is { Length: > 0 } dt ? dt : null;
        if (docType is not null && !DocTypePattern.IsMatch(docType)) return Invalid("docType");
        var format = s["format"].ToString() is { Length: > 0 } f ? f : null;
        if (format is not null && format.Length > 8) return Invalid("format");
        var columns = s["columns"].ToString() is { Length: > 0 } c ? c : null;
        if (columns is { Length: > 500 }) return Invalid("columns");
        var lang = s["lang"].ToString() is { Length: > 0 } l ? l : null;
        if (lang is not null && lang is not ("ar" or "en")) return Invalid("lang");
        if (needsRange && (from is null || to is null)) return CompanyConfigurationEndpoints.Error(400, "invalid_range");
        q = new Query(from ?? default, to ?? default, branch, cc, exclude, docType, format, columns, lang);
        return null;
    }

    private static async Task<IResult> BranchSummary(HttpContext http, AccessService access, LedgerReportManagementService svc, ReportExportService exporter)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await HoldsAnywhereAsync(access, actor!.UserId, actor.CompanyId, PermissionCatalog.Codes.LedgerReportsView, http.RequestAborted)) return CompanyConfigurationEndpoints.Error(403, "forbidden");
        if (Parse(http.Request, SummaryParams, true, out var q) is { } bad) return bad;
        if (LedgerReportEndpoints.IsExport(q.Format))
            return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, q.Format!, q.Columns, $"branch-summary-{D(q.From)}-{D(q.To)}", async () =>
            {
                var r = await svc.BranchSummaryAsync(actor.UserId, actor.CompanyId, q.From, q.To, q.BranchId, true, http.RequestAborted, q.ExcludeClosing);
                return r.IsOk ? ConfigResult<ReportDocument>.Ok(OperationalReportDocuments.Dimension(r.Value!, q.BranchId)) : new ConfigResult<ReportDocument>(r.Status, r.Code, null, r.Fields, r.CurrentRevision);
            }, q.Lang);
        var res = await svc.BranchSummaryAsync(actor.UserId, actor.CompanyId, q.From, q.To, q.BranchId, false, http.RequestAborted, q.ExcludeClosing);
        return CompanyConfigurationEndpoints.Map(res, Dimension);
    }

    private static async Task<IResult> CostCenterSummary(HttpContext http, AccessService access, LedgerReportManagementService svc, ReportExportService exporter)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await HoldsAnywhereAsync(access, actor!.UserId, actor.CompanyId, PermissionCatalog.Codes.LedgerReportsView, http.RequestAborted)) return CompanyConfigurationEndpoints.Error(403, "forbidden");
        if (Parse(http.Request, CostCenterParams, true, out var q) is { } bad) return bad;
        if (LedgerReportEndpoints.IsExport(q.Format))
            return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, q.Format!, q.Columns, $"cost-center-summary-{D(q.From)}-{D(q.To)}", async () =>
            {
                var r = await svc.CostCenterSummaryAsync(actor.UserId, actor.CompanyId, q.From, q.To, q.BranchId, q.CostCenterId, true, http.RequestAborted, q.ExcludeClosing);
                return r.IsOk ? ConfigResult<ReportDocument>.Ok(OperationalReportDocuments.Dimension(r.Value!, q.BranchId, q.CostCenterId)) : new ConfigResult<ReportDocument>(r.Status, r.Code, null, r.Fields, r.CurrentRevision);
            }, q.Lang);
        var res = await svc.CostCenterSummaryAsync(actor.UserId, actor.CompanyId, q.From, q.To, q.BranchId, q.CostCenterId, false, http.RequestAborted, q.ExcludeClosing);
        return CompanyConfigurationEndpoints.Map(res, Dimension);
    }

    private static object Dimension(DimensionSummaryView v) => new
    {
        dimension = v.Dimension, from = D(v.From), to = D(v.To), baseCurrency = v.BaseCurrency,
        totals = new { opening = M(v.TotalOpening), debit = M(v.TotalDebit), credit = M(v.TotalCredit), closing = M(v.TotalClosing) },
        rows = v.Rows.Select(r => new { id = r.Id, code = r.Code, nameAr = r.NameAr, nameEn = r.NameEn, opening = M(r.OpeningBalance), debit = M(r.PeriodDebit), credit = M(r.PeriodCredit), closing = M(r.ClosingBalance) }),
    };

    private static async Task<IResult> Tax(HttpContext http, AccessService access, TaxReportManagementService svc, ReportExportService exporter)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await HoldsAnywhereAsync(access, actor!.UserId, actor.CompanyId, PermissionCatalog.Codes.TaxView, http.RequestAborted)) return CompanyConfigurationEndpoints.Error(403, "forbidden");
        if (Parse(http.Request, TaxParams, true, out var q) is { } bad) return bad;
        if (LedgerReportEndpoints.IsExport(q.Format))
            return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, q.Format!, q.Columns, $"tax-report-{D(q.From)}-{D(q.To)}", async () =>
            {
                var r = await svc.ReportAsync(actor.UserId, actor.CompanyId, q.From, q.To, q.BranchId, q.DocType, http.RequestAborted);
                return r.IsOk ? ConfigResult<ReportDocument>.Ok(OperationalReportDocuments.Tax(r.Value!, q.DocType, q.BranchId)) : new ConfigResult<ReportDocument>(r.Status, r.Code, null, r.Fields, r.CurrentRevision);
            }, q.Lang);
        var res = await svc.ReportAsync(actor.UserId, actor.CompanyId, q.From, q.To, q.BranchId, q.DocType, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(res, v => new
        {
            from = D(v.From), to = D(v.To), includedDocuments = v.IncludedDocuments,
            excludedDocumentIds = v.ExcludedDocumentIds,
            rows = v.Rows.Select(r => new { docType = r.DocType, currency = r.Currency, taxId = r.TaxId, taxCode = r.TaxCode, treatment = r.Treatment.ToString(), ratePercent = r.RatePercent.ToString(CultureInfo.InvariantCulture), documents = r.Documents, @base = M(r.Base), amount = M(r.Amount) }),
            totals = v.Totals.Select(t => new { docType = t.DocType, currency = t.Currency, documents = t.Documents, net = M(t.Net), tax = M(t.Tax), gross = M(t.Gross) }),
        });
    }
}
