using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.DocumentReports;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Api.Company;

/// <summary>Strict query helpers shared by the LW-M14 read endpoints (an unknown or malformed parameter is <c>400 validation_failed</c> naming the field; nothing is silently dropped).</summary>
internal static class Lw14Http
{
    /// <summary>D-638 (C1b review M-2): csv/xlsx/pdf output of the wired LW-M14 reports needs the dedicated export code IN ADDITION to the view permissions of the read. The code is in no preset, so nobody holds it today (fail closed). <paramref name="anyScope"/>: the code is held at any scope (the data is still restricted by the view permissions per branch); otherwise it must be held company-wide.</summary>
    internal static async Task<bool> HoldsExportAsync(Hasm.Infrastructure.Access.AccessService access, Guid userId, Guid companyId, string code, bool anyScope, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        return anyScope ? eff.Grants.Any(g => g.Permissions.Contains(code)) : eff.Has(code, Hasm.Infrastructure.Access.ScopeTarget.Company);
    }

    internal static IResult Bad(string field, string code = "invalid") => Results.Json(new { error = "validation_failed", fields = new[] { new { field, code } } }, statusCode: 400);
    internal static string? Unknown(HttpRequest r, string[] allowed) => r.Query.Keys.FirstOrDefault(k => !allowed.Contains(k, StringComparer.Ordinal));
    /// <summary>A single-valued parameter: null when absent; sets <paramref name="bad"/> when repeated.</summary>
    internal static string? One(HttpRequest r, string name, out bool bad)
    {
        bad = false;
        var v = r.Query[name];
        if (v.Count == 0) return null;
        if (v.Count > 1) { bad = true; return null; }
        return v[0];
    }
    internal static bool TryDate(string? s, out DateOnly? d) { d = null; if (string.IsNullOrEmpty(s)) return true; if (!DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var v)) return false; d = v; return true; }
    internal static bool TryGuid(string? s, out Guid? g) { g = null; if (string.IsNullOrEmpty(s)) return true; if (!Guid.TryParse(s, out var v) || v == Guid.Empty) return false; g = v; return true; }
    internal static bool TryGuids(Microsoft.Extensions.Primitives.StringValues values, int max, out List<Guid> list)
    {
        list = [];
        if (values.Count > max) return false;
        foreach (var s in values) { if (!Guid.TryParse(s, out var v) || v == Guid.Empty) return false; if (!list.Contains(v)) list.Add(v); }
        return true;
    }
    /// <summary>
    /// The export options <c>format</c>, <c>columns</c> and <c>lang</c>: the format must be json, csv, xlsx or pdf; <c>columns</c> and <c>lang</c> (en or ar) are meaningful only for an export and are refused otherwise; each is single-valued and bounded.
    /// Returns the name of the offending parameter or null.
    /// </summary>
    internal static string? ExportOptionsInvalid(HttpRequest r, string? format)
    {
        if (format is not null && !new[] { "json", "csv", "xlsx", "pdf" }.Contains(format, StringComparer.Ordinal)) return "format";
        var export = format is not null && format != "json";
        var columns = r.Query["columns"]; var lang = r.Query["lang"];
        if (columns.Count > 1 || (columns.Count == 1 && (!export || columns[0]!.Length > 500))) return "columns";
        if (lang.Count > 1 || (lang.Count == 1 && (!export || (lang[0] != "en" && lang[0] != "ar")))) return "lang";
        return null;
    }

    /// <summary>Exact decimal text without trailing zeros (culture independent).</summary>
    internal static string Dec(decimal d) => (d / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);
    internal static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public static class DocumentMovementSetup
{
    public static IServiceCollection AddHasmDocumentMovementReport(this IServiceCollection services)
    {
        services.AddSingleton(sp => new DocumentMovementService(sp.GetRequiredService<CompanyDatabaseResolver>()));
        services.AddSingleton(sp => new DocumentMovementManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<DocumentMovementService>()));
        return services;
    }
}

/// <summary>
/// GET /api/v1/company/document-reports/movement (Phase 3.13, REPORTING-REQUIREMENTS item 5; contract docs/api-contracts/document-movement-report.md). READ-ONLY. Company ONLY from the session; authorization (commercial view and the sales or purchasing
/// view, per branch) runs inside the query before paging and totals; <c>no-store</c>. Functions only until wired (DI helper and Map are called by Cloud).
/// </summary>
public static class DocumentMovementEndpoints
{
    private static readonly string[] Allowed = ["family", "docType", "partyId", "itemId", "itemGroupId", "warehouseId", "branchId", "from", "to", "groupBy", "view", "offset", "limit", "format", "columns", "lang"];
    public const int MaxLimit = 1000;

    /// <summary>Takes <see cref="IEndpointRouteBuilder"/> (a <c>WebApplication</c> is one), so Program.cs calls it exactly like the other Map methods and the test host can mount it on top of the real pipeline.</summary>
    public static void MapDocumentMovementEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/document-reports").RequireAuthorization();
        g.MapGet("/movement", Get);
    }

    internal static MovementGroupBy? ParseGroupBy(string? s) => s switch { null or "" or "none" => MovementGroupBy.None, "party" => MovementGroupBy.Party, "item" => MovementGroupBy.Item, "itemGroup" => MovementGroupBy.ItemGroup, "warehouse" => MovementGroupBy.Warehouse, "branch" => MovementGroupBy.Branch, _ => null };

    private static async Task<IResult> Get(HttpContext http, AccessService access, DocumentMovementManagementService svc, ReportExportService exporter)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        var req = http.Request;
        if (Lw14Http.Unknown(req, Allowed) is { } u) return Lw14Http.Bad(u);
        string?[] single = new string?[12]; var names = new[] { "family", "docType", "partyId", "itemId", "itemGroupId", "branchId", "from", "to", "groupBy", "view", "offset", "limit" };
        for (var i = 0; i < names.Length; i++) { single[i] = Lw14Http.One(req, names[i], out var bad); if (bad) return Lw14Http.Bad(names[i], "repeated"); }
        var format = Lw14Http.One(req, "format", out var badFormat); if (badFormat) return Lw14Http.Bad("format", "repeated");
        var family = single[0];
        if (family is not ("sales" or "purchase")) return Lw14Http.Bad("family", family is null ? "required" : "invalid_family");
        var docType = single[1];
        if (docType is not null && DocumentSnapshotVerifier.FamilyOf(docType) != family) return Lw14Http.Bad("docType", "invalid_doc_type");
        if (!Lw14Http.TryGuid(single[2], out var party)) return Lw14Http.Bad("partyId");
        if (!Lw14Http.TryGuid(single[3], out var item)) return Lw14Http.Bad("itemId");
        if (!Lw14Http.TryGuid(single[4], out var group)) return Lw14Http.Bad("itemGroupId");
        if (!Lw14Http.TryGuid(single[5], out var branch)) return Lw14Http.Bad("branchId");
        if (!Lw14Http.TryGuids(req.Query["warehouseId"], 50, out var warehouses)) return Lw14Http.Bad("warehouseId");
        if (single[6] is null) return Lw14Http.Bad("from", "required");
        if (single[7] is null) return Lw14Http.Bad("to", "required");
        if (!Lw14Http.TryDate(single[6], out var from) || from is null) return Lw14Http.Bad("from", "invalid_date");
        if (!Lw14Http.TryDate(single[7], out var to) || to is null) return Lw14Http.Bad("to", "invalid_date");
        if (ParseGroupBy(single[8]) is not { } by) return Lw14Http.Bad("groupBy", "invalid_group_by");
        var detail = single[9] is null or "detail"; if (!detail && single[9] != "summary") return Lw14Http.Bad("view", "invalid_view");
        if (ListParameters.TryParsePage(single[10], single[11], 200, MaxLimit, out var offset, out var limit) is { } badPage) return Lw14Http.Bad(badPage);
        if (Lw14Http.ExportOptionsInvalid(req, format) is { } badOption) return Lw14Http.Bad(badOption);
        var query = new DocumentMovementQuery(family, docType, party, item, group, warehouses, branch, from.Value, to.Value);
        if (LedgerReportEndpoints.IsExport(format) && !await Lw14Http.HoldsExportAsync(access, actor!.UserId, actor.CompanyId, "company.documentreports.export", true, http.RequestAborted)) return Results.Json(new { error = "forbidden" }, statusCode: 403);
        if (LedgerReportEndpoints.IsExport(format))
            return await LedgerReportEndpoints.ExportAsync(http, exporter, actor!.CompanyId, actor.UserId, format!, req.Query["columns"], $"document-movement-{family}-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}",
                async () => { var r = await svc.ReadAsync(actor.UserId, actor.CompanyId, query, http.RequestAborted); return r.IsOk ? Hasm.Infrastructure.CompanyConfiguration.ConfigResult<ReportDocument>.Ok(DocumentMovementDocuments.Create(r.Value!, by, detail)) : Hasm.Infrastructure.CompanyConfiguration.ConfigResult<ReportDocument>.Fail(r.Status, r.Code!); }, req.Query["lang"]);
        var res = await svc.ReadAsync(actor!.UserId, actor.CompanyId, query, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(res, v =>
        {
            var groups = by == MovementGroupBy.None ? [] : DocumentMovementCalculator.Groups(v.Lines, by);
            var paged = detail ? (object)v.Lines.Skip(offset).Take(limit).Select(Line).ToList() : groups.Skip(offset).Take(limit).Select(Group).ToList();
            return new
            {
                family, docType, from = Lw14Http.Day(from.Value), to = Lw14Http.Day(to.Value), periodBasis = "document_date", groupBy = by.ToString().ToLowerInvariant() == "itemgroup" ? "itemGroup" : by.ToString().ToLowerInvariant(), view = detail ? "detail" : "summary",
                complete = v.Complete, unverifiedDocumentIds = v.UnverifiedDocumentIds, includedDocuments = v.IncludedDocuments, itemGroupClassification = "live",
                total = detail ? v.Lines.Count : groups.Count, offset, limit, rows = detail ? paged : null, groups = detail ? null : paged,
                subtotals = detail && by != MovementGroupBy.None ? groups.Select(Group).ToList() : null,
                totals = v.Totals.Select(t => new { docType = t.DocType, currency = t.Currency, documents = t.Documents, lines = t.Lines, quantity = Lw14Http.Dec(t.Quantity), mixedUnits = t.MixedUnits, net = Lw14Http.Dec(t.Net), tax = Lw14Http.Dec(t.Tax), gross = Lw14Http.Dec(t.Gross) }).ToList(),
            };
        });
    }

    private static object Line(MovementLine l) => new { documentId = l.DocumentId, docType = l.DocType, officialNumber = l.OfficialNumber, documentDate = Lw14Http.Day(l.DocumentDate), branchId = l.BranchId, partyId = l.PartyId, currency = l.Currency, lineNo = l.LineNo, itemId = l.ItemId, unitId = l.UnitId, itemGroupId = l.ItemGroupId, warehouseId = l.WarehouseId, quantity = Lw14Http.Dec(l.Quantity), net = Lw14Http.Dec(l.Net), tax = Lw14Http.Dec(l.Tax), gross = Lw14Http.Dec(l.Gross) };
    private static object Group(MovementGroup g) => new { docType = g.DocType, currency = g.Currency, key = g.Key, documents = g.Documents, lines = g.Lines, quantity = Lw14Http.Dec(g.Quantity), mixedUnits = g.MixedUnits, net = Lw14Http.Dec(g.Net), tax = Lw14Http.Dec(g.Tax), gross = Lw14Http.Dec(g.Gross) };
}
