using Hasm.Api.Hosting;
using System.Globalization;
using System.Text.Json;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Api;

namespace Hasm.Api.Company;

/// <summary>
/// Phase 3.21 recurring run MANAGEMENT API (contract <c>docs/api-contracts/recurring-documents.md</c>): lists and reads RUN ledger rows of a template, retries a Failed run through the ledger service, and previews the due cycles of a rule
/// supplied in the request (pure, writes nothing). There is no template or schedule table (migration 0073 holds only <c>recurring_run</c>), hence no "list schedules" and no "skip"; and NO route claims a cycle or produces a document.
/// Company and actor come only from the server session; no-store; unknown query/body properties are refused.
/// </summary>
public static class RecurringEndpoints
{
    private const string Base = "/api/v1/company/recurring";
    private static readonly string[] NoQuery = [];
    private static readonly string[] ListQuery = ["status", "limit", "offset"];
    private static readonly string[] RuleProps = ["unit", "every", "start", "end"];

    public static void MapRecurringEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Base).RequireAuthorization();
        g.MapGet("/templates/{templateId:guid}/runs", ListRuns);
        g.MapGet("/runs/{runId:guid}", GetRun);
        g.MapPost("/runs/{runId:guid}/retry", Retry).WithMetadata(RequestLimits.Action);
        g.MapPost("/templates/{templateId:guid}/preview", Preview).WithMetadata(RequestLimits.Action);
    }

    private static async Task<IResult> ListRuns(Guid templateId, HttpContext http, IRecurringAccess access, HttpRecurringPrincipalSource principals, RecurringRunLedgerService ledger)
    {
        var (p, failure) = await RecurringGate.Begin(http, access, principals, RecurringApiPermissions.View);
        if (failure is not null) return failure;
        if (RecurringGate.Unknown(http.Request, ListQuery) is { } u) return RecurringGate.Invalid(u);
        var q = http.Request.Query;
        int limit = 50, offset = 0; RecurringRunStatus? status = null;
        if (q.ContainsKey("limit") && (!int.TryParse(q["limit"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit is < 1 or > 500)) return RecurringGate.Invalid("limit");
        if (q.ContainsKey("offset") && (!int.TryParse(q["offset"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset < 0)) return RecurringGate.Invalid("offset");
        if (q.ContainsKey("status"))
        {
            status = q["status"].ToString() switch { "claimed" => RecurringRunStatus.Claimed, "produced" => RecurringRunStatus.Produced, "failed" => RecurringRunStatus.Failed, _ => null };
            if (status is null) return RecurringGate.Invalid("status");
        }
        var all = await ledger.ListAsync(p!.CompanyId, templateId, http.RequestAborted);
        var filtered = status is null ? all : all.Where(r => r.Status == status).ToList();
        return Results.Json(new { items = filtered.Skip(offset).Take(limit).Select(RecurringApiBodies.Run), total = filtered.Count, limit, offset });
    }

    private static async Task<IResult> GetRun(Guid runId, HttpContext http, IRecurringAccess access, HttpRecurringPrincipalSource principals, RecurringRunLedgerService ledger)
    {
        var (p, failure) = await RecurringGate.Begin(http, access, principals, RecurringApiPermissions.View);
        if (failure is not null) return failure;
        if (RecurringGate.Unknown(http.Request, NoQuery) is { } u) return RecurringGate.Invalid(u);
        var run = await ledger.GetAsync(p!.CompanyId, runId, http.RequestAborted);
        if (run is null) return RecurringGate.Error(404, "recurring_run_not_found");
        return new CompanyConfigurationEndpoints.EtagResult(run.Revision, RecurringApiBodies.Run(run));
    }

    /// <summary>DISABLED (fail closed): answers 501 <c>recurring_retry_not_available</c> after the permission and request-shape checks, writes nothing (review M-3 of LW-M12).</summary>
    private static async Task<IResult> Retry(Guid runId, HttpContext http, IRecurringAccess access, HttpRecurringPrincipalSource principals, RecurringRunLedgerService ledger)
    {
        var (p, failure) = await RecurringGate.Begin(http, access, principals, RecurringApiPermissions.Retry);
        if (failure is not null) return failure;
        if (RecurringGate.Unknown(http.Request, NoQuery) is { } u) return RecurringGate.Invalid(u);
        if (await RecurringGate.HasBody(http)) return RecurringGate.Invalid("body", "not_allowed");
        // review M-3 of LW-M12: FAIL CLOSED. The ledger's RetryAsync moves a Failed run to Claimed, but nothing in the engine produces a document for a manually re-claimed run: it would sit in flight for the claim window, be failed
        // again as claim_expired (the real failure reason lost) and burn an attempt. A truthful retry needs an engine-side requeue, which is a separate slice (owner decision N-321-1/2); until then the route authorizes, validates and answers 501.
        _ = (ledger, p, runId);
        return RecurringGate.Error(501, "recurring_retry_not_available");
    }

    private static bool TryDate(JsonElement o, string name, out DateOnly d)
    {
        d = default;
        return o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && DateOnly.TryParseExact(v.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
    }

    /// <summary>Dry run: body <c>{rule:{unit,every,start,end?}, timeZoneId, catchUpWindowDays?, maxCycles?}</c>. Cycles already in the run ledger of the template are excluded, exactly as a pass does. Writes nothing.</summary>
    private static async Task<IResult> Preview(Guid templateId, HttpContext http, IRecurringAccess access, HttpRecurringPrincipalSource principals, RecurringRunLedgerService ledger, TimeProvider clock)
    {
        var (p, failure) = await RecurringGate.Begin(http, access, principals, RecurringApiPermissions.View);
        if (failure is not null) return failure;
        if (RecurringGate.Unknown(http.Request, NoQuery) is { } u) return RecurringGate.Invalid(u);
        var (doc, bad) = await RecurringGate.ReadObject(http, ["rule", "timeZoneId", "catchUpWindowDays", "maxCycles"]);
        if (bad is not null) return bad;
        using (doc)
        {
            var o = doc!.RootElement;
            if (!o.TryGetProperty("rule", out var rj) || rj.ValueKind != JsonValueKind.Object) return RecurringGate.Invalid("rule");
            foreach (var prop in rj.EnumerateObject()) if (!RuleProps.Contains(prop.Name)) return RecurringGate.Invalid("rule." + prop.Name, "unknown_property");
            RecurrenceUnit unit;
            if (!rj.TryGetProperty("unit", out var uj) || uj.ValueKind != JsonValueKind.String) return RecurringGate.Invalid("rule.unit");
            switch (uj.GetString()) { case "day": unit = RecurrenceUnit.Day; break; case "week": unit = RecurrenceUnit.Week; break; case "month": unit = RecurrenceUnit.Month; break; case "year": unit = RecurrenceUnit.Year; break; default: return RecurringGate.Invalid("rule.unit"); }
            if (!rj.TryGetProperty("every", out var ej) || ej.ValueKind != JsonValueKind.Number || !ej.TryGetInt32(out var every)) return RecurringGate.Invalid("rule.every");
            if (!TryDate(rj, "start", out var start)) return RecurringGate.Invalid("rule.start");
            DateOnly? end = null;
            if (rj.TryGetProperty("end", out var endj) && endj.ValueKind != JsonValueKind.Null) { if (!TryDate(rj, "end", out var e)) return RecurringGate.Invalid("rule.end"); end = e; }
            var rule = new RecurrenceRule(unit, every, start, end);
            if (!rule.IsValid) return RecurringGate.Invalid("rule", "recurring_rule_invalid");
            if (!o.TryGetProperty("timeZoneId", out var tz) || tz.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(tz.GetString()) || tz.GetString()!.Length > 64) return RecurringGate.Invalid("timeZoneId");
            int window = 0, max = 31;
            if (o.TryGetProperty("catchUpWindowDays", out var wj) && (wj.ValueKind != JsonValueKind.Number || !wj.TryGetInt32(out window) || window is < 0 or > 3660)) return RecurringGate.Invalid("catchUpWindowDays");
            if (o.TryGetProperty("maxCycles", out var mj) && (mj.ValueKind != JsonValueKind.Number || !mj.TryGetInt32(out max) || max is < 1 or > 1000)) return RecurringGate.Invalid("maxCycles");
            var done = (await ledger.ListAsync(p!.CompanyId, templateId, http.RequestAborted)).Select(r => r.CycleIndex).ToHashSet();
            var result = RecurringPreview.Compute(rule, tz.GetString()!, clock.GetUtcNow(), window, max, done);
            return result.Status switch
            {
                "invalid_time_zone" => RecurringGate.Invalid("timeZoneId", "invalid_time_zone"),
                "scan_limit_exceeded" => RecurringGate.Invalid("rule.start", "scan_limit_exceeded"),
                "invalid_input" => RecurringGate.Invalid("rule", "recurring_rule_invalid"),
                _ => Results.Json(RecurringApiBodies.Preview(result)),
            };
        }
    }
}
