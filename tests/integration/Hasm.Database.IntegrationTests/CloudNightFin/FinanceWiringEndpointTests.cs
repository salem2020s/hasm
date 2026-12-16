using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.Cheques.Register;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Receivables.Allocation;
using AR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AllocationRecord;
using C = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Cheque;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// CLOUD-NIGHT-FIN: the REAL Program.cs composition over real sessions and PostgreSQL (nothing is mounted on top). The cheque and allocation WRITE routes answer in their fail-closed order: 401, 409, 403 (code held nowhere), 404 (branch or target not covered), 501 (gate closed),
/// and a refused or gated write changes nothing. The open-items export refuses 403 before it judges a parameter. Disposable cluster only (NOT RUN by the author: Cloud PostgreSQL runs go through scripts/test-pg/cloud-validate.sh).
/// </summary>
public class FinanceWiringEndpointTests : Lw14TestBase
{
    private const string Cheques = "/api/v1/company/cheques", Recv = "/api/v1/company/receivables";

    private static object ChequeBody(Guid branch, string number) => new { direction = "incoming", branchId = branch, bankName = "Bank A", chequeNumber = number, currencyCode = "JOD", amount = "100", issueDate = "2026-06-01", dueDate = "2026-07-01", idempotencyKey = $"wire-{number}-key" };

    [PostgresFact]
    public async Task Cheque_write_routes_refuse_in_order_and_the_closed_gate_writes_nothing()
    {
        await StartLw14Async(_ => { }, _ => { });
        var a = await NewBranchId("WA"); var b = await NewBranchId("WB");
        var nobody = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null));
        var regA = await SignIn(await Holder([AuthorizedChequeService.RegisterCode], ScopeKind.Branch, a));
        var trA = await SignIn(await Holder([AuthorizedChequeService.TransitionCode], ScopeKind.Branch, a));
        var trB = await SignIn(await Holder([AuthorizedChequeService.TransitionCode], ScopeKind.Branch, b));
        var before = await Sql<long>($"SELECT count(*) FROM {C.Table}");

        // 401 anonymous and forged; 409 without a selected company
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, Cheques, ChequeBody(a, "W-1"))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, Cheques, ChequeBody(a, "W-1"), "forged")).Status);
        var noCompany = await SignIn(await Holder([AuthorizedChequeService.RegisterCode], ScopeKind.Company, null), selectCompany: false);
        var nc = await Send(HttpMethod.Post, Cheques, ChequeBody(a, "W-1"), noCompany);
        Assert.Equal(HttpStatusCode.Conflict, nc.Status); Assert.Equal("company_not_selected", nc.Error);

        // 403: the code is held nowhere (a malformed body must not change that answer)
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, Cheques, ChequeBody(a, "W-1"), nobody)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, Cheques, new { amount = "not-a-number" }, nobody)).Status);
        // 404: the branch is not covered (no existence leak), then 501 while the gate is closed
        var other = await Send(HttpMethod.Post, Cheques, ChequeBody(b, "W-1"), regA);
        Assert.Equal(HttpStatusCode.NotFound, other.Status); Assert.Equal("branch_not_found", other.Error);
        var shut = await Send(HttpMethod.Post, Cheques, ChequeBody(a, "W-1"), regA);
        Assert.Equal(HttpStatusCode.NotImplemented, shut.Status); Assert.Equal("cheque_writes_not_enabled", shut.Error);
        Assert.Equal("no-store", shut.Headers.CacheControl?.ToString());
        Assert.Equal(before, await Sql<long>($"SELECT count(*) FROM {C.Table}"));

        // transitions: an existing cheque registered through the service (test only), then the same order
        var chequeSvc = new ChequeRegisterService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        var made = await chequeSvc.RegisterAsync(Admin.Id, Company.Id, new ChequeInput(ChequeDirection.Incoming, a, "Bank A", "W-9", null, "JOD", 100m, new DateOnly(2026, 6, 1), new DateOnly(2026, 7, 1), "wire-seed-key-9"));
        Assert.True(made.IsOk, made.Code);
        var path = $"{Cheques}/{made.Value!.Id}/transitions";
        var move = new { toState = "deposited", note = "deposit", idempotencyKey = "wire-move-key-1" };
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, path, move, nobody, ifMatch: $"\"{made.Value.Revision}\"")).Status);
        var hidden = await Send(HttpMethod.Post, path, move, trB, ifMatch: $"\"{made.Value.Revision}\"");
        Assert.Equal(HttpStatusCode.NotFound, hidden.Status); Assert.Equal("cheque_not_found", hidden.Error);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"{Cheques}/{Guid.NewGuid()}/transitions", move, trA, ifMatch: "\"1\"")).Status);
        var gated = await Send(HttpMethod.Post, path, move, trA, ifMatch: $"\"{made.Value.Revision}\"");
        Assert.Equal(HttpStatusCode.NotImplemented, gated.Status); Assert.Equal("cheque_writes_not_enabled", gated.Error);
        Assert.Equal(ChequeState.Portfolio, (await chequeSvc.GetAsync(Company.Id, made.Value.Id))!.State);
        Assert.Equal(before + 1, await Sql<long>($"SELECT count(*) FROM {C.Table}"));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{Cheques}/not-a-guid/transitions", move, trA)).Status);
    }

    [PostgresFact]
    public async Task Allocation_write_routes_refuse_without_the_code_and_for_an_unknown_target_and_write_nothing()
    {
        await StartLw14Async(_ => { }, _ => { });
        var nobody = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null));
        var allocator = await SignIn(await Holder([AuthorizedAllocationService.Allocate], ScopeKind.Company, null));
        var before = await Sql<long>($"SELECT count(*) FROM {AR.Table}");
        var body = new { direction = "receivable", sourceKind = "document", sourceId = Guid.NewGuid(), targetDocumentId = Guid.NewGuid(), amount = "10", idempotencyKey = "wire-alloc-key-1" };

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, $"{Recv}/allocations", body)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Recv}/allocations", body, nobody)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"{Recv}/allocations", body, allocator)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Recv}/allocations/{Guid.NewGuid()}/approve", new { }, nobody)).Status);
        Assert.Equal(before, await Sql<long>($"SELECT count(*) FROM {AR.Table}"));
    }

    [PostgresFact]
    public async Task Open_items_export_judges_the_permission_before_any_parameter_and_an_empty_composition_exports_nothing()
    {
        await StartLw14Async(_ => { }, _ => { });
        var nobody = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null));
        var viewer = await SignIn(await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Company, null));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, $"{Recv}/open-items/export?kind=receivable&format=csv")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Recv}/open-items/export?kind=nonsense&bogus=1", cookie: nobody)).Status);   // 403 before 400
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Recv}/open-items/export?kind=nonsense&format=csv", cookie: viewer)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Recv}/open-items/export?kind=receivable&format=csv&bogus=1", cookie: viewer)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Recv}/open-items/export?kind=receivable&format=csv&asOf=2001-01-01", cookie: viewer)).Status);   // current amounts only
    }
}
