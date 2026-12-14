using System.Net;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Microsoft.Extensions.DependencyInjection;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;

namespace Hasm.Database.IntegrationTests;

/// <summary>Shared host of the LW-M14 M-I tests: documents of the test type linked through the REAL link service (order, deliveries, invoice, return).</summary>
public abstract class DocumentFlowTestBase : Lw14TestBase
{
    protected static readonly string[] View = [PermissionCatalog.Codes.CommercialView];
    protected Guid BranchA, BranchB, Party, Approver;
    protected CommercialDocumentView Order = null!, D1 = null!, D2 = null!, Ret = null!;
    protected new CommercialDocumentView Inv = null!;

    protected new Task Start() => StartLw14Async(s => s.AddHasmDocumentFlow(), e => e.MapDocumentFlowEndpoints());

    private static DocumentLinkInput Link(Guid from, Guid to, decimal qty, string key, CommercialLinkKind kind) => new(from, 1, to, 1, (int)kind, qty, key);

    protected async Task Chain()
    {
        BranchA = await NewBranchId("FA"); BranchB = await NewBranchId("FB"); Party = await NewCustomerId("FC1"); Approver = await NewApprover();
        var (item, unit) = await NewItemAndUnit("FI1");
        Order = await NewApproved(BranchA, Party, "flow-order-001", Approver, CommercialTestType.Name, (item, unit, 10m));
        D1 = await NewApproved(BranchA, Party, "flow-deliv-001", Approver, CommercialTestType.Name, (item, unit, 4m));
        D2 = await NewApproved(BranchA, Party, "flow-deliv-002", Approver, CommercialTestType.Name, (item, unit, 6m));
        Inv = await NewApproved(BranchA, Party, "flow-invoice-01", Approver, CommercialTestType.Name, (item, unit, 4m));
        Ret = await NewApproved(BranchA, Party, "flow-return-001", Approver, CommercialTestType.Name, (item, unit, 1m));
        Ok(await Links.CreateAsync(Admin.Id, Company.Id, Link(Order.Id, D1.Id, 4m, "flow-key-000001", CommercialLinkKind.Fulfils)));
        Ok(await Links.CreateAsync(Admin.Id, Company.Id, Link(Order.Id, D2.Id, 6m, "flow-key-000002", CommercialLinkKind.Fulfils)));
        Ok(await Links.CreateAsync(Admin.Id, Company.Id, Link(D1.Id, Inv.Id, 4m, "flow-key-000003", CommercialLinkKind.Invoices)));
        Ok(await Links.CreateAsync(Admin.Id, Company.Id, Link(Inv.Id, Ret.Id, 1m, "flow-key-000004", CommercialLinkKind.Returns)));
    }

    protected static JsonElement Json(string body) => JsonDocument.Parse(body).RootElement;
    protected static string Url(Guid id, string? query = null) => $"/api/v1/company/commercial-documents/{id}/flow{query}";
}

/// <summary>LW-M14 M-I: the document flow over real HTTP and PostgreSQL. Disposable cluster only.</summary>
public class DocumentFlowEndpointTests : DocumentFlowTestBase
{
    [PostgresFact]
    public async Task The_chain_order_delivery_invoice_return_is_walked_from_any_document_and_bounded_by_depth()
    {
        await Start();
        await Chain();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(Url(Order.Id), null)).Status);
        var nobody = await SignIn(await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Company, null));
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(Url(Order.Id), nobody)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(Url(Order.Id, "?depth=x"), nobody)).Status);

        var cookie = await SignIn(await Holder(View, ScopeKind.Company, null));
        var links = await Sql<long>($"SELECT count(*) FROM {DL.Table}");
        var r = await Get(Url(Order.Id), cookie);
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Equal("no-store", r.Raw.Headers.CacheControl?.ToString());
        var j = Json(r.Body);
        Assert.False(j.GetProperty("truncated").GetBoolean()); Assert.Equal(0, j.GetProperty("hiddenNodes").GetInt32());
        var nodes = j.GetProperty("nodes").EnumerateArray().ToList();
        Assert.Equal([Order.Id, D1.Id, D2.Id, Inv.Id, Ret.Id], nodes.Select(n => n.GetProperty("id").GetGuid()));   // depth first, then date and number
        Assert.Equal([0, 1, 1, 2, 3], nodes.Select(n => n.GetProperty("depth").GetInt32()));
        Assert.Equal("approved", nodes[0].GetProperty("status").GetString());
        Assert.Equal(Order.OfficialNumber, nodes[0].GetProperty("officialNumber").GetString());
        var edges = j.GetProperty("edges").EnumerateArray().Select(e => (e.GetProperty("kind").GetString(), e.GetProperty("fromId").GetGuid(), e.GetProperty("toId").GetGuid(), e.GetProperty("quantity").GetString())).ToList();
        Assert.Equal(4, edges.Count);
        Assert.Contains(("fulfils", Order.Id, D1.Id, "4"), edges); Assert.Contains(("fulfils", Order.Id, D2.Id, "6"), edges);
        Assert.Contains(("invoices", D1.Id, Inv.Id, "4"), edges); Assert.Contains(("returns", Inv.Id, Ret.Id, "1"), edges);
        // the same connected chain from the end of it, identical on a second run
        var fromReturn = Json((await Get(Url(Ret.Id), cookie)).Body);
        Assert.Equal(new[] { Order.Id, D1.Id, D2.Id, Inv.Id, Ret.Id }.Order(), fromReturn.GetProperty("nodes").EnumerateArray().Select(n => n.GetProperty("id").GetGuid()).Order());
        Assert.Equal(r.Body, (await Get(Url(Order.Id), cookie)).Body);
        // depth bounds
        var one = Json((await Get(Url(Order.Id, "?depth=1"), cookie)).Body);
        Assert.Equal(3, one.GetProperty("nodes").GetArrayLength()); Assert.True(one.GetProperty("truncated").GetBoolean());
        var zero = Json((await Get(Url(Order.Id, "?depth=0"), cookie)).Body);
        Assert.Equal(1, zero.GetProperty("nodes").GetArrayLength()); Assert.True(zero.GetProperty("truncated").GetBoolean());
        Assert.Equal(links, await Sql<long>($"SELECT count(*) FROM {DL.Table}"));   // a read writes nothing
    }

    [PostgresFact]
    public async Task The_root_must_be_viewable_and_input_errors_name_the_field()
    {
        await Start();
        await Chain();
        var other = await SignIn(await Holder(View, ScopeKind.Branch, BranchB));
        // a branch-scoped caller of another branch cannot tell a hidden root from a missing one
        Assert.Equal(HttpStatusCode.NotFound, (await Get(Url(Order.Id), other)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(Url(Guid.NewGuid()), other)).Status);
        var mine = await SignIn(await Holder(View, ScopeKind.Branch, BranchA));
        Assert.Equal(HttpStatusCode.OK, (await Get(Url(Order.Id), mine)).Status);
        var cookie = await SignIn(await Holder(View, ScopeKind.Company, null));
        Assert.Equal(HttpStatusCode.NotFound, (await Get(Url(Guid.NewGuid()), cookie)).Status);
        async Task<string> Field(string path)
        {
            var r = await Get(path, cookie);
            Assert.Equal(HttpStatusCode.BadRequest, r.Status);
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("Npgsql", r.Body);
            return Json(r.Body).GetProperty("fields")[0].GetProperty("field").GetString()!;
        }
        Assert.Equal("depth", await Field(Url(Order.Id, "?depth=9")));
        Assert.Equal("depth", await Field(Url(Order.Id, "?depth=-1")));
        Assert.Equal("depth", await Field(Url(Order.Id, "?depth=abc")));
        Assert.Equal("depth", await Field(Url(Order.Id, "?depth=1&depth=2")));
        Assert.Equal("junk", await Field(Url(Order.Id, "?junk=1")));
        Assert.Equal("id", await Field(Url(Guid.Empty)));
        Assert.Equal("id", await Field("/api/v1/company/commercial-documents/not-a-guid/flow"));
    }
}

/// <summary>LW-M14 M-I: isolation and hostile input of the document flow. Disposable cluster only.</summary>
public class DocumentFlowIsolationTests : DocumentFlowTestBase
{
    [PostgresFact]
    public async Task A_session_never_walks_into_another_company_and_hostile_input_and_methods_are_refused_cleanly()
    {
        await Start();
        await Chain();
        var cookie = await SignIn(await Holder(View, ScopeKind.Company, null));
        var other = await ReadyCompany();
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(Url(Order.Id, $"?companyId={other.Id}"), cookie)).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = other.Id }, cookie)).Status);
        Assert.Equal(5, Json((await Get(Url(Order.Id), cookie)).Body).GetProperty("nodes").GetArrayLength());
        foreach (var hostile in new[] { "?depth=" + new string('9', 5000), "?depth=" + Uri.EscapeDataString("1; DROP TABLE x"), "?depth=99999999999999999999", "?depth=%00" })
        {
            var r = await Get(Url(Order.Id, hostile), cookie);
            Assert.True((int)r.Status is 400 or 414, $"{hostile[..Math.Min(30, hostile.Length)]}: {r.Status}");
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("   at ", r.Body); Assert.DoesNotContain("Npgsql", r.Body);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(Url(Order.Id, "?" + string.Join("&", Enumerable.Range(0, 400).Select(i => $"k{i}=v"))), cookie)).Status);
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
        {
            using var req = new HttpRequestMessage(method, Url(Order.Id)); req.Headers.Add("X-Hasm-Request", "1"); req.Headers.Add("Cookie", $"{CookieName}={cookie}");
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.SendAsync(req)).StatusCode);
        }
    }
}
