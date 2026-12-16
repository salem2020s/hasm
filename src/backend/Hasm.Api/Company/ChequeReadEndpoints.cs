using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Api.Company;

public static class ChequeReadSetup
{
    public static IServiceCollection AddHasmChequeRead(this IServiceCollection services)
    {
        services.AddSingleton(sp => new ChequeReadService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<TimeProvider>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/cheques (Phase 3.19 read slice; contract <c>docs/api-contracts/cheques-receivables-read.md</c>). READ-ONLY: the register has no write route. The company comes ONLY from the session; every call is authorized inside
/// <see cref="ChequeReadService"/> (<c>company.cheques.view</c>, BRANCH-scoped; a cheque of another branch answers like an unknown id); responses are <c>no-store</c>; an unknown query parameter is <c>400 invalid_request</c>.
/// Amounts are exact decimal strings, dates ISO-8601. Nothing here posts anything (D-214).
/// </summary>
public static class ChequeReadEndpoints
{
    private static readonly string[] ListParams = ["state", "direction", "branchId", "partyId", "dueFrom", "dueTo", "openOnly", "offset", "limit"];
    private static readonly string[] DueParams = ["asOf", "days", "branchId", "direction", "offset", "limit"];

    public static void MapChequeReadEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/cheques").RequireAuthorization();
        g.MapGet("", List);
        g.MapGet("/due-soon", DueSoon);
        g.MapGet("/{id:guid}", Get);
    }

    private static string Dec(decimal d) => d.ToString("0.######", CultureInfo.InvariantCulture);
    internal static string StateName(ChequeState s) => s switch { ChequeState.Portfolio => "portfolio", ChequeState.Deposited => "deposited", ChequeState.UnderCollection => "under_collection", ChequeState.Collected => "collected", ChequeState.Returned => "returned", ChequeState.Cancelled => "cancelled", _ => "endorsed" };
    private static string DirName(ChequeDirection d) => d == ChequeDirection.Incoming ? "incoming" : "outgoing";

    internal static object Body(ChequeView c) => new
    {
        id = c.Id, direction = DirName(c.Direction), state = StateName(c.State), branchId = c.BranchId, bankName = c.BankName, chequeNumber = c.ChequeNumber, partyId = c.PartyId, currency = c.CurrencyCode,
        amount = Dec(c.Amount), issueDate = c.IssueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), dueDate = c.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), revision = c.Revision, createdAtUtc = c.CreatedAtUtc, updatedAtUtc = c.UpdatedAtUtc,
    };

    internal static object TransitionBody(ChequeTransitionView t) => new { id = t.Id, fromState = StateName(t.FromState), toState = StateName(t.ToState), actorId = t.ActorId, occurredAtUtc = t.OccurredAtUtc, note = t.Note };

    private static IResult Invalid(string field) => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code = "invalid" } } }, statusCode: 400);

    /// <summary>The first query parameter that is not allowed, or null.</summary>
    internal static string? Unknown(HttpRequest r, string[] allowed) => r.Query.Keys.FirstOrDefault(k => !allowed.Contains(k, StringComparer.Ordinal));

    internal static bool TryDate(string? s, out DateOnly? d) { d = null; if (s is null) return true; if (!DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var v)) return false; d = v; return true; }
    internal static bool TryInt(string? s, int dflt, out int v) { v = dflt; return s is null || int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v); }
    internal static bool TryGuid(string? s, out Guid? g) { g = null; if (s is null) return true; if (!Guid.TryParse(s, out var v)) return false; g = v; return true; }

    private static bool TryState(string? s, out ChequeState? st)
    {
        st = null; if (s is null) return true;
        foreach (var v in Enum.GetValues<ChequeState>()) if (StateName(v) == s) { st = v; return true; }
        return false;
    }

    private static bool TryDirection(string? s, out ChequeDirection? d) { d = s switch { "incoming" => ChequeDirection.Incoming, "outgoing" => ChequeDirection.Outgoing, _ => null }; return s is null || d is not null; }

    private static async Task<IResult> List(HttpContext http, AccessService access, ChequeReadService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return CompanyConfigurationEndpoints.Map(await svc.ListAsync(actor.UserId, actor.CompanyId, new ChequeListQuery(), http.RequestAborted), _ => new { });
        var q = http.Request.Query;
        if (Unknown(http.Request, ListParams) is { } u) return Invalid(u);
        if (!TryState(q["state"], out var state)) return Invalid("state");
        if (!TryDirection(q["direction"], out var dir)) return Invalid("direction");
        if (!TryGuid(q["branchId"], out var branch)) return Invalid("branchId");
        if (!TryGuid(q["partyId"], out var party)) return Invalid("partyId");
        if (!TryDate(q["dueFrom"], out var from)) return Invalid("dueFrom");
        if (!TryDate(q["dueTo"], out var to)) return Invalid("dueTo");
        if (!TryInt(q["offset"], 0, out var offset)) return Invalid("offset");
        if (!TryInt(q["limit"], ChequeReadService.DefaultLimit, out var limit)) return Invalid("limit");
        bool openOnly = false;
        if (q["openOnly"].ToString() is { Length: > 0 } o && !bool.TryParse(o, out openOnly)) return Invalid("openOnly");
        var r = await svc.ListAsync(actor!.UserId, actor.CompanyId, new ChequeListQuery(state, dir, branch, party, from, to, openOnly, offset, limit), http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, p => new { items = p.Items.Select(Body), total = p.Total, offset = p.Offset, limit = p.Limit });
    }

    private static async Task<IResult> DueSoon(HttpContext http, AccessService access, ChequeReadService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return CompanyConfigurationEndpoints.Map(await svc.ListAsync(actor.UserId, actor.CompanyId, new ChequeListQuery(), http.RequestAborted), _ => new { });
        var q = http.Request.Query;
        if (Unknown(http.Request, DueParams) is { } u) return Invalid(u);
        if (!TryDate(q["asOf"], out var asOf)) return Invalid("asOf");
        if (!TryInt(q["days"], ChequeReadService.DefaultDueDays, out var days)) return Invalid("days");
        if (!TryGuid(q["branchId"], out var branch)) return Invalid("branchId");
        if (!TryDirection(q["direction"], out var dir)) return Invalid("direction");
        if (!TryInt(q["offset"], 0, out var offset)) return Invalid("offset");
        if (!TryInt(q["limit"], ChequeReadService.DefaultLimit, out var limit)) return Invalid("limit");
        var r = await svc.DueSoonAsync(actor!.UserId, actor.CompanyId, asOf, days, branch, dir, offset, limit, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, p => new
        {
            asOf = p.AsOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), days = p.Days, horizon = p.Horizon.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            items = p.Items.Select(i => new { cheque = Body(i.Cheque), daysToDue = i.DaysToDue, overdue = i.DaysToDue < 0 }), total = p.Total, offset = p.Offset, limit = p.Limit,
        });
    }

    private static async Task<IResult> Get(Guid id, HttpContext http, AccessService access, ChequeReadService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return CompanyConfigurationEndpoints.Map(await svc.GetAsync(actor.UserId, actor.CompanyId, id, http.RequestAborted), _ => new { });
        if (http.Request.Query.Count > 0) return Invalid(http.Request.Query.Keys.First());
        return CompanyConfigurationEndpoints.Map(await svc.GetAsync(actor!.UserId, actor.CompanyId, id, http.RequestAborted), d => new { cheque = Body(d.Cheque), transitions = d.Transitions.Select(TransitionBody) });
    }
}
