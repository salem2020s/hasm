using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.InterBranch.Api;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Api.Company;

public static class InterBranchSetup
{
    public static IServiceCollection AddHasmInterBranch(this IServiceCollection services)
    {
        services.AddSingleton(sp => new ClearingBalanceReadService(sp.GetRequiredService<LedgerReportManagementService>(), sp.GetRequiredService<CompanyDatabaseResolver>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/inter-branch (Phase 3.22 slice; contract <c>docs/api-contracts/inter-branch-clearing-balance.md</c>). REPORT ONLY: reads posted journal lines of the clearing accounts the CALLER names, writes nothing, posts nothing (D-214),
/// stores no mapping and assumes no default account (AR-35, owner item P11, is open). The company comes only from the session; the permission is <c>company.ledgerreports.view</c> (branch scoped, judged before the query). Responses are <c>no-store</c>.
/// </summary>
public static class InterBranchEndpoints
{
    public const string Root = "/api/v1/company/inter-branch";

    public static void MapInterBranchEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Root).RequireAuthorization();
        g.MapGet("/clearing-balance", ClearingBalance);
    }

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Dec(decimal v) => v.ToString("0.0000", CultureInfo.InvariantCulture);

    /// <summary>The body: decimals as exact strings (4 decimals, invariant culture), ids and dates as strings.</summary>
    public static object Body(ClearingBalanceView v) => new
    {
        from = D(v.From), to = D(v.To), partialScope = v.PartialScope,
        accounts = v.Accounts.Select(a => new
        {
            accountId = a.AccountId, currency = a.Currency, total = Dec(a.Total), netsToZero = a.NetsToZero,
            byBranch = a.ByBranch.Select(b => new { branchId = b.BranchId, net = Dec(b.Net) }),
        }),
        noActivityAccounts = v.NoActivityAccounts,
    };

    public sealed record Query(DateOnly From, DateOnly To, IReadOnlyList<Guid> AccountIds);

    /// <summary>Strict parse: exactly <c>from</c>, <c>to</c> (single ISO dates, required) and one or more <c>accountIds</c> (each a canonical guid); no other key. Returns the offending field and code on failure.</summary>
    public static (Query? Query, string? Field, string? Code) ParseQuery(IQueryCollection q)
    {
        foreach (var key in q.Keys) if (key is not ("from" or "to" or "accountIds")) return (null, "query", "invalid");
        if (!TryDate(q, "from", out var from, out var code)) return (null, "from", code);
        if (!TryDate(q, "to", out var to, out code)) return (null, "to", code);
        if (!q.TryGetValue("accountIds", out var ids) || ids.Count == 0) return (null, "accountIds", "required");
        if (ids.Count > 200) return (null, "accountIds", "too_many");
        var list = new List<Guid>();
        foreach (var s in ids) { if (s is null || s.Length != 36 || !Guid.TryParseExact(s, "D", out var g)) return (null, "accountIds", "invalid"); list.Add(g); }
        return (new Query(from, to, list), null, null);
    }

    private static bool TryDate(IQueryCollection q, string name, out DateOnly date, out string code)
    {
        date = default; code = "required";
        if (!q.TryGetValue(name, out var v)) return false;
        code = "invalid";
        return v.Count == 1 && DateOnly.TryParseExact(v[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static async Task<IResult> ClearingBalance(HttpContext http, AccessService access, ClearingBalanceReadService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return CompanyConfigurationEndpoints.Error(403, "forbidden");   // the permission is judged before the query
        var (q, field, code) = ParseQuery(http.Request.Query);
        if (q is null) return Results.Json(new { error = "validation_failed", fields = new[] { new { field, code } } }, statusCode: 400);
        return CompanyConfigurationEndpoints.Map(await svc.ReportAsync(actor.UserId, actor.CompanyId, q.From, q.To, q.AccountIds, http.RequestAborted), Body);
    }
}
