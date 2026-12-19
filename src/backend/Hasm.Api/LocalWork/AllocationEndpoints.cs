using System.Globalization;
using Hasm.Api.Access;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Allocation;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasm.Api.LocalWork;

public static class AllocationWriteSetup
{
    /// <summary>Functions only; Cloud calls it after <c>AddHasmAllocationRead()</c>. Composes the CLOSED gate (TryAdd: an isolated test host that registers its own gate first wins). Nothing opens the gate in production.</summary>
    public static IServiceCollection AddHasmAllocationWrites(this IServiceCollection services)
    {
        services.TryAddSingleton<IAllocationWriteGate>(ClosedAllocationWriteGate.Instance);
        services.TryAddSingleton<IAllocationApprovalAuthority>(UnavailableAllocationApprovalAuthority.Instance);
        services.TryAddSingleton(sp => new AuthorizedAllocationService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<AllocationService>(), sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<IAllocationWriteGate>(), sp.GetRequiredService<IAllocationApprovalAuthority>()));
        return services;
    }
}

/// <summary>
/// LW-M21 M-D (inert, UNMAPPED: Cloud wires it, see docs/evidence/lw-batch1/lw-m21/WIRING-REQUEST.md): the four allocation WRITE routes of docs/PHASE-3.17.md over <see cref="AuthorizedAllocationService"/>.
/// Order: 401, 409 company_not_selected, then the service guard (403 forbidden / 404 not_found BEFORE the body is judged where the target is unknown, 501 <c>allocation_writes_not_enabled</c> while the gate is closed), then 400 on the body.
/// A refused write changes nothing. No new permission code; the amount is an exact decimal string; the company comes only from the session.
/// </summary>
public static class AllocationEndpoints
{
    public sealed record AllocateBody(string? Direction, string? SourceKind, Guid? SourceId, Guid? TargetDocumentId, string? Amount, string? IdempotencyKey);
    public sealed record UnallocateBody(string? Amount, string? Reason, string? IdempotencyKey);

    public static void MapAllocationEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/receivables").RequireAuthorization();
        // Opus L-1: the same filters as the sibling write groups: canonical 36-character "D" id, and the 16 KiB action body limit (these bodies are a few short fields)
        g.AddEndpointFilter(StrictJson.CanonicalIdFilter);
        g.MapPost("/allocations", Request).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/allocations/{id}/approve", Approve).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/allocations/{id}/unallocation-requests", RequestUnallocation).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/allocation-unallocations/{id}/approve", ApproveUnallocation).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
    }

    private static object Record(AllocationRecordView r) => new
    {
        id = r.Id, kind = r.Kind switch { 1 => "request", 2 => "approval", 3 => "unallocation_request", 4 => "unallocation_approval", _ => "unknown" }, direction = r.Direction == AllocationDirection.Receivable ? "receivable" : "payable",
        sourceKind = r.SourceKind == AllocationSourceKind.CashVoucher ? "cash_voucher" : "document", voucherId = r.VoucherId, sourceDocumentId = r.SourceDocumentId, targetDocumentId = r.TargetDocumentId, partyId = r.PartyId, currency = r.Currency,
        amount = Lw14Http.Dec(r.Amount), refId = r.RefId, allocationId = r.AllocationId, reason = r.Reason, actorId = r.ActorId, createdAtUtc = r.CreatedAtUtc, replayed = r.Replayed, remaining = r.Remaining is { } m ? Lw14Http.Dec(m) : null,
    };

    private static IResult Answer(Hasm.Infrastructure.CompanyConfiguration.ConfigResult<AllocationRecordView> r) =>
        !r.IsOk && r.Code == AuthorizedAllocationService.GateClosedCode ? Results.Json(new { error = AuthorizedAllocationService.GateClosedCode }, statusCode: 501) : CompanyConfigurationEndpoints.Map(r, x => new { record = Record(x) });

    private static bool TryAmount(string? text, out decimal amount)
    {
        amount = 0m;
        return text is { Length: > 0 and <= 40 } && decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount);
    }

    private static async Task<IResult> Request(HttpContext http, AccessService access, AuthorizedAllocationService svc, AllocateBody? body)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (body is null) return Lw14Http.Bad("body", "required");
        var direction = body.Direction switch { "receivable" => AllocationDirection.Receivable, "payable" => AllocationDirection.Payable, _ => (AllocationDirection)0 };
        var sourceKind = body.SourceKind switch { "cash_voucher" => AllocationSourceKind.CashVoucher, "document" => AllocationSourceKind.Document, _ => (AllocationSourceKind)0 };
        // the service answers 403/404/501 first (it needs the target id to scope the check); a malformed amount is judged first (syntax only, after authentication, names no resource); the other input rules are judged by the service after the guard
        if (!TryAmount(body.Amount, out var amount)) return Lw14Http.Bad("amount");   // Opus L-2: a malformed or missing amount is invalid input (same answer as the un-allocation route), never silently 0; it names no resource, so nothing leaks
        var input = new AllocationInput(direction, sourceKind, body.SourceId ?? Guid.Empty, body.TargetDocumentId ?? Guid.Empty, amount, body.IdempotencyKey);
        return Answer(await svc.RequestAsync(actor!.UserId, actor.CompanyId, input, http.RequestAborted));
    }

    private static async Task<IResult> Approve(HttpContext http, AccessService access, AuthorizedAllocationService svc, string id)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(id, out var gid) || gid == Guid.Empty) return Lw14Http.Bad("id");
        return Answer(await svc.ApproveAsync(actor!.UserId, actor.CompanyId, gid, http.RequestAborted));
    }

    private static async Task<IResult> RequestUnallocation(HttpContext http, AccessService access, AuthorizedAllocationService svc, string id, UnallocateBody? body)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(id, out var gid) || gid == Guid.Empty) return Lw14Http.Bad("id");
        if (body is null) return Lw14Http.Bad("body", "required");
        decimal? amount = null;
        if (body.Amount is not null) { if (!TryAmount(body.Amount, out var a)) return Lw14Http.Bad("amount"); amount = a; }
        return Answer(await svc.RequestUnallocationAsync(actor!.UserId, actor.CompanyId, gid, amount, body.Reason, body.IdempotencyKey, http.RequestAborted));
    }

    private static async Task<IResult> ApproveUnallocation(HttpContext http, AccessService access, AuthorizedAllocationService svc, string id)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(id, out var gid) || gid == Guid.Empty) return Lw14Http.Bad("id");
        return Answer(await svc.ApproveUnallocationAsync(actor!.UserId, actor.CompanyId, gid, http.RequestAborted));
    }
}
