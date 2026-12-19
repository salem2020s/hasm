using System.Globalization;
using Hasm.Api.Access;
using Hasm.Api.Auth;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Api.Company;

/// <summary>
/// GET /api/v1/aggregation/trial-balance?from=&amp;to= (Phase 3.24 (a), D-217: aggregation, NOT consolidation). The company list is resolved SERVER-SIDE from the caller's own active memberships (never from the request; there is
/// no company parameter), minus every company whose MFA policy this session does not satisfy. Each company is then read through the caller's own per-company ledger-report authorization, one company database at a time
/// (no cross-database SQL), the permission is re-read on every call, and a company the caller may not report on is absent without a trace (the same as a company that does not exist). Mixed base currencies are refused
/// (409 mixed_base_currency); at most <see cref="AggregationReportService.MaxCompanies"/> companies (400 invalid_selection). Amounts are exact decimal strings; every response is no-store; nothing is written and
/// no company data appears in an error. A total built from a branch- or cost-centre-limited grant is flagged (isPartialScope / hasPartialScope) and is not a group total.
/// </summary>
public static class AggregationEndpoints
{
    public const string ExportNotEnabledCode = "aggregation_export_not_enabled";
    private static readonly string[] AllowedParams = ["from", "to", "format", "columns", "lang"];

    public static void MapAggregationEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/aggregation").RequireAuthorization();
        g.MapGet("/trial-balance", TrialBalance);
    }

    private static string M(decimal v) => v.ToString("0.0000", CultureInfo.InvariantCulture);
    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<IResult> TrialBalance(DateOnly? from, DateOnly? to, HttpContext http, AccessService access, AggregationReportService svc)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession session) return AccessEndpoints.Error(401, "unauthenticated");
        if (http.Request.Query.Keys.Any(k => !AllowedParams.Contains(k, StringComparer.OrdinalIgnoreCase))) return AccessEndpoints.Error(400, "invalid_request");
        // DATA-04: the export of the aggregation is NOT enabled: it needs an export permission code that the catalogue does not have (request: docs/evidence/cloud-night-1/PERMISSION-REQUEST-DATA04-AGGREGATION-EXPORT.md) and a decision on the audit company of a multi-company file.
        // Fail closed, and decided BEFORE any company is read: a file is never produced, nothing is queried.
        if (http.Request.Query.ContainsKey("format") || http.Request.Query.ContainsKey("columns") || http.Request.Query.ContainsKey("lang")) return AccessEndpoints.Error(501, ExportNotEnabledCode);
        if (from is null || to is null) return AccessEndpoints.Error(400, "invalid_range");
        // the caller's own active memberships, read ONCE; the MFA policy is then judged on exactly that final list (never on a second membership read), and a company whose policy the session does not satisfy
        // is omitted like any company the caller may not see. A session that carries the second-factor proof satisfies every company's policy.
        var ids = (await access.ListAccessibleCompaniesAsync(session.UserId, http.RequestAborted)).Distinct().Order().ToList();
        if (!(session.MfaState != MfaState.None && session.MfaVerifiedAtUtc is not null))
        {
            var policies = http.RequestServices.GetRequiredService<ICompanyMfaPolicyEvaluator>();
            var allowed = new List<Guid>();
            foreach (var c in ids) if (!await policies.RequiresMfaAsync(session.UserId, c, http.RequestAborted)) allowed.Add(c);
            ids = allowed;
        }
        if (ids.Count == 0) return AccessEndpoints.Error(403, "forbidden");
        // admission control (V-26, as the exports): bounded concurrent runs and per-user rate, refused before any company database is read
        var (admission, slot, retryAfter) = http.RequestServices.GetRequiredService<ExportGate>().TryEnter(session.UserId);
        if (slot is null)
        {
            http.Response.Headers.RetryAfter = retryAfter.ToString(CultureInfo.InvariantCulture);
            return AccessEndpoints.Error(429, admission == ExportAdmission.RateLimited ? "export_rate_limited" : "export_busy");
        }
        using var _ = slot;
        // the cap of 50 is applied by the service AFTER the per-company permission filter (a member of 51+ companies who may report on fewer is not refused)
        var r = await svc.TrialBalanceAsync(session.UserId, ids, from.Value, to.Value, http.RequestAborted);
        if (r.Status == ConfigStatus.Invalid && r.Code == "invalid_selection") return AccessEndpoints.Error(400, "invalid_selection");
        if (r.Status == ConfigStatus.Conflict && r.Code == AggregationReportService.UnavailableCode) return AccessEndpoints.Error(503, AggregationReportService.UnavailableCode);
        // QA-032: display names (projected, null = not projected yet) ONLY for companies that are in the result, i.e. the caller's own active memberships that passed the per-company report authorization; read from the same membership source, so a name is never disclosed to a non-member
        var names = r.IsOk ? (await access.ListAccessibleCompanySummariesAsync(session.UserId, http.RequestAborted)).GroupBy(x => x.Id).ToDictionary(x => x.Key, x => x.First()) : [];
        return CompanyConfigurationEndpoints.Map(r, v => new
        {
            from = D(v.From), to = D(v.To), baseCurrency = v.BaseCurrency, hasPartialScope = v.HasPartialScope,
            totals = new { opening = M(v.TotalOpening), debit = M(v.TotalDebit), credit = M(v.TotalCredit), closing = M(v.TotalClosing) },
            companies = v.Companies.Select(c => new
            {
                companyId = c.CompanyId, nameAr = names.TryGetValue(c.CompanyId, out var n) ? n.NameAr : null, nameEn = n?.NameEn, baseCurrency = c.BaseCurrency, isPartialScope = c.IsPartialScope,
                totals = new { opening = M(c.TotalOpening), debit = M(c.TotalDebit), credit = M(c.TotalCredit), closing = M(c.TotalClosing) },
            }),
        });
    }
}
