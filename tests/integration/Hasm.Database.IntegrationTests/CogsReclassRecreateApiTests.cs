using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S4d3-5j (D-473; review M-2 of PR 592): the ROUTE <c>POST /api/v1/company/commercial-accounting/documents/{id}/cogs-reclass/recreate</c> over real HTTP: the real authorization (only <c>company.commercialaccounting.recreate</c>), the real <c>If-Match</c> parsing and response mapping. The service BEHIND the route is a stub here (the production composition keeps the clearing flag off, so the real service answers 409
/// <c>clearing_not_enabled</c> over HTTP, asserted too); the real service is proved against PostgreSQL in <see cref="CogsReclassRecreateTests"/>. Disposable cluster only.
/// </summary>
public class CogsReclassRecreateApiTests : CommercialAccountingApiTestBase
{
    private static readonly Guid Missing = Guid.Parse("00000000-0000-0000-0000-00000000dead");
    private static readonly Guid Doc = Guid.Parse("00000000-0000-0000-0000-00000000d0c1");
    private static readonly Guid NewJournal = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid OldJournal = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    private sealed class StubService() : CogsReclassRecreateService(null!, null!, null!, new CommercialClearingOptions(true))
    {
        public override Task<ConfigResult<CogsReclassRecreateView>> RecreateAsync(Guid actor, Guid companyId, Guid documentId, long? expectedAttempt, CancellationToken ct = default) =>
            Task.FromResult(documentId == Missing ? ConfigResult<CogsReclassRecreateView>.Fail(ConfigStatus.NotFound, "document_not_found")
                : expectedAttempt == 9 ? ConfigResult<CogsReclassRecreateView>.Fail(ConfigStatus.PreconditionFailed, "stale_attempt", 2)
                : expectedAttempt is null ? ConfigResult<CogsReclassRecreateView>.Fail(ConfigStatus.PreconditionRequired, "if_match_required")
                : ConfigResult<CogsReclassRecreateView>.Ok(new CogsReclassRecreateView(documentId, (int)expectedAttempt.Value + 1, NewJournal, OldJournal)));
    }

    private string Url(Guid id) => $"{C}/documents/{id}/cogs-reclass/recreate";

    [PostgresFact]
    public async Task The_route_answers_403_428_400_404_412_and_200_with_the_documented_body_and_etag_and_only_the_recreate_permission_opens_it()
    {
        await Start(extraServices: s =>
        {
            s.AddSingleton<ICommercialDocumentTypeRegistry>(new CommercialDocumentTypeRegistry([CommercialTestType.Name], null, null, [(CommercialTestType.Name, PhysicalRole.None)]));
            s.AddSingleton<CogsReclassRecreateService>(new StubService());
        });
        var holder = await AsMember([PermissionCatalog.Codes.CommercialAccountingRecreate]);
        var neighbour = await AsMember([PermissionCatalog.Codes.CommercialAccountingView, PermissionCatalog.Codes.CommercialAccountingConfigure, PermissionCatalog.Codes.CommercialAccountingApprove]);
        var admin = await SignIn(Admin);
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Post, Url(Doc), new { }, admin, ifMatch: "\"1\"")));                 // the Company Administrator preset does not hold it
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), Refusal(await Send(HttpMethod.Post, Url(Doc), new { }, neighbour, ifMatch: "\"1\"")));             // nor the neighbouring codes
        Assert.Equal((HttpStatusCode.PreconditionRequired, "precondition_required"), Refusal(await Send(HttpMethod.Post, Url(Doc), new { }, holder)));
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_if_match"), Refusal(await Send(HttpMethod.Post, Url(Doc), new { }, holder, ifMatch: "\"x\"")));
        Assert.Equal((HttpStatusCode.NotFound, "document_not_found"), Refusal(await Send(HttpMethod.Post, Url(Missing), new { }, holder, ifMatch: "\"1\"")));
        var stale = await Send(HttpMethod.Post, Url(Doc), new { }, holder, ifMatch: "\"9\"");
        Assert.Equal((HttpStatusCode.PreconditionFailed, "revision_conflict", 2L), (stale.Status, stale.Error, stale.Json.GetProperty("currentRevision").GetInt64()));
        var ok = await Send(HttpMethod.Post, Url(Doc), new { }, holder, ifMatch: "\"1\"");
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Equal("\"2\"", ok.Headers.ETag!.Tag);
        Assert.Equal((Doc, 2, NewJournal, OldJournal), (ok.Json.GetProperty("documentId").GetGuid(), ok.Json.GetProperty("attempt").GetInt32(), ok.Json.GetProperty("journalEntryId").GetGuid(), ok.Json.GetProperty("previousJournalEntryId").GetGuid()));
    }

    [PostgresFact]
    public async Task With_the_production_composition_the_real_service_is_inert_over_HTTP_409_clearing_not_enabled()
    {
        await StartCa();
        var holder = await AsMember([PermissionCatalog.Codes.CommercialAccountingRecreate]);
        Assert.Equal((HttpStatusCode.Conflict, "clearing_not_enabled"), Refusal(await Send(HttpMethod.Post, Url(Doc), new { }, holder, ifMatch: "\"1\"")));
    }
}
