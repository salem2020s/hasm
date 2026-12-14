using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Read;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasm.Api.Company;

public static class AllocationReadSetup
{
    /// <summary>Functions only (Cloud calls it after <c>AddHasmReceivablesRead()</c>). Production composes <see cref="NoAllocatableDocumentTypes"/>: the suggestion is empty and says <c>allocatableTypes: none</c>. A host or test that registers its own <see cref="IAllocatableDocumentTypes"/> first wins (TryAdd).</summary>
    public static IServiceCollection AddHasmAllocationRead(this IServiceCollection services)
    {
        services.TryAddSingleton<IAllocatableDocumentTypes>(NoAllocatableDocumentTypes.Instance);
        services.TryAddSingleton(sp => new AllocationService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<IAllocatableDocumentTypes>()));
        services.AddSingleton(sp => new AllocationReadManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<ReceivablesReadService>(), sp.GetRequiredService<AllocationService>(),
            sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<IAllocatableDocumentTypes>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/receivables allocation read surface (Phase 3.17 R3 read half; contract docs/api-contracts/allocation-read.md). READ-ONLY: the pure due-date suggestion and the allocation records. Authorization (<c>company.receivables.view</c>, branch scoped) inside
/// <see cref="AllocationReadManagementService"/> and BEFORE input validation (403 precedes 400); company only from the session; <c>no-store</c>; amounts are exact decimal strings. Nothing is written.
/// </summary>
public static class AllocationReadEndpoints
{
    private static readonly string[] SuggestParams = ["sourceKind", "sourceId", "partyId", "currency", "sourceOpenAmount"];

    public static void MapAllocationReadEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/receivables").RequireAuthorization();
        g.MapGet("/allocation-suggestion", Suggest);
        g.MapGet("/allocations/{id}", GetOne);
        g.MapGet("/documents/{documentId}/allocations", ForDocument);
    }

    private static object Record(AllocationRecordView r) => new
    {
        id = r.Id, kind = r.Kind switch { 1 => "request", 2 => "approval", 3 => "unallocation_request", 4 => "unallocation_approval", _ => "unknown" }, direction = r.Direction == AllocationDirection.Receivable ? "receivable" : "payable",
        sourceKind = r.SourceKind == AllocationSourceKind.CashVoucher ? "cash_voucher" : "document", voucherId = r.VoucherId, sourceDocumentId = r.SourceDocumentId, targetDocumentId = r.TargetDocumentId, partyId = r.PartyId, currency = r.Currency,
        amount = Lw14Http.Dec(r.Amount), refId = r.RefId, allocationId = r.AllocationId, reason = r.Reason, actorId = r.ActorId, createdAtUtc = r.CreatedAtUtc, remaining = r.Remaining is { } m ? Lw14Http.Dec(m) : null,
    };

    private static string? StateText(AllocationState? s) => s switch { AllocationState.Requested => "requested", AllocationState.Active => "active", AllocationState.Unallocated => "unallocated", AllocationState.PartiallyUnallocated => "partially_unallocated", _ => null };

    private static async Task<IResult> Suggest(HttpContext http, AccessService access, AllocationReadManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted)) return Hasm.Api.Company.CompanyConfigurationEndpoints.Map(await svc.SuggestAsync(actor.UserId, actor.CompanyId, new AllocationSuggestionRequest(AllocationSourceKind.CashVoucher, Guid.NewGuid(), null, null, 1m), http.RequestAborted), _ => new { });
        var req = http.Request;
        if (Lw14Http.Unknown(req, SuggestParams) is { } u) return Lw14Http.Bad(u);
        var v = new string?[SuggestParams.Length];
        for (var i = 0; i < v.Length; i++) { v[i] = Lw14Http.One(req, SuggestParams[i], out var bad); if (bad) return Lw14Http.Bad(SuggestParams[i], "repeated"); }
        var kind = v[0] switch { "cash_voucher" => AllocationSourceKind.CashVoucher, "document" => AllocationSourceKind.Document, _ => (AllocationSourceKind)0 };
        if (kind == 0) return Lw14Http.Bad("sourceKind", v[0] is null ? "required" : "invalid");
        if (!Lw14Http.TryGuid(v[1], out var source) || source is null) return Lw14Http.Bad("sourceId", v[1] is null ? "required" : "invalid");
        if (!Lw14Http.TryGuid(v[2], out var party)) return Lw14Http.Bad("partyId");
        if (v[3] is { } c && (c.Length != 3 || !c.All(char.IsAsciiLetter))) return Lw14Http.Bad("currency");
        var amountText = v[4];
        if (amountText is null) return Lw14Http.Bad("sourceOpenAmount", "required");
        if (amountText.Length > 40 || !decimal.TryParse(amountText, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var amount)) return Lw14Http.Bad("sourceOpenAmount");
        var r = await svc.SuggestAsync(actor.UserId, actor.CompanyId, new AllocationSuggestionRequest(kind, source.Value, party, v[3]?.ToUpperInvariant(), amount), http.RequestAborted);
        return Hasm.Api.Company.CompanyConfigurationEndpoints.Map(r, s => new
        {
            allocatableTypes = s.AllocatableTypes, direction = s.Direction is null ? null : s.Direction == AllocationDirection.Receivable ? "receivable" : "payable", partyId = s.PartyId, currency = s.Currency,
            sourceOpenAmount = Lw14Http.Dec(s.SourceOpenAmount), sourceOpenAmountVerified = s.SourceOpenAmountVerified, partialScope = s.PartialScope, openItemsTruncated = s.OpenItemsTruncated,
            lines = s.Lines.Select(l => new { documentId = l.DocumentId, amount = Lw14Http.Dec(l.Amount) }), unallocated = Lw14Http.Dec(s.Unallocated),
            skipped = s.Skipped.Select(k => new { documentId = k.DocumentId, reason = k.Reason }), undated = s.Undated,
        });
    }

    private static async Task<IResult> GetOne(HttpContext http, AccessService access, AllocationReadManagementService svc, string id)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (Lw14Http.Unknown(http.Request, []) is { } u) return Lw14Http.Bad(u);
        if (!Guid.TryParse(id, out var gid) || gid == Guid.Empty) return await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted) ? Lw14Http.Bad("id") : Results.Json(new { error = "forbidden" }, statusCode: 403);
        var r = await svc.GetAsync(actor!.UserId, actor.CompanyId, gid, http.RequestAborted);
        return Hasm.Api.Company.CompanyConfigurationEndpoints.Map(r, x => new { record = Record(x.Record), state = StateText(x.State) });
    }

    private static async Task<IResult> ForDocument(HttpContext http, AccessService access, AllocationReadManagementService svc, string documentId)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (Lw14Http.Unknown(http.Request, []) is { } u) return Lw14Http.Bad(u);
        if (!Guid.TryParse(documentId, out var gid) || gid == Guid.Empty) return await svc.CanViewAsync(actor!.UserId, actor.CompanyId, http.RequestAborted) ? Lw14Http.Bad("documentId") : Results.Json(new { error = "forbidden" }, statusCode: 403);
        var r = await svc.ForDocumentAsync(actor!.UserId, actor.CompanyId, gid, http.RequestAborted);
        return Hasm.Api.Company.CompanyConfigurationEndpoints.Map(r, x => new { documentId = x.DocumentId, partialScope = x.PartialScope, allocations = x.Records.Select(Record) });
    }
}
