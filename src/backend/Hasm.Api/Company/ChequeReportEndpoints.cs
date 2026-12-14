using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Api.Company;

/// <summary>
/// GET /api/v1/company/cheques/report (Phase 3.19 g, cheque half; contract <c>docs/api-contracts/cheque-report.md</c>). The cheque register as a downloadable report (csv, xlsx, pdf) through the shared export service (audit, export gate,
/// row limits). READ-ONLY and non-posting (the cheque policy stays disabled, D-214/R-01), no-store, company only from the session, unknown query parameter = <c>400 invalid_request</c>, permission BEFORE parameters (403 before 400).
/// Authorization is inside <see cref="ChequeReadService"/> on every page (<c>company.cheques.view</c>, branch-scoped: a hidden branch is never in a row or a total). The list screen stays <c>GET /cheques</c>. The bank-reconciliation reports (3.20) are not here.
/// </summary>
public static class ChequeReportEndpoints
{
    private static readonly string[] Allowed = ["state", "direction", "branchId", "partyId", "dueFrom", "dueTo", "openOnly", "format", "columns", "lang"];

    public static void MapChequeReportEndpoints(this WebApplication app)
    {
        app.MapGroup("/api/v1/company/cheques").RequireAuthorization().MapGet("/report", Report);
    }

    private static IResult Invalid(string field) => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code = "invalid" } } }, statusCode: 400);
    private static string? Opt(IQueryCollection q, string name) => q[name].ToString() is { Length: > 0 } v ? v : null;

    private static async Task<IResult> Report(HttpContext http, Hasm.Infrastructure.Access.AccessService access, ChequeReadService read, ChequeReportService svc, ReportExportService exporter, TimeProvider clock)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await read.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return CompanyConfigurationEndpoints.Error(403, "forbidden");
        if (ChequeReadEndpoints.Unknown(http.Request, Allowed) is { } u) return Invalid(u);
        var q = http.Request.Query;
        ChequeState? state = null;
        if (Opt(q, "state") is { } st)
        {
            state = Enum.GetValues<ChequeState>().Cast<ChequeState?>().FirstOrDefault(v => StateName(v!.Value) == st);
            if (state is null) return Invalid("state");
        }
        ChequeDirection? dir = null;
        if (Opt(q, "direction") is { } dr)
        {
            dir = dr switch { "incoming" => ChequeDirection.Incoming, "outgoing" => ChequeDirection.Outgoing, _ => null };
            if (dir is null) return Invalid("direction");
        }
        if (!ChequeReadEndpoints.TryGuid(Opt(q, "branchId"), out var branch)) return Invalid("branchId");
        if (!ChequeReadEndpoints.TryGuid(Opt(q, "partyId"), out var party)) return Invalid("partyId");
        if (!ChequeReadEndpoints.TryDate(Opt(q, "dueFrom"), out var from)) return Invalid("dueFrom");
        if (!ChequeReadEndpoints.TryDate(Opt(q, "dueTo"), out var to)) return Invalid("dueTo");
        var openOnly = false;
        if (Opt(q, "openOnly") is { } o && !bool.TryParse(o, out openOnly)) return Invalid("openOnly");
        var format = Opt(q, "format"); var columns = Opt(q, "columns"); var lang = Opt(q, "lang");
        if (format is { Length: > 8 } || columns is { Length: > 500 }) return Invalid("format");
        if (lang is not null && lang is not ("ar" or "en")) return Invalid("lang");
        if (!LedgerReportEndpoints.IsExport(format)) return CompanyConfigurationEndpoints.Error(400, "format_required");   // the list screen is GET /cheques
        var filter = new ChequeListQuery(state, dir, branch, party, from, to, openOnly);
        var stem = $"cheque-register-{DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime):yyyy-MM-dd}";
        return await LedgerReportEndpoints.ExportAsync(http, exporter, actor.CompanyId, actor.UserId, format!, columns, stem, () => svc.DocumentAsync(actor.UserId, actor.CompanyId, filter, http.RequestAborted), lang);
    }

    private static string StateName(ChequeState s) => s switch { ChequeState.Portfolio => "portfolio", ChequeState.Deposited => "deposited", ChequeState.UnderCollection => "under_collection", ChequeState.Collected => "collected", ChequeState.Returned => "returned", ChequeState.Cancelled => "cancelled", ChequeState.Endorsed => "endorsed", _ => throw new InvalidOperationException("unmapped cheque state " + s) };
}
