using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hasm.Api.Access;
using Hasm.Api.Auth;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Inbox;
using Hasm.Infrastructure.Preferences;

namespace Hasm.Api.Inbox;

public static class InboxSetup
{
    /// <summary>The Notification Center (D-576): the approval adapters of the company sources on main, the low-stock alert source, the inbox and the document activity. Later phases register further adapters here.</summary>
    public static IServiceCollection AddHasmInbox(this IServiceCollection services)
    {
        services.AddSingleton<IApprovalInboxSource>(sp => new JournalInboxSource(sp.GetRequiredService<Hasm.Infrastructure.Ledger.JournalManagementService>()));
        services.AddSingleton<IApprovalInboxSource>(sp => new CommercialInboxSource(sp.GetRequiredService<Hasm.Infrastructure.Commercial.CommercialDocumentManagementService>()));
        services.AddSingleton<IApprovalInboxSource>(sp => new StockDocumentInboxSource(sp.GetRequiredService<Hasm.Infrastructure.Inventory.StockDocumentManagementService>()));
        services.AddSingleton<IApprovalInboxSource>(sp => new StocktakeInboxSource(sp.GetRequiredService<Hasm.Infrastructure.Inventory.StocktakeManagementService>()));
        services.AddSingleton<IApprovalInboxSource>(sp => new CashVoucherInboxSource(sp.GetRequiredService<Hasm.Infrastructure.Cash.CashVoucherManagementService>()));
        services.AddSingleton<IApprovalInboxSource>(sp => new CashTransferInboxSource(sp.GetRequiredService<Hasm.Infrastructure.Cash.CashTransferManagementService>()));
        services.AddSingleton<IApprovalInboxSource>(sp => new FiscalReopenInboxSource(sp.GetRequiredService<Hasm.Infrastructure.CompanyConfiguration.FiscalCalendarManagementService>()));
        services.AddSingleton<IApprovalInboxSource>(sp => new ImportInboxSource(sp.GetRequiredService<Hasm.Infrastructure.Imports.ImportManagementService>()));
        services.AddSingleton<IApprovalInboxSource>(sp => new FlowModeInboxSource(sp.GetRequiredService<Hasm.Infrastructure.FlowMode.FlowModePolicyManagementService>()));
        services.AddSingleton<IApprovalInboxSource>(sp => new CommercialAccountingInboxSource(sp.GetRequiredService<Hasm.Infrastructure.CommercialAccounting.CommercialAccountingManagementService>()));
        services.AddSingleton<IApprovalInboxSource>(sp => new RetentionPolicyInboxSource(sp.GetRequiredService<Hasm.Infrastructure.Attachments.AttachmentRetentionManagementService>()));
        services.AddSingleton<IInboxAlertSource>(sp => new LowStockAlertSource(sp.GetRequiredService<Hasm.Infrastructure.Inventory.MinStockManagementService>()));
        services.AddSingleton<IInboxAlertSource>(sp => new ChequeDueAlertSource(sp.GetRequiredService<Hasm.Infrastructure.Cheques.ChequeReadService>()));
        services.AddSingleton<IInboxAlertSource>(sp => new ReceivablesDueAlertSource(sp.GetRequiredService<Hasm.Infrastructure.Receivables.ReceivablesReadService>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new InboxService(sp.GetRequiredService<AccessService>(), sp.GetServices<IApprovalInboxSource>(), sp.GetServices<IInboxAlertSource>(),
            sp.GetService<UserPreferenceService>(), sp.GetRequiredService<TimeProvider>(), sp.GetService<ILogger<InboxService>>()));
        services.AddSingleton(sp => new DocumentActivityService(sp.GetRequiredService<Hasm.Infrastructure.Ledger.JournalManagementService>(), sp.GetRequiredService<Hasm.Infrastructure.Commercial.CommercialDocumentManagementService>(),
            sp.GetRequiredService<Hasm.Infrastructure.Inventory.StockDocumentManagementService>(), sp.GetRequiredService<Hasm.Infrastructure.Inventory.StocktakeManagementService>(),
            sp.GetRequiredService<Hasm.Infrastructure.Cash.CashVoucherManagementService>(), sp.GetRequiredService<Hasm.Infrastructure.Cash.CashTransferManagementService>()));
        return services;
    }
}

/// <summary>
/// Notification, Approval and Document Communication Center (D-576, docs/PHASE-NOTIFICATION-CENTER.md, contract docs/api-contracts/notification-center.md). READ-ONLY routes: NC adds no decision route (FR-NC-3);
/// decisions use each source's existing endpoint with its If-Match, MFA and refusal codes. The company is the session's selected company (never a parameter) and the user is the session's user (SR-NC-1, SR-NC-7).
/// The seen watermark and the mute settings are written through the existing <c>/api/v1/me/preferences</c> keys <c>notificationsSeen</c> / <c>notificationsMute</c> (company-scoped). Responses are no-store (global).
/// </summary>
public static class InboxEndpoints
{
    private const int MaxCompanies = 50;
    private const int CompanyParallelism = 4;
    /// <summary>The overall bound of <c>/api/v1/me/inbox/companies</c> (review M-2); companies not evaluated by then are reported unavailable.</summary>
    internal static readonly TimeSpan CompaniesDeadline = TimeSpan.FromSeconds(15);

    public static void MapInboxEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/inbox").RequireAuthorization();
        g.MapGet("", Waiting);
        g.MapGet("/summary", Summary);
        g.MapGet("/my-requests", MyRequests);
        g.MapGet("/alerts", Alerts);
        app.MapGroup("/api/v1/company/documents").RequireAuthorization().MapGet("/{docType}/{id:guid}/activity", Activity);
        app.MapGroup("/api/v1/me/inbox").RequireAuthorization().MapGet("/companies", Companies);
    }

    private static object ItemBody(InboxItem i) => new
    {
        source = i.Source, id = i.Id, kind = i.Kind, state = i.State, number = i.Number, documentDate = i.DocumentDate, branchId = i.BranchId, amount = i.Amount, currency = i.Currency,
        requestedBy = i.RequestedBy, atUtc = i.AtUtc, stage = i.Stage, note = i.Note, revision = i.Revision, link = i.Link,
    };

    /// <summary>Parses the optional <c>source</c> filter (a registered approval source key) and the strict paging (default 50, max 200).</summary>
    private static IResult? TryQuery(HttpContext http, InboxService inbox, IReadOnlyCollection<string> allowedSources, out string? source, out int offset, out int limit)
    {
        var q = http.Request.Query;
        source = null; offset = 0; limit = 0;
        if (q.Keys.Any(k => k is not ("source" or "offset" or "limit"))) return ListParameters.Invalid(q.Keys.First(k => k is not ("source" or "offset" or "limit")));
        if (q.TryGetValue("source", out var s))
        {
            if (s.Count != 1 || !allowedSources.Contains(s[0]!)) return ListParameters.Invalid("source");
            source = s[0];
        }
        if (ListParameters.TryParsePage(q["offset"], q["limit"], ListPaging.DefaultLimit, ListPaging.StockReportMaxLimit, out offset, out limit) is { } bad) return ListParameters.Invalid(bad);
        return null;
    }

    private static IResult Page(InboxList<InboxItem> list, string? source, int offset, int limit)
    {
        var items = source is null ? list.Items : [.. list.Items.Where(i => i.Source == source)];
        return Results.Json(new { items = items.Skip(offset).Take(limit).Select(ItemBody), total = items.Count, offset, limit, unavailable = list.Unavailable, truncated = list.Truncated });
    }

    private static async Task<IResult> Waiting(HttpContext http, AccessService access, InboxService inbox)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (TryQuery(http, inbox, inbox.ApprovalSourceKeys, out var source, out var offset, out var limit) is { } bad) return bad;
        return await Guarded(actor!.UserId, async () => Page(await inbox.WaitingForAsync(actor.UserId, actor.CompanyId, http.RequestAborted), source, offset, limit));
    }

    private static async Task<IResult> MyRequests(HttpContext http, AccessService access, InboxService inbox)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (TryQuery(http, inbox, inbox.ApprovalSourceKeys, out var source, out var offset, out var limit) is { } bad) return bad;
        return await Guarded(actor!.UserId, async () => Page(await inbox.MyRequestsAsync(actor.UserId, actor.CompanyId, http.RequestAborted), source, offset, limit));
    }

    private static async Task<IResult> Alerts(HttpContext http, AccessService access, InboxService inbox)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (TryQuery(http, inbox, [InboxSources.LowStock, InboxSources.Cheque, InboxSources.ReceivableDue], out var source, out var offset, out var limit) is { } bad) return bad;
        return await Guarded(actor!.UserId, async () =>
        {
            var list = await inbox.AlertsAsync(actor.UserId, actor.CompanyId, http.RequestAborted);
            var items = source is null ? list.Items : [.. list.Items.Where(a => a.Source == source)];
            return Results.Json(new
            {
                items = items.Skip(offset).Take(limit).Select(a => new { source = a.Source, key = a.Key, link = a.Link, fields = a.Fields }),
                total = items.Count, offset, limit, digest = InboxService.DigestOf(list.Items), unavailable = list.Unavailable, truncated = list.Truncated,
            });
        });
    }

    private static object CountBody(InboxCount c) => new { total = c.Total, unread = c.Unread };

    private static object SummaryBody(Guid companyId, InboxSummary s) => new
    {
        companyId, approvals = CountBody(s.Approvals), myRequests = CountBody(s.MyRequests), alerts = CountBody(s.Alerts), unread = s.Unread, alertsDigest = s.AlertsDigest,
        seenAtUtc = s.Preferences.SeenAtUtc, muted = s.Preferences.Muted, unavailable = s.Unavailable, truncated = s.Truncated,
    };

    /// <summary>A strong ETag over the exact response body: equal bodies give equal tags, any change of a count, the watermark or the mute settings gives a new one.</summary>
    internal static string ETagOf(byte[] body) => "\"" + Convert.ToHexString(SHA256.HashData(body))[..32].ToLowerInvariant() + "\"";

    /// <summary>
    /// FR-NC-5: counts per category for the selected company with a strong ETag; <c>If-None-Match</c> with the current tag answers 304 without a body. The client polls it (default every 60 s while visible, on focus,
    /// after an own decision). The counts are computed on every call (permissions re-read, never cached), so a revocation is visible on the next poll.
    /// </summary>
    private static async Task<IResult> Summary(HttpContext http, AccessService access, InboxService inbox)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (http.Request.Query.Count > 0) return ListParameters.Invalid(http.Request.Query.Keys.First());
        return await Guarded(actor!.UserId, async () =>
        {
            var s = await inbox.SummaryAsync(actor.UserId, actor.CompanyId, http.RequestAborted);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(SummaryBody(actor.CompanyId, s), JsonSerializerOptions.Web);
            var etag = ETagOf(bytes);
            http.Response.Headers.ETag = etag;
            if (http.Request.Headers.IfNoneMatch.Any(v => v is not null && v.Split(',').Select(x => x.Trim()).Contains(etag, StringComparer.Ordinal))) return Results.StatusCode(StatusCodes.Status304NotModified);
            return Results.Bytes(bytes, "application/json; charset=utf-8");
        });
    }

    private static async Task<IResult> Activity(string docType, Guid id, HttpContext http, AccessService access, DocumentActivityService activity)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        return CompanyConfigurationEndpoints.Map(await activity.GetAsync(actor!.UserId, actor.CompanyId, docType, id, http.RequestAborted), a => new
        {
            docType = a.DocType, id = a.Id, status = a.Status, number = a.Number, revision = a.Revision, link = a.Link, attachmentsSupported = a.AttachmentsSupported,
            plan = a.Plan.Select(p => new { stage = p.Stage, required = p.Required, approved = p.Approved, roleId = p.RoleId }),
            decisions = a.Decisions.Select(d => new { approver = d.Approver, approved = d.Approved, atUtc = d.AtUtc, revision = d.Revision, stage = d.Stage, comment = d.Comment }),
            events = a.Events.Select(e => new { atUtc = e.AtUtc, kind = e.Kind, actor = e.Actor, revision = e.Revision, note = e.Note }),
        });
    }

    /// <summary>
    /// FR-NC-6: counts only, for each company of the caller's OWN active memberships (never another company, never item data, SR-NC-1). A company whose MFA policy requires MFA that this session has not proven is
    /// reported <c>mfa_required</c> without counts (the rule of the company selection); a company that fails or exceeds its time bound is <c>unavailable</c>, never guessed. No company needs to be selected.
    /// </summary>
    private static async Task<IResult> Companies(HttpContext http, AccessService access, MfaPolicyService mfa, InboxService inbox)
    {
        if (http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession session) return AccessEndpoints.Error(401, "unauthenticated");
        if (http.Request.Query.Count > 0) return ListParameters.Invalid(http.Request.Query.Keys.First());
        return await Guarded(session.UserId, async () =>
        {
            var ct = http.RequestAborted;
            var companies = (await access.ListAccessibleCompanySummariesAsync(session.UserId, ct)).Take(MaxCompanies).ToList();
            var carriesProof = session.MfaState != MfaState.None && session.MfaVerifiedAtUtc is not null;
            // review M-2: ONE overall deadline for the whole request; a company not finished by then (or not even started) is reported unavailable, never guessed
            using var all = CancellationTokenSource.CreateLinkedTokenSource(ct);
            all.CancelAfter(CompaniesDeadline);
            using var gate = new SemaphoreSlim(CompanyParallelism);
            var results = await Task.WhenAll(companies.Select(async c =>
            {
                object Unavailable() => new { companyId = c.Id, nameAr = c.NameAr, nameEn = c.NameEn, status = "unavailable" };
                try { await gate.WaitAsync(all.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Unavailable(); }
                try
                {
                    if (!carriesProof && await mfa.RequiresMfaAsync(session.UserId, c.Id, all.Token)) return (object)new { companyId = c.Id, nameAr = c.NameAr, nameEn = c.NameEn, status = "mfa_required" };
                    var s = await inbox.SummaryAsync(session.UserId, c.Id, all.Token);
                    return (object)new { companyId = c.Id, nameAr = c.NameAr, nameEn = c.NameEn, status = "ok", approvals = CountBody(s.Approvals), myRequests = CountBody(s.MyRequests), alerts = CountBody(s.Alerts), unread = s.Unread, unavailable = s.Unavailable };
                }
                catch (Exception) when (!ct.IsCancellationRequested) { return Unavailable(); }
                finally { gate.Release(); }
            }));
            return Results.Json(new { companies = results });
        });
    }

    private static readonly InboxRequestGuard Guard = new(InboxRequestGuard.DefaultMax);

    /// <summary>Review M-2: a user's further concurrent inbox computation is refused at once with the existing <c>429 too_many_attempts</c> (see <see cref="InboxRequestGuard"/>).</summary>
    internal static async Task<IResult> Guarded(Guid userId, Func<Task<IResult>> work)
    {
        using var lease = Guard.TryEnter(userId);
        if (lease is null) return AccessEndpoints.Error(429, "too_many_attempts");
        return await work();
    }
}
