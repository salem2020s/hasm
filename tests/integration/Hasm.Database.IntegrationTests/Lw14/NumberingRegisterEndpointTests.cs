using System.Net;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Sales;
using Microsoft.Extensions.DependencyInjection;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;

namespace Hasm.Database.IntegrationTests;

/// <summary>Shared host of the LW-M14 M-H tests: numbers are issued by approving real sales documents; one is voided by the real cancel path.</summary>
public abstract class NumberingRegisterTestBase : Lw14TestBase
{
    protected const string R = "/api/v1/company/numbering-register";
    protected static readonly string[] View = [PermissionCatalog.Codes.NumberingView];
    protected Guid BranchA, BranchB;

    protected new Task Start() => StartLw14Async(s => s.AddHasmNumberingRegister(), e => e.MapNumberingRegisterEndpoints());

    protected async Task<(Guid Cancelled, int Total)> Issue()
    {
        BranchA = await NewBranchId("NA"); BranchB = await NewBranchId("NB");
        var customer = await NewCustomerId("NC1"); var (item, unit) = await NewItemAndUnit("NI1"); var approver = await NewApprover();
        var a1 = await ApprovedSale(SalesDocumentTypes.SalesInvoice, BranchA, customer, approver, null, null, (item, unit, 1m));
        var a2 = await ApprovedSale(SalesDocumentTypes.SalesInvoice, BranchA, customer, approver, null, null, (item, unit, 1m));
        await ApprovedSale(SalesDocumentTypes.SalesInvoice, BranchA, customer, approver, null, null, (item, unit, 1m));
        await ApprovedSale(SalesDocumentTypes.SalesInvoice, BranchB, customer, approver, null, null, (item, unit, 1m));
        await ApprovedSale(SalesDocumentTypes.SalesReturn, BranchA, customer, approver, null, null, (item, unit, 1m));
        Ok(await FDocs.CancelAsync(Admin.Id, Company.Id, a2.Id, a2.Revision + 0, "issued by mistake"));
        _ = a1;
        return (a2.Id, 5);
    }

    protected static JsonElement Json(string body) => JsonDocument.Parse(body).RootElement;
}

/// <summary>LW-M14 M-H: numbering register and continuity over real HTTP and PostgreSQL. Disposable cluster only.</summary>
public class NumberingRegisterEndpointTests : NumberingRegisterTestBase
{
    [PostgresFact]
    public async Task The_register_lists_every_issued_number_with_voided_ones_kept_and_the_summary_counts_voided_as_present()
    {
        await Start();
        var (cancelled, total) = await Issue();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(R, null)).Status);
        var nobody = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null));
        foreach (var p in new[] { R, $"{R}?junk=1", $"{R}/summary", $"{R}?state=x" }) Assert.Equal(HttpStatusCode.Forbidden, (await Get(p, nobody)).Status);

        var cookie = await SignIn(await Holder(View, ScopeKind.Company, null));
        var rows = await Sql<long>($"SELECT count(*) FROM {NI.Table}");
        var all = await Get(R, cookie);
        Assert.True(all.Status == HttpStatusCode.OK, all.Status + " " + all.Body);
        Assert.Equal("no-store", all.Raw.Headers.CacheControl?.ToString());
        var j = Json(all.Body);
        Assert.Equal(rows, j.GetProperty("total").GetInt64());
        Assert.Equal(total, j.GetProperty("items").GetArrayLength());
        var items = j.GetProperty("items").EnumerateArray().ToList();
        // total order: document type, then scope, then value
        var keys = items.Select(i => (i.GetProperty("docType").GetString()!, i.GetProperty("branchId").ToString(), i.GetProperty("value").GetInt64())).ToList();
        Assert.Equal(keys.Select(k => k.Item1).OrderBy(x => x, StringComparer.Ordinal), keys.Select(k => k.Item1));
        foreach (var g in keys.GroupBy(k => (k.Item1, k.Item2))) Assert.Equal(g.Select(k => k.Item3).Order(), g.Select(k => k.Item3));
        var voided = Json((await Get($"{R}?state=voided", cookie)).Body);
        Assert.Equal(1, voided.GetProperty("total").GetInt64());
        var v = voided.GetProperty("items")[0];
        Assert.Equal("voided", v.GetProperty("state").GetString());
        Assert.Equal("issued by mistake", v.GetProperty("voidReason").GetString());
        Assert.Equal(Admin.Id, v.GetProperty("voidedBy").GetGuid());
        Assert.Equal(total - 1, Json((await Get($"{R}?state=issued", cookie)).Body).GetProperty("total").GetInt64());
        var oracleA = await Sql<long>($"SELECT count(*) FROM {NI.Table} WHERE {NI.DocType} = '{SalesDocumentTypes.SalesInvoice}' AND {NI.BranchId} = '{BranchA}'");
        var filteredA = Json((await Get($"{R}?docType={SalesDocumentTypes.SalesInvoice}&branchId={BranchA}", cookie)).Body).GetProperty("total").GetInt64();
        Assert.Equal(oracleA, filteredA);
        Assert.True(filteredA is 0 or 3);   // 3 when the rule numbers per branch, 0 when the register stores no branch for it
        var paged = Json((await Get($"{R}?limit=2&offset=1", cookie)).Body);
        Assert.Equal(2, paged.GetProperty("items").GetArrayLength()); Assert.Equal(total, paged.GetProperty("total").GetInt64());
        Assert.Equal(items[1].GetProperty("id").GetInt64(), paged.GetProperty("items")[0].GetProperty("id").GetInt64());

        // continuity: the voided number is present, so nothing is missing
        var s = Json((await Get($"{R}/summary", cookie)).Body);
        var groups = s.GetProperty("groups").EnumerateArray().ToList();
        Assert.All(groups, g => { Assert.Equal(0, g.GetProperty("missingCount").GetInt64()); Assert.Empty(g.GetProperty("missingValues").EnumerateArray()); Assert.False(g.GetProperty("missingTruncated").GetBoolean()); });
        Assert.Equal(total, groups.Sum(g => g.GetProperty("issued").GetInt64()));
        Assert.Equal(1, groups.Sum(g => g.GetProperty("voided").GetInt64()));
        Assert.All(groups, g => Assert.True(g.GetProperty("maxValue").GetInt64() - g.GetProperty("minValue").GetInt64() + 1 == g.GetProperty("issued").GetInt64()));
        _ = cancelled;
        Assert.Equal(rows, await Sql<long>($"SELECT count(*) FROM {NI.Table}"));   // reads write nothing
    }

    [PostgresFact]
    public async Task Exports_are_complete_and_formats_work_and_input_errors_name_the_field()
    {
        await Start();
        await Issue();
        // C1b (D-636): csv/xlsx/pdf need company.numbering.export in addition to the view permission; json and the default read do not.
        var viewOnly = await SignIn(await Holder(View, ScopeKind.Company, null));
        Assert.Equal(HttpStatusCode.OK, (await Get($"{R}", viewOnly)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Get($"{R}?format=json", viewOnly)).Status);
        foreach (var f in new[] { "csv", "xlsx", "pdf" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}?format={f}", viewOnly)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}/summary?format={f}", viewOnly)).Status);
        }
        var cookie = await SignIn(await Holder([.. View, "company.numbering.export"], ScopeKind.Company, null));
        var csv = await Get($"{R}?format=csv", cookie);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.Contains(SalesDocumentTypes.SalesInvoice, csv.Body);
        Assert.Equal(csv.Body, (await Get($"{R}?format=csv", cookie)).Body);
        var withReason = await Get($"{R}?format=csv&columns=docType,number,state,voidReason", cookie);
        Assert.Contains("issued by mistake", withReason.Body);
        var x = await Get($"{R}/summary?format=xlsx", cookie);
        Assert.Equal((byte)'P', x.Bytes[0]);
        Assert.StartsWith("%PDF", (await Get($"{R}/summary?format=pdf&lang=ar", cookie)).Body);
        Assert.Contains(SalesDocumentTypes.SalesInvoice, (await Get($"{R}/summary?format=csv", cookie)).Body);

        async Task<string> Field(string path)
        {
            var r = await Get(path, cookie);
            Assert.Equal(HttpStatusCode.BadRequest, r.Status);
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("Npgsql", r.Body);
            return Json(r.Body).GetProperty("fields")[0].GetProperty("field").GetString()!;
        }
        Assert.Equal("junk", await Field($"{R}?junk=1"));
        Assert.Equal("state", await Field($"{R}?state=x"));
        Assert.Equal("docType", await Field($"{R}?docType=" + Uri.EscapeDataString("a'b")));
        Assert.Equal("branchId", await Field($"{R}?branchId=nope"));
        Assert.Equal("fiscalYearId", await Field($"{R}/summary?fiscalYearId={Guid.Empty}"));
        Assert.Equal("offset", await Field($"{R}?offset=-1"));
        Assert.Equal("limit", await Field($"{R}?limit=201"));
        Assert.Equal("format", await Field($"{R}?format=docx"));
        Assert.Equal("columns", await Field($"{R}?columns=docType"));
        Assert.Equal("docType", await Field($"{R}?docType=a&docType=b"));
    }
}

/// <summary>LW-M14 M-H: isolation and hostile input of the numbering register. Disposable cluster only.</summary>
public class NumberingRegisterIsolationTests : NumberingRegisterTestBase
{
    [PostgresFact]
    public async Task A_session_reads_only_its_own_company_and_hostile_input_and_methods_are_refused_cleanly()
    {
        await Start();
        var (_, total) = await Issue();
        var cookie = await SignIn(await Holder(View, ScopeKind.Company, null));
        var other = await ReadyCompany();
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}?companyId={other.Id}", cookie)).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = other.Id }, cookie)).Status);
        Assert.Equal(total, Json((await Get(R, cookie)).Body).GetProperty("total").GetInt64());
        foreach (var hostile in new[] { "&docType=" + new string('a', 5000), "&state=" + Uri.EscapeDataString("all' OR 1=1 --"), "&offset=99999999999999999999", "&columns=" + new string('x', 3000), "&format=csv%00", "&branchId=" + Uri.EscapeDataString("' OR 1=1") })
        {
            var r = await Get($"{R}?x=1{hostile}", cookie);
            Assert.True((int)r.Status is 400 or 414, $"{hostile[..Math.Min(30, hostile.Length)]}: {r.Status}");
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("   at ", r.Body); Assert.DoesNotContain("Npgsql", r.Body);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}?" + string.Join("&", Enumerable.Range(0, 400).Select(i => $"k{i}=v")), cookie)).Status);
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
        {
            using var req = new HttpRequestMessage(method, R); req.Headers.Add("X-Hasm-Request", "1"); req.Headers.Add("Cookie", $"{CookieName}={cookie}");
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.SendAsync(req)).StatusCode);
        }
    }
}
