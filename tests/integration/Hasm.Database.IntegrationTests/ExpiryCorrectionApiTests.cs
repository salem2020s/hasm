using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using AU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using XC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemExpiryCorrection;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S3b wiring (D-256 CQ-5/CQ-17, D-483; contract docs/api-contracts/expiry-correction.md): the HTTP API of the privileged expiry correction against real PostgreSQL (disposable cluster only): authentication, the
/// single privileged permission (in no preset, separate from the tracking view permission), the session-derived company, body and query validation with the stable codes, the stale-view and unchanged refusals, the effective expiry
/// reaching the balance read, the append-only history, and exactly one audit event per correction. The fake clock stands at 2026-11-09.
/// </summary>
public class ExpiryCorrectionApiTests : StockPostingTestBase
{
    private const string Url = "/api/v1/company/stock-tracking/expiry-corrections";
    private ItemView LotItem = null!, SerItem = null!, PlainItem = null!;
    private int holders;

    private async Task Prepare()
    {
        await StartApi();
        await PreparePosting();
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        async Task<ItemView> Make(string code, bool lot, bool serial, bool expiry) =>
            Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, Fifo.GroupId, Pcs.Id, null, null, lot, serial, expiry, null, [])));
        LotItem = await Make("CLOT", true, false, true);
        SerItem = await Make("CSER", false, true, true);
        PlainItem = await Make("CPLAIN", false, false, false);
    }

    private static StockTrackingInput Lt(string code, decimal q, string? exp) => new(code, q, exp, null, null);
    private static StockTrackingInput Sr(string serial, string? exp) => new(null, null, exp, null, serial);
    private StockLineInput TL_(ItemView item, decimal q, params StockTrackingInput[] rows) => new(item.Id, Pcs.Id, q, null, rows);
    private Task<long> Corrections() => Rows(XC.Table);
    private Task<long> Events() => Sql<long>($"SELECT count(*) FROM {AU.Table} WHERE {AU.EventType} = {ExpiryCorrectionAuditEvents.Corrected}");

    private async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(params string[] permissions)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"expapi{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"expapirole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p) ON CONFLICT DO NOTHING", conn);   // the role is created WITH ConfigView, and a case lists it again: the pair is unique (23505 in hosted CI)
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {SystemSchema.RoleAssignment.Table} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, {SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, 0, NULL, NULL, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }

    private async Task Stock()
    {
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotItem, 6, Lt("A", 3, "2026-11-10"), Lt("B", 3, "2027-06-01")), TL_(SerItem, 2, Sr("S-1", "2027-06-01"), Sr("S-2", "2027-06-01")))), Amounts(60m, 20m)));
    }

    private static string Code(ApiResponse r) => r.Json.GetProperty("error").GetString()!;
    private static string FieldCode(ApiResponse r) => r.Json.GetProperty("fields")[0].GetProperty("code").GetString()!;

    [PostgresFact]
    public async Task Both_routes_need_authentication_and_the_privileged_correct_permission_which_is_separate_from_the_tracking_permissions()
    {
        await Prepare();
        await Stock();
        var body = new { itemId = LotItem.Id, lotCode = "A", newExpiry = "2027-01-01", reason = "supplier certificate" };
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, Url, body)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Url + $"?itemId={LotItem.Id}")).Status);

        foreach (var perms in new[] { Array.Empty<string>(), [PermissionCatalog.Codes.StockTrackingView, PermissionCatalog.Codes.StockTrackingConfigure, PermissionCatalog.Codes.ConfigView] })
        {
            var cookie = await SignIn(await Holder(perms));
            var post = await Send(HttpMethod.Post, Url, body, cookie: cookie);
            Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), (post.Status, Code(post)));
            var get = await Send(HttpMethod.Get, Url + $"?itemId={LotItem.Id}", cookie: cookie);
            Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), (get.Status, Code(get)));
        }
        Assert.Equal((0L, 0L), (await Corrections(), await Events()));   // a refused request writes nothing

        var holder = await SignIn(await Holder(PermissionCatalog.Codes.StockExpiryCorrect));
        Assert.Equal(HttpStatusCode.Created, (await Send(HttpMethod.Post, Url, body, cookie: holder)).Status);
        // correct is not view: it does not open the tracking reads
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "/api/v1/company/stock-tracking/balances", cookie: holder)).Status);
    }

    [PostgresFact]
    public async Task A_correction_is_stored_once_audited_once_and_the_effective_date_reaches_the_balance_read_and_the_history()
    {
        await Prepare();
        await Stock();
        var holder = await Holder(PermissionCatalog.Codes.StockExpiryCorrect);
        var cookie = await SignIn(holder);
        var viewer = await SignIn(await Holder(PermissionCatalog.Codes.StockTrackingView));

        var lot = await Send(HttpMethod.Post, Url + $"?companyId={Guid.NewGuid()}", new { itemId = LotItem.Id, lotCode = " a ", newExpiry = "2027-01-01", reason = " supplier certificate ", expectedExpiry = "2026-11-10" }, cookie: cookie);
        Assert.Equal(HttpStatusCode.Created, lot.Status);
        Assert.Contains("no-store", lot.Headers.CacheControl?.ToString() ?? "");
        Assert.Equal(("CLOT", "A", "2026-11-10", "2027-01-01", "supplier certificate", holder.Id), (lot.Json.GetProperty("itemCode").GetString(), lot.Json.GetProperty("lotCode").GetString(), lot.Json.GetProperty("oldExpiry").GetString(),
            lot.Json.GetProperty("newExpiry").GetString(), lot.Json.GetProperty("reason").GetString(), lot.Json.GetProperty("correctedBy").GetGuid()));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, lot.Json.GetProperty("serial").ValueKind);
        Assert.Equal((1L, 1L), (await Corrections(), await Events()));

        var ser = await Send(HttpMethod.Post, Url, new { itemId = SerItem.Id, serial = "S-1", newExpiry = "2027-12-31", reason = "relabelled" }, cookie: cookie);
        Assert.Equal(HttpStatusCode.Created, ser.Status);
        Assert.Equal(("S-1", "2027-06-01", "2027-12-31"), (ser.Json.GetProperty("serial").GetString(), ser.Json.GetProperty("oldExpiry").GetString(), ser.Json.GetProperty("newExpiry").GetString()));
        Assert.Equal((2L, 2L), (await Corrections(), await Events()));

        // the balance read shows the EFFECTIVE date, the register date and the corrected flag
        var bal = await Send(HttpMethod.Get, "/api/v1/company/stock-tracking/balances?kind=lot", cookie: viewer);
        var a = bal.Json.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("lotCode").GetString() == "A");
        Assert.Equal(("2027-01-01", "2026-11-10", true, "valid"), (a.GetProperty("expiresOn").GetString(), a.GetProperty("registeredExpiresOn").GetString(), a.GetProperty("expiryCorrected").GetBoolean(), a.GetProperty("state").GetString()));

        // a second correction of the same lot chains on the effective date; the history lists every one, oldest first, and filters by lot or serial
        Assert.Equal(HttpStatusCode.Created, (await Send(HttpMethod.Post, Url, new { itemId = LotItem.Id, lotCode = "A", newExpiry = "2027-02-01", reason = "again", expectedExpiry = "2027-01-01" }, cookie: cookie)).Status);
        var hist = await Send(HttpMethod.Get, Url + $"?itemId={LotItem.Id}", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, hist.Status);
        var rows = hist.Json.GetProperty("items").EnumerateArray().Select(x => (x.GetProperty("oldExpiry").GetString(), x.GetProperty("newExpiry").GetString())).ToList();
        Assert.Equal([("2026-11-10", "2027-01-01"), ("2027-01-01", "2027-02-01")], rows);
        Assert.Equal(1, (await Send(HttpMethod.Get, Url + $"?itemId={SerItem.Id}&serial=S-1", cookie: cookie)).Json.GetProperty("items").GetArrayLength());
        Assert.Equal(0, (await Send(HttpMethod.Get, Url + $"?itemId={LotItem.Id}&lotCode=B", cookie: cookie)).Json.GetProperty("items").GetArrayLength());
        Assert.Equal((3L, 3L), (await Corrections(), await Events()));
    }

    [PostgresFact]
    public async Task Refusals_carry_the_stable_codes_and_write_nothing()
    {
        await Prepare();
        await Stock();
        var cookie = await SignIn(await Holder(PermissionCatalog.Codes.StockExpiryCorrect));
        async Task<ApiResponse> Post(object body) => await Send(HttpMethod.Post, Url, body, cookie: cookie);

        // body validation: 400 validation_failed with the field code
        var r = await Post(new { });
        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (r.Status, Code(r)));
        var fields = r.Json.GetProperty("fields").EnumerateArray().Select(f => (f.GetProperty("field").GetString(), f.GetProperty("code").GetString())).ToList();
        Assert.Contains(("itemId", "required"), fields); Assert.Contains(("newExpiry", "required"), fields); Assert.Contains(("reason", "required"), fields);
        Assert.Equal("lot_or_serial_required", FieldCode(await Post(new { itemId = LotItem.Id, lotCode = "A", serial = "S-1", newExpiry = "2027-01-01", reason = "x" })));
        Assert.Equal("too_long", FieldCode(await Post(new { itemId = LotItem.Id, lotCode = "A", newExpiry = "2027-01-01", reason = new string('r', 501) })));
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(new { itemId = LotItem.Id, lotCode = "A", newExpiry = "not-a-date", reason = "x" })).Status);   // an unparsable date never reaches the service

        // domain refusals
        var nf = await Post(new { itemId = Guid.NewGuid(), lotCode = "A", newExpiry = "2027-01-01", reason = "x" });
        Assert.Equal((HttpStatusCode.NotFound, "item_not_found"), (nf.Status, Code(nf)));
        var ln = await Post(new { itemId = LotItem.Id, lotCode = "NOPE", newExpiry = "2027-01-01", reason = "x" });
        Assert.Equal((HttpStatusCode.NotFound, "lot_not_found"), (ln.Status, Code(ln)));
        var sn = await Post(new { itemId = SerItem.Id, serial = "NOPE", newExpiry = "2027-01-01", reason = "x" });
        Assert.Equal((HttpStatusCode.NotFound, "serial_not_found"), (sn.Status, Code(sn)));
        var ni = await Post(new { itemId = PlainItem.Id, lotCode = "A", newExpiry = "2027-01-01", reason = "x" });
        Assert.Equal((HttpStatusCode.Conflict, "expiry_correction_item_not_expiry"), (ni.Status, Code(ni)));
        var un = await Post(new { itemId = LotItem.Id, lotCode = "A", newExpiry = "2026-11-10", reason = "x" });
        Assert.Equal((HttpStatusCode.Conflict, "expiry_correction_unchanged"), (un.Status, Code(un)));
        var st = await Post(new { itemId = LotItem.Id, lotCode = "A", newExpiry = "2027-01-01", reason = "x", expectedExpiry = "2026-12-31" });
        Assert.Equal((HttpStatusCode.Conflict, "expiry_correction_stale"), (st.Status, Code(st)));
        Assert.Equal((0L, 0L), (await Corrections(), await Events()));

        // history query: a mistyped item id is refused, never dropped; no item is required
        var bad = await Send(HttpMethod.Get, Url + "?itemId=nope", cookie: cookie);
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_value"), (bad.Status, FieldCode(bad)));
        var none = await Send(HttpMethod.Get, Url, cookie: cookie);
        Assert.Equal((HttpStatusCode.BadRequest, "required"), (none.Status, FieldCode(none)));
    }
}
