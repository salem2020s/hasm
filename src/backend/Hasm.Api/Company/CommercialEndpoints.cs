using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Taxes;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Company;

public static class CommercialSetup
{
    /// <summary>Production registers ONLY <c>purchase_order</c> (Phase 3.15 S2, D-287; it has no stock or ledger effect, no link pair and no short close, and every action needs the purchasing permissions that no preset holds). Every other type is registered only by the test composition, which replaces the registry (the last registration wins).</summary>
    public static IServiceCollection AddHasmCommercial(this IServiceCollection services)
    {
        services.AddSingleton<ICommercialDocumentTypeRegistry>(new CommercialDocumentTypeRegistry([PurchaseDocumentTypes.PurchaseOrder], null, null, [(PurchaseDocumentTypes.PurchaseOrder, PhysicalRole.None)]));   // 3.13-S3h: role 0 declared explicitly (F-5); no production type may declare another role before D-274 (7) holds
        // 3.13-S3a: the physical track is NOT wired. Production registers no physical effect (no type has one) and the counting hook is the no-op until Phase 4.2 (D-215); the test composition may replace either (the last registration wins).
        services.AddSingleton<ICommercialPhysicalEffectRegistry>(new CommercialPhysicalEffectRegistry([]));
        // 3.13-S4d-4: the accounting seam exists but PRODUCTION registers NO accounting effect (until S4d-8); the test composition replaces the registry (the last registration wins)
        services.AddSingleton<ICommercialAccountingEffectRegistry>(new CommercialAccountingEffectRegistry([]));
        services.AddSingleton<IPostedBusinessTransactionCounter>(new NoOpPostedBusinessTransactionCounter());
        // 3.13-S3h (F-5): the host refuses to start when a type declares an executing role without its effect or an effect belongs to a role-0 type (checked against the FINAL registrations, so a replaced test composition is judged too)
        services.AddHostedService(sp => new CommercialCompositionCheck(sp.GetRequiredService<ICommercialDocumentTypeRegistry>(), sp.GetRequiredService<ICommercialPhysicalEffectRegistry>(), sp.GetRequiredService<ICommercialAccountingEffectRegistry>()));
        services.AddSingleton(sp => new CommercialDocumentService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ICommercialDocumentTypeRegistry>(), sp.GetRequiredService<PricingConfigService>(), sp.GetRequiredService<TaxConfigService>(), sp.GetRequiredService<ICommercialPhysicalEffectRegistry>(), sp.GetRequiredService<ICommercialAccountingEffectRegistry>(), sp.GetService<Hasm.Infrastructure.Sales.ICreditLimitCheck>()));   // FIN-03: null (no-op) unless AddHasmReceivableCreditLimit ran
        services.AddSingleton(sp => new CommercialDocumentManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<CommercialDocumentService>()));
        services.AddSingleton(sp => new DocumentLinkService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ICommercialDocumentTypeRegistry>()));
        services.AddSingleton(sp => new DocumentLinkManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<DocumentLinkService>(), sp.GetRequiredService<CommercialDocumentService>()));
        return services;
    }
}

/// <summary>Start-up validation of the commercial registries (D-272 F-5): throws <see cref="CommercialCompositionException"/> before the host serves a request.</summary>
public sealed class CommercialCompositionCheck(ICommercialDocumentTypeRegistry types, ICommercialPhysicalEffectRegistry effects, ICommercialAccountingEffectRegistry? accounting = null) : Microsoft.Extensions.Hosting.IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) { CommercialComposition.AssertValid(types, effects, accounting); return Task.CompletedTask; }
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// /api/v1/company/commercial-documents (Phase 3.13 slice S1a). The company comes ONLY from the server-side session; every call is authorized inside <see cref="CommercialDocumentManagementService"/>
/// (branch-scoped <c>company.commercialdocs.*</c>). Changes use <c>If-Match</c> with the document revision (428 without, 412 with the current revision on a stale one). There is no DELETE route. Approval and rejection need the separate approve permission.
/// A request body carries no price, tax, cost or snapshot field: unknown fields are ignored.
/// </summary>
public static class CommercialEndpoints
{
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => 1024 * 1024; }
    public sealed record CancelBody(string? Reason);

    public static void MapCommercialEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/commercial-documents").RequireAuthorization();
        g.MapGet("/", List);
        g.MapPost("/", Create).WithMetadata(new BodyLimit());
        g.MapGet("/types", Types);   // S6: the registered document types, names only (empty in production until 3.15/3.16)
        g.MapGet("/{id:guid}", Get);
        g.MapGet("/{id:guid}/approvals", Approvals);   // S5a: the approval plan of the current revision and its decisions
        g.MapPut("/{id:guid}", Update).WithMetadata(new BodyLimit());
        g.MapPost("/{id:guid}/submit", Submit).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/{id:guid}/withdraw", Withdraw).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/{id:guid}/approve", Approve).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/{id:guid}/reject", Reject).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/{id:guid}/cancel", Cancel).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        // S2: links between approved documents (company.commercialdocs.update on the TARGET document's branch; reading needs view). No DELETE or PUT: a link is append-only. Production registers no link pair until 3.15/3.16.
        g.MapPost("/links", CreateLink).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapGet("/{id:guid}/links", ListLinks);
        g.MapGet("/{id:guid}/line-quantities", LineQuantities);
        g.MapPost("/{id:guid}/short-close", ShortClose).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);   // D-201: needs company.commercialdocs.close on the branch
        g.MapGet("/{id:guid}/short-closes", ListShortCloses);
    }

    private static object Body(CommercialDocumentView d) => new
    {
        id = d.Id, docType = d.DocType, branchId = d.BranchId, partyId = d.PartyId, currency = d.Currency, documentDate = d.DocumentDate, mode = (short)d.Mode, status = (short)d.Status, note = d.Note,
        submittedBy = d.SubmittedBy, lastEditedBy = d.LastEditedBy, officialNumber = d.OfficialNumber, approvedBy = d.ApprovedBy, approvedAtUtc = d.ApprovedAtUtc, sealedAtUtc = d.SealedAtUtc, exchangeRate = d.ExchangeRate, totalNet = d.TotalNet, totalTax = d.TotalTax, totalGross = d.TotalGross, revision = d.Revision, createdBy = d.CreatedBy, createdAtUtc = d.CreatedAtUtc, updatedAtUtc = d.UpdatedAtUtc, replayed = d.Replayed,
        lines = d.Lines.Select(l => new { lineNo = l.LineNo, itemId = l.ItemId, unitId = l.UnitId, quantity = l.Quantity, warehouseId = l.WarehouseId, lineNet = l.LineNet, pricingHash = l.PricingHash }),
        events = d.Events.Select(e => new { kind = (short)e.Kind, fromStatus = e.FromStatus is { } f ? (short?)f : null, toStatus = (short)e.ToStatus, revision = e.Revision, actorUserId = e.ActorUserId, reason = e.Reason, atUtc = e.AtUtc }),
    };

    private static async Task<IResult> Run<T>(HttpContext http, AccessService access, bool needsRevision, Func<Guid, Guid, long?, Task<ConfigResult<T>>> call, Func<T, object> body, Func<T, long?>? revision)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        long? expected = null;
        if (needsRevision && !CompanyConfigurationEndpoints.TryReadIfMatch(http, out expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await call(actor!.UserId, actor.CompanyId, expected), body, revision);
    }

    /// <summary>The list. <c>partyId</c>, <c>currency</c> and <c>search</c> (a literal part of the official number) filter on the SERVER before paging, and the answer carries the exact <c>total</c>; an invalid value answers the standard 400 <c>invalid_request</c> naming the field.</summary>
    private static Task<IResult> List(HttpContext http, AccessService access, CommercialDocumentManagementService svc, int? status, string? docType, Guid? branchId, int? limit, int? offset, string? partyId, string? currency, string? search)
    {
        Guid? party = null;
        if (!string.IsNullOrWhiteSpace(partyId)) { if (!Guid.TryParse(partyId, out var g)) return Task.FromResult(ListParameters.Invalid("partyId")); party = g; }
        string? ccy = null;
        if (!string.IsNullOrWhiteSpace(currency)) { ccy = currency.Trim(); if (ccy.Length != 3 || !ccy.All(char.IsAsciiLetter)) return Task.FromResult(ListParameters.Invalid("currency")); ccy = ccy.ToUpperInvariant(); }
        if (!ListPaging.TryCleanSearch(search, out var cleaned)) return Task.FromResult(ListParameters.Invalid("search"));
        return Run(http, access, false, (u, c, _) => svc.ListPageAsync(u, c, new CommercialDocumentFilter(status is >= 1 and <= 5 ? (CommercialStatus)status : null, docType, branchId, null, limit ?? 50, offset ?? 0, party, ccy, cleaned), http.RequestAborted),
            v => new { documents = v.Items.Select(Body), total = v.Total }, null);
    }
    private static Task<IResult> Approvals(Guid id, HttpContext http, AccessService access, CommercialDocumentManagementService svc) =>
        Run(http, access, false, (u, c, _) => svc.ApprovalProgressAsync(u, c, id, http.RequestAborted),
            v => new { plan = v.Plan.Select(p => new { stage = p.Stage, required = p.Required, approved = p.Approved, roleId = p.RoleId }), decisions = v.Decisions.Select(d => new { id = d.Id, revision = d.DocumentRevision, approver = d.Approver, stage = d.Stage, decidedAtUtc = d.DecidedAtUtc }) }, null);
    private static Task<IResult> Types(HttpContext http, AccessService access, CommercialDocumentManagementService svc) =>
        Run(http, access, false, (u, c, _) => svc.TypesAsync(u, c, http.RequestAborted), v => new { types = v.Types, linkPairs = v.LinkPairs.Select(p => new { source = p.Source, target = p.Target, kind = p.Kind }), shortCloseTypes = v.ShortCloseTypes ?? [] }, null);
    private static Task<IResult> Get(Guid id, HttpContext http, AccessService access, CommercialDocumentManagementService svc) =>
        Run(http, access, false, (u, c, _) => svc.GetAsync(u, c, id, http.RequestAborted), Body, d => d.Revision);
    private static Task<IResult> Create(CommercialDocumentInput? body, HttpContext http, AccessService access, CommercialDocumentManagementService svc) =>
        Run(http, access, false, (u, c, _) => svc.CreateAsync(u, c, body, http.RequestAborted), Body, d => d.Revision);
    private static Task<IResult> Update(Guid id, CommercialDocumentInput? body, HttpContext http, AccessService access, CommercialDocumentManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.UpdateAsync(u, c, id, rev, body, http.RequestAborted), Body, d => d.Revision);
    private static Task<IResult> Submit(Guid id, HttpContext http, AccessService access, CommercialDocumentManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.SubmitAsync(u, c, id, rev, http.RequestAborted), Body, d => d.Revision);
    private static Task<IResult> Withdraw(Guid id, HttpContext http, AccessService access, CommercialDocumentManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.WithdrawAsync(u, c, id, rev, http.RequestAborted), Body, d => d.Revision);
    private static Task<IResult> Approve(Guid id, HttpContext http, AccessService access, CommercialDocumentManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.ApproveAsync(u, c, id, rev, http.RequestAborted), Body, d => d.Revision);
    private static Task<IResult> Reject(Guid id, CancelBody? body, HttpContext http, AccessService access, CommercialDocumentManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.RejectAsync(u, c, id, rev, body?.Reason, http.RequestAborted), Body, d => d.Revision);
    private static Task<IResult> Cancel(Guid id, CancelBody? body, HttpContext http, AccessService access, CommercialDocumentManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.CancelAsync(u, c, id, rev, body?.Reason, http.RequestAborted), Body, d => d.Revision);

    private static object LinkBody(DocumentLinkView l) => new { id = l.Id, fromDocumentId = l.FromDocumentId, fromLineNo = l.FromLineNo, toDocumentId = l.ToDocumentId, toLineNo = l.ToLineNo, kind = (short)l.Kind, quantity = l.Quantity, createdBy = l.CreatedBy, createdAtUtc = l.CreatedAtUtc, replayed = l.Replayed };
    private static Task<IResult> CreateLink(DocumentLinkInput? body, HttpContext http, AccessService access, DocumentLinkManagementService svc) =>
        Run(http, access, false, (u, c, _) => svc.CreateAsync(u, c, body, http.RequestAborted), LinkBody, null);
    private static Task<IResult> ListLinks(Guid id, HttpContext http, AccessService access, DocumentLinkManagementService svc) =>
        Run(http, access, false, (u, c, _) => svc.ListAsync(u, c, id, http.RequestAborted), v => new { links = v.Select(LinkBody) }, null);
    private static Task<IResult> LineQuantities(Guid id, HttpContext http, AccessService access, DocumentLinkManagementService svc) =>
        Run(http, access, false, (u, c, _) => svc.QuantitiesAsync(u, c, id, http.RequestAborted),
            v => new { lines = v.Select(q => new { lineNo = q.LineNo, ordered = q.Ordered, fulfilled = q.Fulfilled, invoiced = q.Invoiced, returned = q.Returned, remainingToFulfil = q.RemainingToFulfil, remainingToInvoice = q.RemainingToInvoice, remainingToReturn = q.RemainingToReturn, shortClosed = q.ShortClosed, open = q.Open }) }, null);
    private static object ShortCloseBody(ShortCloseView v) => new { operationId = v.OperationId, documentId = v.DocumentId, reason = v.Reason, createdBy = v.CreatedBy, createdAtUtc = v.CreatedAtUtc, lines = v.Lines.Select(l => new { lineNo = l.LineNo, quantity = l.Quantity }), replayed = v.Replayed };
    private static Task<IResult> ShortClose(Guid id, ShortCloseInput? body, HttpContext http, AccessService access, DocumentLinkManagementService svc) =>
        Run(http, access, true, (u, c, rev) => svc.ShortCloseAsync(u, c, id, rev, body, http.RequestAborted), ShortCloseBody, null);
    private static Task<IResult> ListShortCloses(Guid id, HttpContext http, AccessService access, DocumentLinkManagementService svc) =>
        Run(http, access, false, (u, c, _) => svc.ListShortClosesAsync(u, c, id, http.RequestAborted), v => new { shortCloses = v.Select(ShortCloseBody) }, null);
}
