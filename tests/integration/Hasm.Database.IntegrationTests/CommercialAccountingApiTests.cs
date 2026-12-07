using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Microsoft.Extensions.DependencyInjection;
using Mode = Hasm.Database.IntegrationTests.EndpointConstraintMatrixPart2Tests.Mode;
using Draft = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingDraft;
using Ver = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersion;

namespace Hasm.Database.IntegrationTests;

/// <summary>The API of the commercial accounting mapping (Phase 3.13 S4a, D-322) over real HTTP. The permission codes are in no preset role, so every member holds them through a role the test creates (see <see cref="CashAccountTestBase.Holder"/>).</summary>
public abstract class CommercialAccountingApiTestBase : CashAccountTestBase
{
    protected const string C = "/api/v1/company/commercial-accounting";
    protected static readonly string[] Maker = [PermissionCatalog.Codes.CommercialAccountingView, PermissionCatalog.Codes.CommercialAccountingConfigure];
    protected static readonly string[] Checker = [PermissionCatalog.Codes.CommercialAccountingView, PermissionCatalog.Codes.CommercialAccountingApprove];
    protected Guid Revenue, Receivable, TaxOut, Cogs;

    protected async Task StartCa()
    {
        await Start(extraServices: s => s.AddSingleton<ICommercialDocumentTypeRegistry>(new CommercialDocumentTypeRegistry([CommercialTestType.Name], null, null, [(CommercialTestType.Name, PhysicalRole.None)])));
        Revenue = await Gl("4101", 4); Receivable = await Gl("1201", 1); TaxOut = await Gl("2201", 2); Cogs = await Gl("5101", 5);
    }

    protected object Body(string? note = "note", string docType = CommercialTestType.Name, int revenueTrigger = 1, int taxTrigger = 0, int discount = 2, Guid? unbilled = null, Guid? discountAccount = null, Guid? cogs = null) =>
        new { note, lines = new[] { new { docType, revenueTrigger, taxTrigger, discountPresentation = discount, revenueAccountId = Revenue, receivableAccountId = Receivable, unbilledReceivableAccountId = unbilled, discountAccountId = discountAccount, taxOutputAccountId = taxTrigger > 0 ? (Guid?)TaxOut : null, cogsAccountId = cogs } } };

    protected static (HttpStatusCode, string?) Refusal(ApiResponse r) => (r.Status, r.Error);
    protected static long Rev(ApiResponse r) => r.Json.GetProperty("revision").GetInt64();
    protected Task<ApiResponse> Act(string cookie, Guid id, string action, long revision, object? body = null) => Send(HttpMethod.Post, $"{C}/drafts/{id}/{action}", body ?? new { }, cookie, ifMatch: $"\"{revision}\"");
    protected async Task<ApiResponse> NewDraft(string cookie, object? body = null)
    {
        var r = await Send(HttpMethod.Post, $"{C}/drafts", body ?? Body(), cookie);
        Assert.True(r.Status == HttpStatusCode.Created, $"{(int)r.Status} {r.Body}");
        return r;
    }
    protected Task<long> Rows(string table) => Sql<long>($"SELECT count(*) FROM {table}");
}

public class CommercialAccountingApiTests : CommercialAccountingApiTestBase
{
    [PostgresFact]
    public async Task The_mapping_lifecycle_over_HTTP_with_etags_stable_refusals_and_permissions_nobody_holds_by_default()
    {
        await StartCa();
        var maker = await AsMember(Maker); var checker = await AsMember(Checker); var viewer = await AsMember([PermissionCatalog.Codes.CommercialAccountingView]);
        var admin = await SignIn(Admin);   // the Company Administrator preset holds none of the three codes
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Post, $"{C}/drafts", Body(), admin)));
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Get, $"{C}/versions", cookie: admin)));
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Post, $"{C}/drafts", Body(), viewer)));
        Assert.Equal((HttpStatusCode.NotFound, "accounting_not_configured"), Refusal(await Send(HttpMethod.Get, $"{C}/effective", cookie: viewer)));   // nothing configured: nothing is guessed

        var created = await NewDraft(maker);
        Assert.Equal(("\"1\"", "draft"), (created.Headers.ETag!.Tag, created.Json.GetProperty("status").GetString()));
        var id = created.Json.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{C}/drafts", Body(docType: "nonexistent"), maker)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{C}/drafts", Body(taxTrigger: 2), maker)).Status);          // delivery-based tax: fail closed
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{C}/drafts", Body(taxTrigger: 1), maker)).Status);          // and so is invoice-based tax: every tax policy is refused in S4a
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{C}/drafts", Body(revenueTrigger: 2), maker)).Status);      // delivery needs the unbilled account
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{C}/drafts", new { note = "x" }, maker)).Status);
        Assert.Equal((HttpStatusCode.PreconditionRequired, "precondition_required"), Refusal(await Send(HttpMethod.Put, $"{C}/drafts/{id}", Body(), maker)));
        var stale = await Send(HttpMethod.Put, $"{C}/drafts/{id}", Body(), maker, ifMatch: "\"9\"");
        Assert.Equal((HttpStatusCode.PreconditionFailed, 1L), (stale.Status, stale.Json.GetProperty("currentRevision").GetInt64()));
        var put = await Send(HttpMethod.Put, $"{C}/drafts/{id}", Body(note: "edited", cogs: Cogs), maker, ifMatch: "\"1\"");
        Assert.Equal(HttpStatusCode.BadRequest, put.Status);                                                                                  // no inventory accounting: the COGS account cannot be checked
        put = await Send(HttpMethod.Put, $"{C}/drafts/{id}", Body(note: "edited"), maker, ifMatch: "\"1\"");
        Assert.Equal((HttpStatusCode.OK, "\"2\""), (put.Status, put.Headers.ETag!.Tag));
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, $"{C}/drafts/{id}", cookie: viewer)).Status);
        var sub = await Act(maker, id, "submit", 2);
        Assert.Equal(("submitted", "\"3\""), (sub.Json.GetProperty("status").GetString(), sub.Headers.ETag!.Tag));
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Act(maker, id, "approve", 3)));                                   // configure is not approve
        Assert.Equal((HttpStatusCode.PreconditionRequired, "precondition_required"), Refusal(await Send(HttpMethod.Post, $"{C}/drafts/{id}/approve", new { }, checker)));
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_if_match"), Refusal(await Send(HttpMethod.Post, $"{C}/drafts/{id}/approve", new { }, checker, ifMatch: "\"x\"")));
        var approved = await Act(checker, id, "approve", 3);
        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.Equal((1, 1), (approved.Json.GetProperty("version").GetInt32(), approved.Json.GetProperty("lines").GetArrayLength()));
        Assert.Matches("^[0-9a-f]{64}$", approved.Json.GetProperty("contentHash").GetString()!);
        Assert.Equal(1, (await Send(HttpMethod.Get, $"{C}/effective", cookie: viewer)).Json.GetProperty("version").GetInt32());
        Assert.Single((await Send(HttpMethod.Get, $"{C}/versions", cookie: viewer)).Json.GetProperty("versions").EnumerateArray());
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Get, $"{C}/drafts?status=nope", cookie: admin)));       // the permission is judged before the filter
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{C}/drafts?status=nope", cookie: viewer)).Status);
        Assert.Equal(1, (await Send(HttpMethod.Get, $"{C}/drafts?status=approved", cookie: viewer)).Json.GetProperty("drafts").GetArrayLength());
        // the same person cannot approve what they made
        var both = await AsMember([.. Maker, PermissionCatalog.Codes.CommercialAccountingApprove]);
        var mine = await NewDraft(both);
        var mineId = mine.Json.GetProperty("id").GetGuid();
        var mineSub = await Act(both, mineId, "submit", 1);
        Assert.Equal((HttpStatusCode.Conflict, "approver_not_independent"), Refusal(await Act(both, mineId, "approve", Rev(mineSub))));
        // reject needs a reason; cancel keeps the draft
        var rej = await NewDraft(maker);
        var rejId = rej.Json.GetProperty("id").GetGuid();
        var rejSub = await Act(maker, rejId, "submit", 1);
        Assert.Equal(HttpStatusCode.BadRequest, (await Act(checker, rejId, "reject", Rev(rejSub), new { reason = " " })).Status);
        var rejected = await Act(checker, rejId, "reject", Rev(rejSub), new { reason = "not now" });
        Assert.Equal(("rejected", "not now"), (rejected.Json.GetProperty("status").GetString(), rejected.Json.GetProperty("decisionReason").GetString()));
        var toCancel = await NewDraft(maker);
        Assert.Equal("cancelled", (await Act(maker, toCancel.Json.GetProperty("id").GetGuid(), "cancel", 1)).Json.GetProperty("status").GetString());
        Assert.Equal(1L, await Rows(Ver.Table));                                                                                              // one version; nothing posted, nothing activated
        Assert.Equal(0L, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry.Table));
    }
}

/// <summary>Constraint-violation matrix, part 2, batch 8: the commercial accounting mapping routes (S4a, D-322): one create racing itself, and a stale-revision race of the edit and of each transition. The rule, the engine and the completeness list are <see cref="EndpointConstraintMatrixPart2Tests"/>'s.</summary>
public class EndpointConstraintMatrixPart2CommercialAccountingTests : CommercialAccountingApiTestBase
{
    private readonly ConstraintRaces races = new(6);

    private Task<ApiResponse?> Race(string what, string[] expected, HttpMethod method, string path, object? body, string cookie, string? ifMatch = null, Mode mode = Mode.One) =>
        races.Run(what, expected, method, path, () => Send(method, path, body, cookie, ifMatch: ifMatch), mode);

    [PostgresFact]
    public async Task Commercial_accounting_mappings_end_in_a_mapped_4xx_never_a_5xx()
    {
        await StartCa();
        var maker = await AsMember(Maker); var checker = await AsMember(Checker);
        var created = races.Won(await Race("draft create", ["2xx"], HttpMethod.Post, $"{C}/drafts", Body(), maker, mode: Mode.Append));
        Assert.True(await Rows(Draft.Table) >= 1);
        var one = await NewDraft(maker);
        var id = ConstraintRaces.IdOf(one);
        var updated = races.Won(await Race("draft update", ["412:revision_conflict"], HttpMethod.Put, $"{C}/drafts/{id}", Body(note: "edited"), maker, ConstraintRaces.EtagOf(one)));
        var submitted = races.Won(await Race("draft submit", ["412:revision_conflict"], HttpMethod.Post, $"{C}/drafts/{id}/submit", new { }, maker, ConstraintRaces.EtagOf(updated)));
        await Race("draft approve", ["412:revision_conflict"], HttpMethod.Post, $"{C}/drafts/{id}/approve", new { }, checker, ConstraintRaces.EtagOf(submitted));
        Assert.Equal(1L, await Rows(Ver.Table));                                                                                               // exactly one version came out of the parallel approvals
        var toReject = await NewDraft(maker);
        var rejectId = ConstraintRaces.IdOf(toReject);
        var rejectSub = races.Won(await Race("draft submit for reject", ["412:revision_conflict"], HttpMethod.Post, $"{C}/drafts/{rejectId}/submit", new { }, maker, ConstraintRaces.EtagOf(toReject)));
        await Race("draft reject", ["412:revision_conflict"], HttpMethod.Post, $"{C}/drafts/{rejectId}/reject", new { reason = "matrix" }, checker, ConstraintRaces.EtagOf(rejectSub));
        var toCancel = await NewDraft(maker);
        await Race("draft cancel", ["412:revision_conflict"], HttpMethod.Post, $"{C}/drafts/{ConstraintRaces.IdOf(toCancel)}/cancel", new { }, maker, ConstraintRaces.EtagOf(toCancel));
        // S4d3-5j (D-473): the re-creation route; with the production composition (clearing flag off) every parallel call answers the same stable 409 and nothing is written (the real race of two re-creations is proved against PostgreSQL in CogsReclassRecreateTests)
        var recreator = await AsMember([PermissionCatalog.Codes.CommercialAccountingRecreate]);
        await Race("cogs reclass recreate", ["409:clearing_not_enabled"], HttpMethod.Post, $"{C}/documents/{Guid.NewGuid()}/cogs-reclass/recreate", new { }, recreator, "\"1\"", mode: Mode.Same);
        Assert.NotNull(created);
        races.AssertNoFindings();
        races.AssertRan(EndpointConstraintMatrixPart2Tests.Shares[nameof(Commercial_accounting_mappings_end_in_a_mapped_4xx_never_a_5xx)]);
    }
}
