using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.FlowMode;
using Mode = Hasm.Database.IntegrationTests.EndpointConstraintMatrixPart2Tests.Mode;
using Draft = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowModePolicyDraft;
using Pol = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowModePolicy;

namespace Hasm.Database.IntegrationTests;

/// <summary>The API of the company mode policy (Phase 3.13 G7, D-317) over real HTTP. The permission codes are in no preset role, so every member holds them through a role the test creates (see <see cref="CashAccountTestBase.Holder"/>).</summary>
public abstract class FlowModeApiTestBase : CashAccountTestBase
{
    protected const string F = "/api/v1/company/flow-mode";
    protected static readonly string[] Maker = [PermissionCatalog.Codes.FlowModeView, PermissionCatalog.Codes.FlowModeConfigure];
    protected static readonly string[] Checker = [PermissionCatalog.Codes.FlowModeView, PermissionCatalog.Codes.FlowModeApprove];

    protected static object Draft_(string flow = "sales_outbound", bool direct = true, bool separate = false, string reason = "reason", string? ack = null) => new { flow, allowDirect = direct, allowSeparate = separate, reason, acknowledgementText = ack };
    protected static (HttpStatusCode, string?) Refusal(ApiResponse r) => (r.Status, r.Error);
    protected static long Rev(ApiResponse r) => r.Json.GetProperty("revision").GetInt64();
    protected Task<ApiResponse> Act(string cookie, Guid id, string action, long revision, object? body = null) => Send(HttpMethod.Post, $"{F}/drafts/{id}/{action}", body ?? new { }, cookie, ifMatch: $"\"{revision}\"");
    protected async Task<ApiResponse> NewDraft(string cookie, object? body = null)
    {
        var r = await Send(HttpMethod.Post, $"{F}/drafts", body ?? Draft_(), cookie);
        Assert.True(r.Status == HttpStatusCode.Created, $"{(int)r.Status} {r.Body}");
        return r;
    }
    protected Task<long> Rows(string table) => Sql<long>($"SELECT count(*) FROM {table}");
}

public class FlowModeApiTests : FlowModeApiTestBase
{
    [PostgresFact]
    public async Task The_policy_lifecycle_over_HTTP_with_etags_stable_refusals_and_permissions_nobody_holds_by_default()
    {
        await Start();
        var maker = await AsMember(Maker); var checker = await AsMember(Checker); var viewer = await AsMember([PermissionCatalog.Codes.FlowModeView]);
        var admin = await SignIn(Admin);   // the Company Administrator preset holds none of the three codes
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Post, $"{F}/drafts", Draft_(), admin)));
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Get, $"{F}/policies", cookie: admin)));
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Post, $"{F}/drafts", Draft_(), viewer)));
        Assert.Equal((HttpStatusCode.NotFound, "flow_not_activated"), Refusal(await Send(HttpMethod.Get, $"{F}/effective?flow=sales_outbound", cookie: viewer)));   // no default, nothing activated

        var created = await NewDraft(maker);
        Assert.Equal(("\"1\"", "draft", "sales_outbound"), (created.Headers.ETag!.Tag, created.Json.GetProperty("status").GetString(), created.Json.GetProperty("flow").GetString()));
        var id = created.Json.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{F}/drafts", Draft_(flow: "payroll"), maker)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{F}/drafts", Draft_(direct: false), maker)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{F}/drafts", Draft_(ack: "only with both"), maker)).Status);
        Assert.Equal((HttpStatusCode.PreconditionRequired, "precondition_required"), Refusal(await Send(HttpMethod.Put, $"{F}/drafts/{id}", Draft_(), maker)));
        var stale = await Send(HttpMethod.Put, $"{F}/drafts/{id}", Draft_(), maker, ifMatch: "\"9\"");
        Assert.Equal((HttpStatusCode.PreconditionFailed, 1L), (stale.Status, stale.Json.GetProperty("currentRevision").GetInt64()));
        // production composition: no evidence provider, so a both-modes policy is refused at the submit (AG-5, fail closed)
        var bothPut = await Send(HttpMethod.Put, $"{F}/drafts/{id}", Draft_(direct: true, separate: true, reason: "both", ack: "I accept RR-1"), maker, ifMatch: "\"1\"");
        Assert.Equal(HttpStatusCode.OK, bothPut.Status);
        Assert.Equal((HttpStatusCode.Conflict, "both_modes_requires_reconciliation_evidence"), Refusal(await Act(maker, id, "submit", 2)));
        var put = await Send(HttpMethod.Put, $"{F}/drafts/{id}", Draft_(direct: true, separate: false, reason: "direct", ack: null), maker, ifMatch: "\"2\"");
        Assert.Equal((HttpStatusCode.OK, "\"3\""), (put.Status, put.Headers.ETag!.Tag));
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, $"{F}/drafts/{id}", cookie: viewer)).Status);
        var sub = await Act(maker, id, "submit", 3);
        Assert.Equal(("submitted", "\"4\""), (sub.Json.GetProperty("status").GetString(), sub.Headers.ETag!.Tag));
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Act(maker, id, "approve", 4)));                          // configure is not approve
        Assert.Equal((HttpStatusCode.PreconditionRequired, "precondition_required"), Refusal(await Send(HttpMethod.Post, $"{F}/drafts/{id}/approve", new { }, checker)));
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_if_match"), Refusal(await Send(HttpMethod.Post, $"{F}/drafts/{id}/approve", new { }, checker, ifMatch: "\"x\"")));
        var approved = await Act(checker, id, "approve", 4);
        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.Equal((1, true, false, (string?)null), (approved.Json.GetProperty("version").GetInt32(), approved.Json.GetProperty("allowDirect").GetBoolean(), approved.Json.GetProperty("allowSeparate").GetBoolean(), approved.Json.GetProperty("acknowledgementText").GetString()));
        Assert.Matches("^[0-9a-f]{64}$", approved.Json.GetProperty("contentHash").GetString()!);
        Assert.Equal(1, (await Send(HttpMethod.Get, $"{F}/effective?flow=sales_outbound", cookie: viewer)).Json.GetProperty("version").GetInt32());
        Assert.Single((await Send(HttpMethod.Get, $"{F}/policies?flow=sales_outbound", cookie: viewer)).Json.GetProperty("policies").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"{F}/effective?flow=purchase_inbound", cookie: viewer)).Status);   // the other flow is still not activated
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{F}/policies?flow=payroll", cookie: viewer)).Status);
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Get, $"{F}/policies?flow=payroll", cookie: admin)));   // the permission is judged before the filter (L4)
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Get, $"{F}/drafts?status=nope", cookie: admin)));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{F}/drafts?status=nope", cookie: viewer)).Status);
        Assert.Equal(1, (await Send(HttpMethod.Get, $"{F}/drafts?status=approved", cookie: viewer)).Json.GetProperty("drafts").GetArrayLength());
        // the same person cannot approve what they made: a user holding both codes, who created the draft
        var both = await AsMember([.. Maker, PermissionCatalog.Codes.FlowModeApprove]);
        var mine = await NewDraft(both);
        var mineSub = await Act(both, mine.Json.GetProperty("id").GetGuid(), "submit", 1);
        Assert.Equal((HttpStatusCode.Conflict, "approver_not_independent"), Refusal(await Act(both, mine.Json.GetProperty("id").GetGuid(), "approve", Rev(mineSub))));
        // reject needs a reason; cancel keeps the draft
        var rej = await NewDraft(maker, Draft_("purchase_inbound"));
        var rejSub = await Act(maker, rej.Json.GetProperty("id").GetGuid(), "submit", 1);
        Assert.Equal(HttpStatusCode.BadRequest, (await Act(checker, rej.Json.GetProperty("id").GetGuid(), "reject", Rev(rejSub), new { reason = " " })).Status);
        var rejected = await Act(checker, rej.Json.GetProperty("id").GetGuid(), "reject", Rev(rejSub), new { reason = "not now" });
        Assert.Equal(("rejected", "not now"), (rejected.Json.GetProperty("status").GetString(), rejected.Json.GetProperty("decisionReason").GetString()));
        var toCancel = await NewDraft(maker);
        Assert.Equal("cancelled", (await Act(maker, toCancel.Json.GetProperty("id").GetGuid(), "cancel", 1)).Json.GetProperty("status").GetString());
        Assert.Equal(1L, await Rows(Pol.Table));                                                                                  // nothing was activated but the one approved flow
        Assert.Equal(0L, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialTypeFlow.Table));                   // and no document type has a flow
    }
}

/// <summary>Constraint-violation matrix, part 2, batch 7: the company mode policy routes (G7, D-317): one create racing itself, and a stale-revision race of the edit and of each transition. The rule, the engine and the completeness list are <see cref="EndpointConstraintMatrixPart2Tests"/>'s. The callers hold the codes through test roles (they are in no preset role). Disposable cluster only.</summary>
public class EndpointConstraintMatrixPart2FlowModeTests : FlowModeApiTestBase
{
    private readonly ConstraintRaces races = new(6);

    private Task<ApiResponse?> Race(string what, string[] expected, HttpMethod method, string path, object? body, string cookie, string? ifMatch = null, Mode mode = Mode.One) =>
        races.Run(what, expected, method, path, () => Send(method, path, body, cookie, ifMatch: ifMatch), mode);

    [PostgresFact]
    public async Task Flow_mode_policies_end_in_a_mapped_4xx_never_a_5xx()
    {
        await Start();
        var maker = await AsMember(Maker); var checker = await AsMember(Checker);
        // parallel creates each write one draft: every answer is a 2xx (no key, no uniqueness: a draft is cheap and cancellable)
        var created = races.Won(await Race("draft create", ["2xx"], HttpMethod.Post, $"{F}/drafts", Draft_(), maker, mode: Mode.Append));
        Assert.True(await Rows(Draft.Table) >= 1);
        var one = await NewDraft(maker);
        var id = ConstraintRaces.IdOf(one);
        var updated = races.Won(await Race("draft update", ["412:revision_conflict"], HttpMethod.Put, $"{F}/drafts/{id}", Draft_(reason: "edited"), maker, ConstraintRaces.EtagOf(one)));
        var submitted = races.Won(await Race("draft submit", ["412:revision_conflict"], HttpMethod.Post, $"{F}/drafts/{id}/submit", new { }, maker, ConstraintRaces.EtagOf(updated)));
        await Race("draft approve", ["412:revision_conflict"], HttpMethod.Post, $"{F}/drafts/{id}/approve", new { }, checker, ConstraintRaces.EtagOf(submitted));
        Assert.Equal(1L, await Rows(Pol.Table));                                                                                                  // exactly one version came out of seven parallel approvals
        var toReject = await NewDraft(maker, Draft_("purchase_inbound"));
        var rejectId = ConstraintRaces.IdOf(toReject);
        var rejectSub = races.Won(await Race("draft submit for reject", ["412:revision_conflict"], HttpMethod.Post, $"{F}/drafts/{rejectId}/submit", new { }, maker, ConstraintRaces.EtagOf(toReject)));
        await Race("draft reject", ["412:revision_conflict"], HttpMethod.Post, $"{F}/drafts/{rejectId}/reject", new { reason = "matrix" }, checker, ConstraintRaces.EtagOf(rejectSub));
        var toCancel = await NewDraft(maker);
        await Race("draft cancel", ["412:revision_conflict"], HttpMethod.Post, $"{F}/drafts/{ConstraintRaces.IdOf(toCancel)}/cancel", new { }, maker, ConstraintRaces.EtagOf(toCancel));
        Assert.NotNull(created);
        races.AssertNoFindings();
        races.AssertRan(EndpointConstraintMatrixPart2Tests.Shares[nameof(Flow_mode_policies_end_in_a_mapped_4xx_never_a_5xx)]);
    }
}
