using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Api.Company;

public static class CashTransferSetup
{
    public static IServiceCollection AddHasmCashTransfers(this IServiceCollection services)
    {
        services.AddHasmCashTransferPosting();   // S3b: the INERT posting path, registered in its own file
        services.AddSingleton(sp => new CashTransferService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new CashTransferManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<CashTransferService>(), sp.GetRequiredService<CashTransferPostingService>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/cash-transfers: cash transfers WITHOUT any financial posting (Phase 3.14 slice S3a, D-269). The company comes ONLY from the server-side session; every call is authorized inside
/// <see cref="CashTransferManagementService"/> (RBAC by BRANCH: a transfer of another branch answers like an unknown id); changes use <c>If-Match</c> with the revision (428 missing, 412 stale); creation is idempotent by key
/// (201 for a new transfer, 200 with <c>replayed</c> for a repeated key). There is NO delete, withdraw, reject, number, journal or post route. <c>approve</c> and <c>reverse</c> (S3b) exist but are INERT: every call answers 409 <c>cash_posting_not_enabled</c> until the independent accounting and security reviews of D-214 are recorded.
/// </summary>
public static class CashTransferEndpoints
{
    private const string Root = "/api/v1/company/cash-transfers";
    public sealed record CancelBody(string? Reason);
    public sealed record ReverseBody(string? Reason, DateOnly? ReversalDate);

    public static void MapCashTransferEndpoints(this WebApplication app)
    {
        var g = app.MapGroup(Root).RequireAuthorization();
        g.MapGet("", List);
        g.MapPost("", Create).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapGet("/{id:guid}", Get);
        g.MapPut("/{id:guid}", Update).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/{id:guid}/submit", Submit).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/{id:guid}/cancel", Cancel).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/{id:guid}/approve", Approve).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/{id:guid}/reverse", Reverse).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
    }

    private static string StatusName(CashTransferStatus s) => s switch { CashTransferStatus.Draft => "draft", CashTransferStatus.Submitted => "submitted", _ => "cancelled" };

    private static string AccountingState(CashVoucherAccountingState s) => s switch
    {
        CashVoucherAccountingState.Pending => "pending", CashVoucherAccountingState.Posted => "posted", CashVoucherAccountingState.Voided => "voided", CashVoucherAccountingState.ReversalPending => "reversal_pending",
        CashVoucherAccountingState.Reversed => "reversed", CashVoucherAccountingState.Inconsistent => "inconsistent", _ => "not_approved",
    };

    private static object? ApprovalBody(CashTransferView v) => v.Approval is null ? null : new
    {
        approvedBy = v.Approval.ApprovedBy, approvedAtUtc = v.Approval.ApprovedAtUtc, approvedRevision = v.Approval.ApprovedRevision, officialNumber = v.Approval.OfficialNumber, journalEntryId = v.Approval.JournalEntryId,
        accountingState = AccountingState(v.Approval.AccountingState),
        @void = v.Approval.Void is null ? null : new { kind = v.Approval.Void.Kind == 1 ? "voided" : "reversed", reason = v.Approval.Void.Reason, actorId = v.Approval.Void.ActorId, atUtc = v.Approval.Void.AtUtc, reversalEntryId = v.Approval.Void.ReversalEntryId },
    };

    private static object Body(CashTransferView v) => new
    {
        id = v.Id, fromAccountId = v.FromAccountId, toAccountId = v.ToAccountId, branchId = v.BranchId, currency = v.Currency, transferDate = v.TransferDate, amount = v.Amount, reference = v.Reference, note = v.Note,
        status = StatusName(v.Status), submittedBy = v.SubmittedBy, updatedBy = v.UpdatedBy, revision = v.Revision, createdBy = v.CreatedBy, createdAtUtc = v.CreatedAtUtc, updatedAtUtc = v.UpdatedAtUtc, replayed = v.Replayed, approval = ApprovalBody(v),
        events = v.Events.Select(e => new { kind = (short)e.Kind, fromStatus = e.FromStatus is { } f ? StatusName(f) : null, toStatus = StatusName(e.ToStatus), revision = e.Revision, actorUserId = e.ActorUserId, reason = e.Reason, atUtc = e.AtUtc }),
    };

    private static async Task<IResult> Run(HttpContext http, AccessService access, bool needsRevision, Func<Guid, Guid, long?, Task<ConfigResult<CashTransferView>>> call)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        long? expected = null;
        if (needsRevision && !CompanyConfigurationEndpoints.TryReadIfMatch(http, out expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await call(actor!.UserId, actor.CompanyId, expected), Body, v => v.Revision);
    }

    private static async Task<IResult> List(HttpContext http, AccessService access, CashTransferManagementService svc, string? status, Guid? cashAccountId, Guid? branchId, int? limit, int? offset)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        CashTransferStatus? st = status switch { "draft" => CashTransferStatus.Draft, "submitted" => CashTransferStatus.Submitted, "cancelled" => CashTransferStatus.Cancelled, _ => null };
        if (status is not null && st is null) return CompanyConfigurationEndpoints.Error(400, "invalid_request");
        var r = await svc.ListPagedAsync(actor!.UserId, actor.CompanyId, new CashTransferFilter(st, cashAccountId, branchId, null, limit ?? 50, offset ?? 0), http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, v => new { transfers = v.Items.Select(Body), total = v.Total, offset = v.Offset, limit = v.Limit });
    }

    private static Task<IResult> Get(Guid id, HttpContext http, AccessService access, CashTransferManagementService svc) =>
        Run(http, access, false, (u, c, _) => svc.GetAsync(u, c, id, http.RequestAborted));

    private static async Task<IResult> Create(CashTransferInput? body, HttpContext http, AccessService access, CashTransferManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var r = await svc.CreateAsync(actor!.UserId, actor.CompanyId, body, http.RequestAborted);
        return r.IsOk && !r.Value!.Replayed ? new CreatedEtag(r.Value.Id, r.Value.Revision, Body(r.Value)) : CompanyConfigurationEndpoints.Map(r, Body, v => v.Revision);
    }

    private static Task<IResult> Update(Guid id, CashTransferInput? body, HttpContext http, AccessService access, CashTransferManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.UpdateAsync(u, c, id, rev, body, http.RequestAborted));
    private static Task<IResult> Submit(Guid id, HttpContext http, AccessService access, CashTransferManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.SubmitAsync(u, c, id, rev, http.RequestAborted));
    private static Task<IResult> Cancel(Guid id, CancelBody? body, HttpContext http, AccessService access, CashTransferManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.CancelAsync(u, c, id, rev, body?.Reason, http.RequestAborted));

    private static Task<IResult> Approve(Guid id, HttpContext http, AccessService access, CashTransferManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.ApproveAsync(u, c, id, rev, http.RequestAborted));
    private static Task<IResult> Reverse(Guid id, ReverseBody? body, HttpContext http, AccessService access, CashTransferManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.ReverseAsync(u, c, id, rev, body?.Reason, body?.ReversalDate, http.RequestAborted));

    private sealed class CreatedEtag(Guid id, long revision, object body) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.ETag = $"\"{revision}\"";
            httpContext.Response.Headers.Location = $"{Root}/{id}";
            httpContext.Response.StatusCode = StatusCodes.Status201Created;
            return httpContext.Response.WriteAsJsonAsync(body);
        }
    }
}
