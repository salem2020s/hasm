using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.DailyTransactions;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Api.Company;

public static class DailyTransactionSetup
{
    public static IServiceCollection AddHasmDailyTransactionReport(this IServiceCollection services)
    {
        services.AddSingleton(sp => new DailyTransactionService(sp.GetRequiredService<CompanyDatabaseResolver>()));
        services.AddSingleton(sp => new DailyTransactionManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<DailyTransactionService>()));
        return services;
    }
}

/// <summary>
/// GET /api/v1/company/document-reports/daily-transactions (Phase 3.13, REPORTING-REQUIREMENTS item 6; contract docs/api-contracts/daily-transaction-report.md). READ-ONLY; company only from the session; authorization inside the query before totals; <c>no-store</c>.
/// Functions only until wired.
/// </summary>
public static class DailyTransactionEndpoints
{
    private static readonly string[] Allowed = ["from", "to", "partyId", "representativeId", "warehouseId", "branchId", "docType", "status", "offset", "limit", "format", "columns", "lang"];
    public const int MaxLimit = 1000;

    public static void MapDailyTransactionEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/document-reports").RequireAuthorization();
        g.MapGet("/daily-transactions", Get);
    }

    private static DailyStatusFilter? ParseStatus(string? s) => s switch { null or "approved" => DailyStatusFilter.Approved, "draft" => DailyStatusFilter.Draft, "submitted" => DailyStatusFilter.Submitted, "rejected" => DailyStatusFilter.Rejected, "cancelled" => DailyStatusFilter.Cancelled, "all" => DailyStatusFilter.All, _ => null };

    private static async Task<IResult> Get(HttpContext http, AccessService access, DailyTransactionManagementService svc, ReportExportService exporter)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        var req = http.Request;
        if (Lw14Http.Unknown(req, Allowed) is { } u) return Lw14Http.Bad(u);
        var names = new[] { "from", "to", "partyId", "representativeId", "branchId", "docType", "status", "offset", "limit", "format" };
        var v = new string?[names.Length];
        for (var i = 0; i < names.Length; i++) { v[i] = Lw14Http.One(req, names[i], out var bad); if (bad) return Lw14Http.Bad(names[i], "repeated"); }
        if (v[0] is null) return Lw14Http.Bad("from", "required");
        if (v[1] is null) return Lw14Http.Bad("to", "required");
        if (!Lw14Http.TryDate(v[0], out var from) || from is null) return Lw14Http.Bad("from", "invalid_date");
        if (!Lw14Http.TryDate(v[1], out var to) || to is null) return Lw14Http.Bad("to", "invalid_date");
        if (!Lw14Http.TryGuid(v[2], out var party)) return Lw14Http.Bad("partyId");
        if (!Lw14Http.TryGuid(v[3], out var rep)) return Lw14Http.Bad("representativeId");
        if (!Lw14Http.TryGuid(v[4], out var branch)) return Lw14Http.Bad("branchId");
        if (!Lw14Http.TryGuids(req.Query["warehouseId"], 50, out var warehouses)) return Lw14Http.Bad("warehouseId");
        var docType = v[5];
        if (docType is not null && !DailyTransactionTypes.All.Contains(docType)) return Lw14Http.Bad("docType", "invalid_doc_type");
        if (ParseStatus(v[6]) is not { } status) return Lw14Http.Bad("status", "invalid_status");
        if (ListParameters.TryParsePage(v[7], v[8], 200, MaxLimit, out var offset, out var limit) is { } badPage) return Lw14Http.Bad(badPage);
        var format = v[9];
        if (Lw14Http.ExportOptionsInvalid(req, format) is { } badOption) return Lw14Http.Bad(badOption);
        var query = new DailyTransactionQuery(from.Value, to.Value, party, rep, warehouses, branch, docType, status);
        if (LedgerReportEndpoints.IsExport(format) && !await Lw14Http.HoldsExportAsync(access, actor!.UserId, actor.CompanyId, "company.documentreports.export", true, http.RequestAborted)) return Results.Json(new { error = "forbidden" }, statusCode: 403);
        if (LedgerReportEndpoints.IsExport(format))
            return await LedgerReportEndpoints.ExportAsync(http, exporter, actor!.CompanyId, actor.UserId, format!, req.Query["columns"], $"daily-transactions-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}",
                async () => { var r = await svc.ReadAsync(actor.UserId, actor.CompanyId, query, http.RequestAborted); return r.IsOk ? ConfigResult<ReportDocument>.Ok(DailyTransactionDocuments.Create(r.Value!)) : ConfigResult<ReportDocument>.Fail(r.Status, r.Code!, null); }, req.Query["lang"]);
        return CompanyConfigurationEndpoints.Map(await svc.ReadAsync(actor!.UserId, actor.CompanyId, query, http.RequestAborted), r => new
        {
            from = Lw14Http.Day(from.Value), to = Lw14Http.Day(to.Value), periodBasis = "document_date", status = status.ToString().ToLowerInvariant(), complete = r.Complete, unverifiedDocumentIds = r.UnverifiedDocumentIds, provisionalDocuments = r.ProvisionalDocuments,
            total = r.Documents.Count, offset, limit,
            documents = r.Documents.Skip(offset).Take(limit).Select(d => new
            {
                documentId = d.DocumentId, docType = d.DocType, family = d.Family, officialNumber = d.OfficialNumber, documentDate = Lw14Http.Day(d.DocumentDate), branchId = d.BranchId, partyId = d.PartyId, currency = d.Currency,
                status = d.StatusLabel, provisional = d.Provisional, net = d.Net is { } n ? Lw14Http.Dec(n) : null, tax = d.Tax is { } t ? Lw14Http.Dec(t) : null, gross = d.Gross is { } g ? Lw14Http.Dec(g) : null,
            }).ToList(),
            summary = r.Summary.Select(s => new { family = s.Family, docType = s.DocType, currency = s.Currency, documents = s.Documents, net = Lw14Http.Dec(s.Net), tax = Lw14Http.Dec(s.Tax), gross = Lw14Http.Dec(s.Gross) }).ToList(),
        });
    }
}
