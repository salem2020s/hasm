using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S4b wiring (D-485; contract docs/api-contracts/tracking-reassignment.md): the HTTP API of the tracking reassignment document against real PostgreSQL (disposable cluster only): authentication, the four
/// privileged company.stockreassignment.* permissions (in no preset role; each opens only its own routes), the session-derived company, the strong revision (If-Match and ETag), the full life cycle with a posting that moves quantity
/// between the lots and changes NO cost or accounting row, the audit events, maker-checker (the approver differs from creator, last editor and submitter), the per-company tracked-posting gate (default OFF: create, edit, submit
/// and approve refused, cancel and reject still possible) and company isolation. The fake clock stands at 2026-11-09.
/// </summary>
public class TrackingReassignmentApiTests : TrackingReassignmentTestBase
{
    private const string Url = "/api/v1/company/stock-tracking/reassignments";

    private static string Code(ApiResponse r) => r.Json.GetProperty("error").GetString()!;
    private static string StatusName(ApiResponse r) => r.Json.GetProperty("statusName").GetString()!;

    private async Task Prepare(bool gateOn = true)
    {
        await StartApi();
        await PrepareReassign(gateOn);
    }

    private async Task Stock() => await Receive(LotItem, "2026-03-01", ("A", 10, null), ("B", 5, null));

    private object Body(string from = "A", string to = "B", decimal qty = 4m, string reason = "labelled with the wrong lot code") =>
        new { warehouseId = W1.Id, documentDate = "2026-11-10", reference = "REF-1", reason, lines = new[] { new { itemId = LotItem.Id, fromLot = from, toLot = to, quantity = qty } } };

    private async Task<ApiResponse> Create(string cookie, object? body = null)
    {
        var r = await Send(HttpMethod.Post, Url, body ?? Body(), cookie: cookie);
        Assert.Equal(HttpStatusCode.Created, r.Status);
        return r;
    }

    private Task<ApiResponse> Act(string cookie, ApiResponse doc, string action, object? body = null) =>
        Send(HttpMethod.Post, $"{Url}/{doc.Json.GetProperty("id").GetGuid()}/{action}", body, cookie: cookie, ifMatch: Etag(doc));

    private const string V = PermissionCatalog.Codes.StockReassignmentView, C = PermissionCatalog.Codes.StockReassignmentCreate, S = PermissionCatalog.Codes.StockReassignmentSubmit, A = PermissionCatalog.Codes.StockReassignmentApprove;

    [PostgresFact]
    public async Task Every_route_needs_authentication_and_each_privileged_permission_opens_only_its_own_routes()
    {
        await Prepare();
        await Stock();
        var seeded = await Draft(In(LotItem, "A", "B", 1));
        var id = seeded.Id;
        (string Name, HttpMethod Method, string Path, object? Body, string Needs)[] routes =
        [
            ("list", HttpMethod.Get, Url, null, V), ("get", HttpMethod.Get, $"{Url}/{id}", null, V), ("create", HttpMethod.Post, Url, Body(), C), ("edit", HttpMethod.Put, $"{Url}/{id}", new { reference = "x", reason = "y" }, C),
            ("cancel", HttpMethod.Post, $"{Url}/{id}/cancel", new { reason = "x" }, C), ("submit", HttpMethod.Post, $"{Url}/{id}/submit", null, S), ("approve", HttpMethod.Post, $"{Url}/{id}/approve", null, A),
            ("reject", HttpMethod.Post, $"{Url}/{id}/reject", new { note = "x" }, A),
        ];
        foreach (var r in routes) Assert.Equal(HttpStatusCode.Unauthorized, (await Send(r.Method, r.Path, r.Body, ifMatch: "\"1\"")).Status);

        // approve and reject need the approve permission, submit the submit permission, create/edit/cancel the create permission, the reads the view permission: nothing else opens a route (the reads never open a write)
        foreach (var held in new[] { Array.Empty<string>(), [V], [C], [S], [A], [PermissionCatalog.Codes.StockTrackingView, PermissionCatalog.Codes.StockTrackingConfigure, PermissionCatalog.Codes.StockExpiryCorrect, PermissionCatalog.Codes.ConfigView] })
        {
            var cookie = await SignIn(await Holder(held));
            foreach (var r in routes.Where(x => !held.Contains(x.Needs)))
            {
                var res = await Send(r.Method, r.Path, r.Body, cookie: cookie, ifMatch: "\"1\"");
                Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), (res.Status, Code(res)));
            }
        }
        Assert.Equal((1L, 1L, 0L), (await Headers(), await Events(TrackingReassignmentAuditEvents.Created), await Entries()));   // the refused requests wrote nothing (only the one draft seeded through the service exists, with its one audit event)

        var viewer = await SignIn(await Holder(V));
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Url, cookie: viewer)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, $"{Url}/{id}", cookie: viewer)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "/api/v1/company/stock-tracking/balances", cookie: viewer)).Status);   // the reassignment view is not the tracking view
    }

    [PostgresFact]
    public async Task The_life_cycle_moves_quantity_between_the_lots_changes_no_cost_row_and_is_audited_once_per_step()
    {
        await Prepare();
        await Stock();
        var maker = await SignIn(await Holder(V, C, S));
        var checker = await SignIn(await Holder(V, A));
        var digest = await CostDigest();

        var created = await Send(HttpMethod.Post, Url + $"?companyId={Guid.NewGuid()}", Body(), cookie: maker);   // a companyId parameter changes nothing: the company is the session's
        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Contains("no-store", created.Headers.CacheControl?.ToString() ?? "");
        Assert.NotNull(created.Headers.Location);
        Assert.Equal(("draft", 1L, System.Text.Json.JsonValueKind.Null), (StatusName(created), created.Json.GetProperty("revision").GetInt64(), created.Json.GetProperty("number").ValueKind));
        var line = created.Json.GetProperty("lines").EnumerateArray().Single();
        Assert.Equal(("RLOT", "A", "B", 4m), (line.GetProperty("itemCode").GetString(), line.GetProperty("fromLot").GetString(), line.GetProperty("toLot").GetString(), line.GetProperty("quantity").GetDecimal()));
        var id = created.Json.GetProperty("id").GetGuid();

        // edit: the strong revision is required, a stale or malformed one is refused with its stable code
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Send(HttpMethod.Put, $"{Url}/{id}", new { reference = "REF-2", reason = "corrected" }, cookie: maker)).Status);
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_if_match"), await Pair(Send(HttpMethod.Put, $"{Url}/{id}", new { reference = "REF-2", reason = "corrected" }, cookie: maker, ifMatch: "abc")));
        var edited = await Send(HttpMethod.Put, $"{Url}/{id}", new { reference = "REF-2", reason = "corrected" }, cookie: maker, ifMatch: Etag(created));
        Assert.Equal(HttpStatusCode.OK, edited.Status);
        Assert.Equal((2L, "REF-2", "corrected"), (edited.Json.GetProperty("revision").GetInt64(), edited.Json.GetProperty("reference").GetString(), edited.Json.GetProperty("reason").GetString()));
        var stale = await Send(HttpMethod.Put, $"{Url}/{id}", new { reference = "REF-3", reason = "again" }, cookie: maker, ifMatch: Etag(created));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "revision_conflict", 2L), (stale.Status, Code(stale), stale.Json.GetProperty("currentRevision").GetInt64()));

        var submitted = await Act(maker, edited, "submit");
        Assert.Equal((HttpStatusCode.OK, "submitted"), (submitted.Status, StatusName(submitted)));
        Assert.Equal((10m, 5m), (await Bal(LotItem, "A"), await Bal(LotItem, "B")));   // nothing moves before the decision
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(maker, submitted, "approve")).Status);   // the maker holds no approve permission

        var posted = await Act(checker, submitted, "approve");
        Assert.Equal(HttpStatusCode.OK, posted.Status);
        Assert.Equal(("posted", "TR-2026-000001"), (StatusName(posted), posted.Json.GetProperty("number").GetString()));
        Assert.Equal((6m, 9m), (await Bal(LotItem, "A"), await Bal(LotItem, "B")));
        Assert.Equal(digest, await CostDigest());   // quantity only: no cost operation, entry, position, posting or journal changed
        Assert.Equal(2L, await Entries());
        Assert.Equal((1L, 1L, 1L, 1L, 0L, 0L), (await Events(TrackingReassignmentAuditEvents.Created), await Events(TrackingReassignmentAuditEvents.Updated), await Events(TrackingReassignmentAuditEvents.Submitted),
            await Events(TrackingReassignmentAuditEvents.Posted), await Events(TrackingReassignmentAuditEvents.Rejected), await Events(TrackingReassignmentAuditEvents.Cancelled)));

        // a posted document is final: approving again, editing and cancelling are refused, nothing moves twice
        Assert.Equal((HttpStatusCode.Conflict, "invalid_status"), await Pair(Act(checker, posted, "approve")));
        Assert.Equal((HttpStatusCode.Conflict, "invalid_status"), await Pair(Send(HttpMethod.Put, $"{Url}/{id}", new { reference = "x", reason = "y" }, cookie: maker, ifMatch: Etag(posted))));
        Assert.Equal((6m, 9m), (await Bal(LotItem, "A"), await Bal(LotItem, "B")));

        // reads: one document, the list with its status filter, an unknown id, and mistyped parameters refused (never dropped)
        var got = await Send(HttpMethod.Get, $"{Url}/{id}", cookie: checker);
        Assert.Equal((HttpStatusCode.OK, "posted"), (got.Status, StatusName(got)));
        Assert.Equal(1, (await Send(HttpMethod.Get, Url + "?status=3", cookie: checker)).Json.GetProperty("items").GetArrayLength());
        Assert.Equal(0, (await Send(HttpMethod.Get, Url + "?status=1", cookie: checker)).Json.GetProperty("items").GetArrayLength());
        Assert.Equal((HttpStatusCode.NotFound, "reassignment_not_found"), await Pair(Send(HttpMethod.Get, $"{Url}/{Guid.NewGuid()}", cookie: checker)));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, Url + "?status=9", cookie: checker)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, Url + "?take=x", cookie: checker)).Status);
    }

    private static async Task<(HttpStatusCode, string)> Pair(Task<ApiResponse> call) { var r = await call; return (r.Status, Code(r)); }

    [PostgresFact]
    public async Task Reject_and_cancel_record_their_reason_move_nothing_and_a_malformed_document_is_refused_with_its_code()
    {
        await Prepare();
        await Stock();
        var maker = await SignIn(await Holder(V, C, S));
        var checker = await SignIn(await Holder(V, A));

        var rejected = await Act(checker, await Act(maker, await Create(maker), "submit"), "reject", new { note = "wrong lot" });
        Assert.Equal((HttpStatusCode.OK, "rejected", "wrong lot"), (rejected.Status, StatusName(rejected), rejected.Json.GetProperty("decisionNote").GetString()));
        var cancelled = await Act(maker, await Create(maker), "cancel", new { reason = "not needed" });
        Assert.Equal((HttpStatusCode.OK, "cancelled", "not needed"), (cancelled.Status, StatusName(cancelled), cancelled.Json.GetProperty("cancelReason").GetString()));
        Assert.Equal((1L, 1L, 0L), (await Events(TrackingReassignmentAuditEvents.Rejected), await Events(TrackingReassignmentAuditEvents.Cancelled), await Events(TrackingReassignmentAuditEvents.Posted)));
        Assert.Equal((10m, 5m, 0L), (await Bal(LotItem, "A"), await Bal(LotItem, "B"), await Entries()));

        var empty = await Send(HttpMethod.Post, Url, new { }, cookie: maker);
        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (empty.Status, Code(empty)));
        Assert.True(empty.Json.GetProperty("fields").GetArrayLength() > 0);
        Assert.Equal((HttpStatusCode.Conflict, "reassignment_same_lot"), await Pair(Send(HttpMethod.Post, Url, Body("A", "A"), cookie: maker)));
        var noReason = await Send(HttpMethod.Post, Url, Body(reason: ""), cookie: maker);
        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (noReason.Status, Code(noReason)));
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Send(HttpMethod.Post, $"{Url}/{rejected.Json.GetProperty("id").GetGuid()}/approve", cookie: checker)).Status);
        Assert.Equal(2L, await Headers());   // only the two documents above exist
    }

    [PostgresFact]
    public async Task Maker_checker_holds_through_the_api_the_approver_is_never_the_creator_the_last_editor_or_the_submitter()
    {
        await Prepare();
        await Stock();
        var all = await Holder(V, C, S, A);
        var allCookie = await SignIn(all);
        var submitterUser = await Holder(V, S, A);
        var submitter = await SignIn(submitterUser);
        var checker = await SignIn(await Holder(V, A));

        // the creator, who also submits, holds the approve permission yet can neither approve nor reject
        var submitted = await Act(allCookie, await Create(allCookie), "submit");
        Assert.Equal((HttpStatusCode.Conflict, "self_approval_not_allowed"), await Pair(Act(allCookie, submitted, "approve")));
        Assert.Equal((HttpStatusCode.Conflict, "self_approval_not_allowed"), await Pair(Act(allCookie, submitted, "reject", new { note = "x" })));
        Assert.Equal((2L, 0L, 0L), (await Sql<long>($"SELECT {CompanySchema.TrackingReassignment.Status}::bigint FROM {CompanySchema.TrackingReassignment.Table}"), await Entries(), await Events(TrackingReassignmentAuditEvents.Posted)));

        // a submitter other than the creator cannot approve either
        var second = await Act(submitter, await Create(allCookie), "submit");
        Assert.Equal((HttpStatusCode.Conflict, "self_approval_not_allowed"), await Pair(Act(submitter, second, "approve")));
        Assert.Equal((10m, 5m), (await Bal(LotItem, "A"), await Bal(LotItem, "B")));

        // an independent approver posts both
        Assert.Equal(HttpStatusCode.OK, (await Act(checker, second, "approve")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Act(checker, submitted, "approve")).Status);
        Assert.Equal((2L, 2L), (await Entries() / 2, await Events(TrackingReassignmentAuditEvents.Posted)));
    }

    [PostgresFact]
    public async Task While_the_per_company_gate_is_off_create_edit_submit_and_approve_are_refused_and_cancel_and_reject_still_work()
    {
        await Prepare(gateOn: false);
        var maker = await SignIn(await Holder(V, C, S));
        var checker = await SignIn(await Holder(V, A));
        Assert.False(await Sql<bool>($"SELECT {CompanySchema.TrackingGate.Active} FROM {CompanySchema.TrackingGate.Table}"));
        Assert.Equal((HttpStatusCode.Conflict, "reassignment_tracking_not_active"), await Pair(Send(HttpMethod.Post, Url, Body(), cookie: maker)));
        Assert.Equal(0L, await Headers());

        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        await Stock();
        var pending = await Act(maker, await Create(maker), "submit");
        var draft = await Create(maker);
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), false);

        Assert.Equal((HttpStatusCode.Conflict, "reassignment_tracking_not_active"), await Pair(Act(checker, pending, "approve")));
        Assert.Equal((HttpStatusCode.Conflict, "reassignment_tracking_not_active"), await Pair(Send(HttpMethod.Put, $"{Url}/{draft.Json.GetProperty("id").GetGuid()}", new { reference = "x", reason = "y" }, cookie: maker, ifMatch: Etag(draft))));
        Assert.Equal((HttpStatusCode.Conflict, "reassignment_tracking_not_active"), await Pair(Act(maker, draft, "submit")));
        Assert.Equal((0L, 0L, 10m, 5m), (await Entries(), await Events(TrackingReassignmentAuditEvents.Posted), await Bal(LotItem, "A"), await Bal(LotItem, "B")));

        Assert.Equal("rejected", StatusName(await Act(checker, pending, "reject", new { note = "gate is off" })));
        Assert.Equal("cancelled", StatusName(await Act(maker, draft, "cancel", new { reason = "gate is off" })));
        Assert.Equal(0L, await Entries());
    }

    [PostgresFact]
    public async Task The_company_is_the_sessions_another_company_sees_none_of_the_documents()
    {
        await Prepare();
        await Stock();
        var maker = await SignIn(await Holder(V, C));
        var doc = await Create(maker);
        var id = doc.Json.GetProperty("id").GetGuid();

        var other = await ReadyCompany();
        var otherResolver = SinglePrincipalResolver(other);
        var otherSvc = new TrackingReassignmentService(otherResolver, new CompanyAuditedTransactions(otherResolver, Audit, Clock), Clock);
        Assert.Null(await otherSvc.GetAsync(other.Id, id));
        Assert.Empty(await otherSvc.ListAsync(other.Id));
        var mine = await Send(HttpMethod.Get, Url + $"?companyId={other.Id}", cookie: maker);
        Assert.Equal(1, mine.Json.GetProperty("items").GetArrayLength());   // a companyId parameter never switches the company
        Assert.Equal(1L, await Headers());
    }
}
