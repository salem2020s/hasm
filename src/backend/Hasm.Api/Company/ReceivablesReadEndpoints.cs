using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Receivables;

namespace Hasm.Api.Company;

public static class ReceivablesReadSetup
{
    public static IServiceCollection AddHasmReceivablesRead(this IServiceCollection services)
    {
        // production registers no receivable or payable document type yet (3.15 / 3.16): every read is inert (empty) until a type registration supplies the sets
        services.AddSingleton<IReceivableDocumentTypes>(NoReceivableDocumentTypes.Instance);
        services.AddSingleton(sp => new OpenItemReader(sp.GetRequiredService<CompanyDatabaseResolver>(), new AllocationOpenItemAllocations(sp.GetRequiredService<CompanyDatabaseResolver>())));
        services.AddSingleton(sp => new ReceivablesReadService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<OpenItemReader>(), sp.GetRequiredService<IReceivableDocumentTypes>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/receivables (Phase 3.17 read slice; contract <c>docs/api-contracts/cheques-receivables-read.md</c>). READ-ONLY: open items and ageing over the approved documents of the registered receivable and payable types.
/// Authorized inside <see cref="ReceivablesReadService"/> (<c>company.receivables.view</c>, BRANCH-scoped: totals count only the caller's branches); company and user from the session; <c>no-store</c>; unknown query parameter = <c>400 invalid_request</c>.
/// Amounts are exact decimal strings and never summed across currencies. Nothing is posted.
/// </summary>
public static class ReceivablesReadEndpoints
{
    private static readonly string[] ItemParams = ["kind", "partyId", "branchId", "offset", "limit"];
    private static readonly string[] AgeingParams = ["kind", "asOf", "buckets", "partyId", "branchId"];

    public static void MapReceivablesReadEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/receivables").RequireAuthorization();
        g.MapGet("/open-items", OpenItems);
        g.MapGet("/ageing", Ageing);
    }

    private static string Dec(decimal d) => d.ToString("0.######", CultureInfo.InvariantCulture);
    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static IResult Invalid(string field) => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code = "invalid" } } }, statusCode: 400);

    private static async Task<IResult> OpenItems(HttpContext http, AccessService access, ReceivablesReadService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return CompanyConfigurationEndpoints.Map(await svc.OpenItemsAsync(actor.UserId, actor.CompanyId, null, null, null, 0, ReceivablesReadService.DefaultLimit, http.RequestAborted), _ => new { });
        var q = http.Request.Query;
        if (ChequeReadEndpoints.Unknown(http.Request, ItemParams) is { } u) return Invalid(u);
        if (!ChequeReadEndpoints.TryGuid(q["partyId"], out var party)) return Invalid("partyId");
        if (!ChequeReadEndpoints.TryGuid(q["branchId"], out var branch)) return Invalid("branchId");
        if (!ChequeReadEndpoints.TryInt(q["offset"], 0, out var offset)) return Invalid("offset");
        if (!ChequeReadEndpoints.TryInt(q["limit"], ReceivablesReadService.DefaultLimit, out var limit)) return Invalid("limit");
        var r = await svc.OpenItemsAsync(actor!.UserId, actor.CompanyId, q["kind"], party, branch, offset, limit, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, p => new
        {
            kind = p.Kind, total = p.Total, offset = p.Offset, limit = p.Limit,
            items = p.Items.Select(i => new
            {
                documentId = i.DocumentId, docType = i.DocType, number = i.OfficialNumber, partyId = i.PartyId, branchId = i.BranchId, currency = i.Currency, documentDate = Day(i.DocumentDate),
                dueDate = i.DueDate is { } d ? Day(d) : null, amount = Dec(i.Amount), allocated = Dec(i.Allocated), openAmount = Dec(i.OpenAmount),
            }),
        });
    }

    private static async Task<IResult> Ageing(HttpContext http, AccessService access, ReceivablesReadService svc, TimeProvider clock)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return CompanyConfigurationEndpoints.Map(await svc.AgeingAsync(actor.UserId, actor.CompanyId, null, DateOnly.MinValue, null, null, null, http.RequestAborted), _ => new { });
        var q = http.Request.Query;
        if (ChequeReadEndpoints.Unknown(http.Request, AgeingParams) is { } u) return Invalid(u);
        if (!ChequeReadEndpoints.TryDate(q["asOf"], out var asOf)) return Invalid("asOf");
        if (!ChequeReadEndpoints.TryGuid(q["partyId"], out var party)) return Invalid("partyId");
        if (!ChequeReadEndpoints.TryGuid(q["branchId"], out var branch)) return Invalid("branchId");
        List<int>? bounds = null;
        if (q["buckets"].ToString() is { Length: > 0 } b)
        {
            bounds = [];
            foreach (var part in b.Split(','))
            {
                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return Invalid("buckets");
                bounds.Add(n);
                if (bounds.Count > AgeingBuckets.MaxBounds) return Invalid("buckets");
            }
        }
        var day = asOf ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var r = await svc.AgeingAsync(actor!.UserId, actor.CompanyId, q["kind"], day, bounds, party, branch, http.RequestAborted);
        static object Row(AgeingRow x) => new { partyId = x.PartyId == Guid.Empty ? null : (Guid?)x.PartyId, currency = x.Currency, buckets = x.Buckets.Select(Dec), noDueDate = Dec(x.NoDueDate), total = Dec(x.Total) };
        return CompanyConfigurationEndpoints.Map(r, a => new
        {
            kind = a.Kind, asOf = Day(a.Report.AsOf), upperBoundsDays = a.Report.Config.UpperBoundsDays,
            bucketLabels = AgeingLabels.Of(a.Report.Config.UpperBoundsDays), rows = a.Report.Rows.Select(Row), currencyTotals = a.Report.CurrencyTotals.Select(Row),
        });
    }
}
