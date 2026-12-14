using System.Globalization;
using System.Net;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>Shared host and fixtures of the LW-M14 M-G tests: the real pipeline with the report routes mounted by a startup filter, tracking activated as the tracking tests do, a fake clock at 2026-11-09.</summary>
public abstract class TrackingReportTestBase : StockPostingTestBase
{
    protected const string R = "/api/v1/company/stock-tracking/reports";
    protected ItemView LotItem = null!, SerItem = null!;
    private int holders;

    private sealed class MountFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseEndpoints(e => ((IEndpointRouteBuilder)e).MapTrackingReportEndpoints());
        };
    }

    protected async Task Prepare(bool gateOn = true)
    {
        await StartApi(configure: b => b.ConfigureServices(s => { s.AddHasmTrackingReports(); s.AddSingleton<IStartupFilter>(new MountFilter()); }));
        await PreparePosting();
        if (gateOn) await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        async Task<ItemView> Make(string code, bool lot, bool serial) =>
            Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, Fifo.GroupId, Pcs.Id, null, null, lot, serial, true, null, [])));
        LotItem = await Make("TLOT", true, false);
        SerItem = await Make("TSER", false, true);
    }

    protected static StockTrackingInput Lt(string code, decimal q, string? exp) => new(code, q, exp, null, null);
    protected static StockTrackingInput Sr(string serial, string? exp) => new(null, null, exp, null, serial);
    protected StockLineInput TL_(ItemView item, decimal q, params StockTrackingInput[] rows) => new(item.Id, Pcs.Id, q, null, rows);

    /// <summary>W1: lots A (2026-11-10, within the 30 day window of the fake clock) and B (2027-06-01) and two serials; W2: lot C (2026-11-20).</summary>
    protected async Task Stock()
    {
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotItem, 6, Lt("A", 3, "2026-11-10"), Lt("B", 3, "2027-06-01")), TL_(SerItem, 2, Sr("S-1", "2027-06-01"), Sr("S-2", "2027-06-01")))), Amounts(60m, 20m)));
        Ok(await Post(await Approved(Receipt(W2, "2026-03-02", TL_(LotItem, 4, Lt("C", 4, "2026-11-20")))), Amounts(40m)));
    }

    /// <summary>A member holding the given (permission set, scope, scope id) grants, each as its own role.</summary>
    protected async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(params (string[] Permissions, ScopeKind Scope, Guid? ScopeId)[] grants)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"trkrep{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var k = 0;
        foreach (var (permissions, scope, scopeId) in grants)
        {
            var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"trkreprole{n}_{++k}", [PermissionCatalog.Codes.ConfigView]);
            Assert.True(role.IsOk, role.Code);
            await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
            await conn.OpenAsync();
            foreach (var code in permissions)
            {
                await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p) ON CONFLICT DO NOTHING", conn);
                rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
                await rp.ExecuteNonQueryAsync();
            }
            await using var ins = new NpgsqlCommand(
                $"INSERT INTO {SystemSchema.RoleAssignment.Table} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
                $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.WarehouseScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, NULL, @we, now(), @g)", conn);
            ins.Parameters.AddWithValue("we", scope == ScopeKind.Warehouse ? 1L : DBNull.Value);
            ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id);
            ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
            await ins.ExecuteNonQueryAsync();
        }
        return user;
    }

    protected static readonly string[] ViewCode = [PermissionCatalog.Codes.StockTrackingView];
    protected static readonly string[] ExportCode = [PermissionCatalog.Codes.StockBalanceExport];

    protected async Task<(HttpStatusCode Status, string Body, byte[] Bytes, HttpResponseMessage Raw)> Get(string path, string? cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Hasm-Request", "1");
        if (cookie is not null) request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        var response = await client.SendAsync(request);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        return (response.StatusCode, System.Text.Encoding.UTF8.GetString(bytes), bytes, response);
    }

    protected static string Dec(decimal d) => (d / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);
    protected static JsonElement Json(string body) => JsonDocument.Parse(body).RootElement;
    protected static string Row(JsonElement i) => string.Join('|', i.GetProperty("kind").GetString(), i.GetProperty("itemCode").GetString(), i.GetProperty("warehouseCode").GetString(), i.GetProperty("lotCode").GetString(), i.GetProperty("serial").GetString(),
        i.GetProperty("quantity").GetString(), i.GetProperty("expiresOn").GetString(), i.GetProperty("state").GetString(), i.GetProperty("daysToExpiry").ToString());
    protected static string Row(TrackingBalanceRow r) => string.Join('|', r.Kind, r.ItemCode, r.WarehouseCode, r.LotCode, r.Serial, Dec(r.Quantity), r.ExpiresOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.State, r.DaysToExpiry?.ToString(CultureInfo.InvariantCulture) ?? "");
    protected static new List<string> Rows(string body) => [.. Json(body).GetProperty("items").EnumerateArray().Select(Row)];
}

/// <summary>LW-M14 M-G: tracking balance, expiry register and trace reports over real HTTP and PostgreSQL. Disposable cluster only.</summary>
public class TrackingReportEndpointTests : TrackingReportTestBase
{
    [PostgresFact]
    public async Task Balances_equal_the_existing_read_and_the_register_is_the_same_rows_by_expiry_with_the_existing_states()
    {
        await Prepare();
        await Stock();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get($"{R}/balances", null)).Status);
        var nobody = await SignIn(await Holder((ExportCode, ScopeKind.Company, null)));
        foreach (var p in new[] { $"{R}/balances", $"{R}/balances?junk=1", $"{R}/expiry-register?state=x", $"{R}/trace?kind=lot" }) Assert.Equal(HttpStatusCode.Forbidden, (await Get(p, nobody)).Status);

        var cookie = await SignIn(await Holder((ViewCode, ScopeKind.Company, null)));
        var counts = await Counts();
        var oracle = new TrackingBalanceService(Resolver, Clock);
        foreach (var (query, existing) in new[]
        {
            ("", new TrackingBalanceQuery()), ("?kind=lot", new TrackingBalanceQuery(Kind: "lot")), ("?kind=serial", new TrackingBalanceQuery(Kind: "serial")), ("?state=expiring_soon", new TrackingBalanceQuery(State: "expiring_soon")),
            ("?state=expired&asOf=2027-01-01", new TrackingBalanceQuery(State: "expired", AsOf: new DateOnly(2027, 1, 1))), ("?state=valid", new TrackingBalanceQuery(State: "valid")),
        })
        {
            var mine = await Get($"{R}/balances{query}", cookie);
            Assert.Equal(HttpStatusCode.OK, mine.Status);
            Assert.Equal("no-store", mine.Raw.Headers.CacheControl?.ToString());
            var expected = (await oracle.ListAsync(Company.Id, existing)).Value!;
            Assert.Equal(expected.Items.Select(Row), Rows(mine.Body));
            Assert.Equal(expected.Total, Json(mine.Body).GetProperty("total").GetInt64());
        }
        Assert.Equal(5L, Json((await Get($"{R}/balances", cookie)).Body).GetProperty("total").GetInt64());   // lots A, B, C and serials S-1, S-2

        // the register: only rows with an expiry, soonest first, default states expired + expiring soon; the same state words as the balances
        var reg = await Get($"{R}/expiry-register", cookie);
        Assert.Equal([$"lot|TLOT|{W1.Data.Code}|A||3|2026-11-10|expiring_soon|1", $"lot|TLOT|{W2.Data.Code}|C||4|2026-11-20|expiring_soon|11"], Rows(reg.Body));
        var later = Json((await Get($"{R}/expiry-register?asOf=2027-01-01", cookie)).Body).GetProperty("items").EnumerateArray().Select(i => (i.GetProperty("lotCode").GetString(), i.GetProperty("state").GetString())).ToList();
        Assert.Equal([("A", "expired"), ("C", "expired")], later);
        var valid = Json((await Get($"{R}/expiry-register?state=valid", cookie)).Body).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("state").GetString()).Distinct().ToList();
        Assert.Equal(["valid"], valid);
        Assert.Equal(counts, await Counts());   // reads write nothing
    }

    [PostgresFact]
    public async Task Exports_intersect_the_warehouses_with_the_export_permission_and_say_partial_scope_and_an_empty_intersection_is_forbidden()
    {
        await Prepare();
        await Stock();
        var both = await SignIn(await Holder((ViewCode, ScopeKind.Company, null), (ExportCode, ScopeKind.Warehouse, W1.Id), (ExportCode, ScopeKind.Warehouse, W2.Id)));
        var w1Only = await SignIn(await Holder((ViewCode, ScopeKind.Company, null), (ExportCode, ScopeKind.Warehouse, W1.Id)));
        var viewOnly = await SignIn(await Holder((ViewCode, ScopeKind.Company, null)));

        var all = await Get($"{R}/balances?format=csv", both);
        Assert.Equal(HttpStatusCode.OK, all.Status);
        Assert.False(all.Raw.Headers.Contains(TrackingReportEndpoints.PartialHeader));
        Assert.Contains("TLOT", all.Body); Assert.Contains(W2.Data.Code, all.Body); Assert.Contains(W1.Data.Code, all.Body);

        var partial = await Get($"{R}/balances?format=csv", w1Only);
        Assert.Equal(HttpStatusCode.OK, partial.Status);
        Assert.Equal("true", partial.Raw.Headers.GetValues(TrackingReportEndpoints.PartialHeader).Single());
        Assert.Contains(W1.Data.Code, partial.Body); Assert.DoesNotContain(W2.Data.Code, partial.Body);
        Assert.Contains("excludes the warehouses", partial.Body);

        // a requested warehouse the caller may not export is not disclosed: forbidden, like no warehouse at all
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}/balances?format=csv&warehouseId={W2.Id}", w1Only)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}/balances?format=csv", viewOnly)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}/expiry-register?format=pdf", viewOnly)).Status);
        var one = await Get($"{R}/balances?format=csv&warehouseId={W1.Id}", w1Only);
        Assert.Equal(HttpStatusCode.OK, one.Status);
        Assert.False(one.Raw.Headers.Contains(TrackingReportEndpoints.PartialHeader));   // the requested warehouse is fully exported

        var xlsx = await Get($"{R}/expiry-register?format=xlsx", both);
        Assert.Equal((byte)'P', xlsx.Bytes[0]); Assert.Equal((byte)'K', xlsx.Bytes[1]);
        var pdf = await Get($"{R}/balances?format=pdf&lang=ar", both);
        Assert.StartsWith("%PDF", pdf.Body);
        // the JSON read carries partialScope false (company scope read gate)
        Assert.False(Json((await Get($"{R}/balances", w1Only)).Body).GetProperty("partialScope").GetBoolean());
    }

    [PostgresFact]
    public async Task An_export_above_the_200_row_page_cap_is_complete_ordered_and_deterministic()
    {
        await Prepare();
        const int n = 230;
        var rows = Enumerable.Range(0, n).Select(i => Lt($"LOT-{i:000}", 1, "2027-06-01")).ToArray();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotItem, n, rows))), Amounts(230m)));
        var cookie = await SignIn(await Holder((ViewCode, ScopeKind.Company, null), (ExportCode, ScopeKind.Warehouse, W1.Id)));
        var a = await Get($"{R}/balances?format=csv", cookie);
        Assert.Equal(HttpStatusCode.OK, a.Status);
        var positions = Enumerable.Range(0, n).Select(i => a.Body.IndexOf($"LOT-{i:000}", StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, positions);
        Assert.Equal(positions.OrderBy(p => p), positions);
        Assert.Equal(positions.Count, positions.Distinct().Count());
        Assert.Equal(a.Body, (await Get($"{R}/balances?format=csv", cookie)).Body);   // two runs identical
        // the JSON page is capped at 200 and says the total
        var page = Json((await Get($"{R}/balances?take=200", cookie)).Body);
        Assert.Equal(200, page.GetProperty("items").GetArrayLength()); Assert.Equal(n, page.GetProperty("total").GetInt64());
        Assert.Equal(n - 200, Json((await Get($"{R}/balances?skip=200&take=200", cookie)).Body).GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}/balances?take=201", cookie)).Status);
    }

    [PostgresFact]
    public async Task The_trace_report_equals_the_existing_trace_and_its_export_is_restricted_to_exportable_warehouses()
    {
        await Prepare();
        await Stock();
        var cookie = await SignIn(await Holder((ViewCode, ScopeKind.Company, null), (ExportCode, ScopeKind.Warehouse, W1.Id)));
        var w2 = await SignIn(await Holder((ViewCode, ScopeKind.Company, null), (ExportCode, ScopeKind.Warehouse, W2.Id)));
        var json = Json((await Get($"{R}/trace?kind=lot&itemId={LotItem.Id}&lotCode=A", cookie)).Body);
        var existing = (await new TrackingTraceService(Resolver).TraceLotAsync(Company.Id, LotItem.Id, "A")).Value!;
        Assert.Equal(existing.Total, json.GetProperty("total").GetInt64());
        Assert.Equal(existing.Items.Select(m => m.EntryId), json.GetProperty("items").EnumerateArray().Select(m => m.GetProperty("entryId").GetInt64()));
        var serial = Json((await Get($"{R}/trace?kind=serial&itemId={SerItem.Id}&serial=S-1", cookie)).Body);
        Assert.Equal("S-1", serial.GetProperty("subject").GetProperty("serial").GetString());

        var csv = await Get($"{R}/trace?kind=lot&itemId={LotItem.Id}&lotCode=A&format=csv", cookie);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.Contains("stock_document", csv.Body);
        Assert.False(csv.Raw.Headers.Contains(TrackingReportEndpoints.PartialHeader));
        // a caller who may export only W2 gets none of the W1 movements and is told so
        var other = await Get($"{R}/trace?kind=lot&itemId={LotItem.Id}&lotCode=A&format=csv", w2);
        Assert.Equal(HttpStatusCode.OK, other.Status);
        Assert.Equal("true", other.Raw.Headers.GetValues(TrackingReportEndpoints.PartialHeader).Single());
        Assert.DoesNotContain("stock_document", other.Body);
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"{R}/trace?kind=lot&itemId={LotItem.Id}&lotCode=NOPE", cookie)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"{R}/trace?kind=serial&itemId={SerItem.Id}&serial=NOPE&format=csv", cookie)).Status);
    }

    [PostgresFact]
    public async Task Input_errors_name_the_field_and_a_company_with_tracking_off_answers_empty_without_inventing_anything()
    {
        await Prepare(gateOn: false);
        var cookie = await SignIn(await Holder((ViewCode, ScopeKind.Company, null), (ExportCode, ScopeKind.Warehouse, W1.Id)));
        var empty = Json((await Get($"{R}/balances", cookie)).Body);
        Assert.Equal(0, empty.GetProperty("total").GetInt64()); Assert.Equal(0, empty.GetProperty("items").GetArrayLength());
        Assert.Equal(0, Json((await Get($"{R}/expiry-register", cookie)).Body).GetProperty("items").GetArrayLength());
        async Task<string> Field(string path)
        {
            var r = await Get(path, cookie);
            Assert.Equal(HttpStatusCode.BadRequest, r.Status);
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("Npgsql", r.Body);
            return Json(r.Body).GetProperty("fields")[0].GetProperty("field").GetString()!;
        }
        Assert.Equal("junk", await Field($"{R}/balances?junk=1"));
        Assert.Equal("itemId", await Field($"{R}/balances?itemId=nope"));
        Assert.Equal("warehouseId", await Field($"{R}/balances?warehouseId={Guid.Empty}"));
        Assert.Equal("kind", await Field($"{R}/balances?kind=box"));
        Assert.Equal("state", await Field($"{R}/expiry-register?state=old"));
        Assert.Equal("asOf", await Field($"{R}/balances?asOf=2026-13-40"));
        Assert.Equal("skip", await Field($"{R}/balances?skip=-1"));
        Assert.Equal("take", await Field($"{R}/balances?take=0"));
        Assert.Equal("format", await Field($"{R}/balances?format=docx"));
        Assert.Equal("columns", await Field($"{R}/balances?columns=kind"));
        Assert.Equal("kind", await Field($"{R}/balances?kind=lot&kind=serial"));
        Assert.Equal("kind", await Field($"{R}/trace?itemId={Guid.NewGuid()}&lotCode=A"));
        Assert.Equal("itemId", await Field($"{R}/trace?kind=lot&lotCode=A"));
        Assert.Equal("lotCode", await Field($"{R}/trace?kind=lot&itemId={Guid.NewGuid()}"));
        Assert.Equal("serial", await Field($"{R}/trace?kind=lot&itemId={Guid.NewGuid()}&lotCode=A&serial=S"));
        Assert.Equal("serial", await Field($"{R}/trace?kind=serial&itemId={Guid.NewGuid()}"));
    }
}

/// <summary>LW-M14 M-G: isolation and hostile input of the tracking reports. Disposable cluster only.</summary>
public class TrackingReportIsolationTests : TrackingReportTestBase
{
    [PostgresFact]
    public async Task A_session_reads_only_its_own_company_and_hostile_input_and_methods_are_refused_cleanly()
    {
        await Prepare();
        await Stock();
        var cookie = await SignIn(await Holder((ViewCode, ScopeKind.Company, null), (ExportCode, ScopeKind.Warehouse, W1.Id)));
        Assert.Equal(HttpStatusCode.OK, (await Get($"{R}/balances", cookie)).Status);
        var other = await ReadyCompany();
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}/balances?companyId={other.Id}", cookie)).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = other.Id }, cookie)).Status);
        Assert.Equal(5L, Json((await Get($"{R}/balances", cookie)).Body).GetProperty("total").GetInt64());   // still the own company

        foreach (var hostile in new[] { "&itemId=" + new string('a', 5000), "&state=" + Uri.EscapeDataString("valid' OR 1=1 --"), "&asOf=0000-00-00", "&columns=" + new string('x', 3000), "&format=csv%00", "&lang=" + new string('z', 4000), "&skip=99999999999999999999" })
        {
            var r = await Get($"{R}/balances?kind=lot{hostile}", cookie);
            Assert.True((int)r.Status is 400 or 414, $"{hostile[..Math.Min(30, hostile.Length)]}: {r.Status}");
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("   at ", r.Body); Assert.DoesNotContain("Npgsql", r.Body);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}/balances?" + string.Join("&", Enumerable.Range(0, 400).Select(i => $"k{i}=v")), cookie)).Status);
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
        {
            using var req = new HttpRequestMessage(method, $"{R}/balances"); req.Headers.Add("X-Hasm-Request", "1"); req.Headers.Add("Cookie", $"{CookieName}={cookie}");
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.SendAsync(req)).StatusCode);
        }
    }
}
