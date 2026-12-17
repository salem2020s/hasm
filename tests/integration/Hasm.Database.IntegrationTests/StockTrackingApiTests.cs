using System.Net;
using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S5 (Claude part, D-489): the HTTP API of the tracking reads against real PostgreSQL (disposable cluster only): authorization (no permission, view only, configure), session-derived company, query validation and paging
/// limits, the DTO shape (balance rows with the derived expiry state, the tracking details on stock document lines), the trace of a lot and of a serial across a transfer and a reversal, the trace of a document line, the settings
/// update with If-Match, and that the gate OFF changes no refusal.
/// </summary>
public class StockTrackingApiTests : StockPostingTestBase
{
    private const string Base = "/api/v1/company/stock-tracking";
    private ItemView LotItem = null!, SerItem = null!;
    private int holders;

    private async Task Prepare(bool gate = true)
    {
        await StartApi();
        await PreparePosting();
        if (gate) await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        async Task<ItemView> Make(string code, bool lot, bool serial) =>
            Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, Fifo.GroupId, Pcs.Id, null, null, lot, serial, true, null, [])));
        LotItem = await Make("ALOT", true, false);
        SerItem = await Make("ASER", false, true);
    }

    private static StockTrackingInput Lt(string code, decimal q, string? exp) => new(code, q, exp, null, null);
    private static StockTrackingInput Sr(string serial, string? exp) => new(null, null, exp, null, serial);
    private StockLineInput TL_(ItemView item, decimal q, params StockTrackingInput[] rows) => new(item.Id, Pcs.Id, q, null, rows);

    private async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(params string[] permissions)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"apitrack{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"apitrackrole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {SystemSchema.RoleAssignment.Table} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, {SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, 0, NULL, NULL, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }

    private Task<ConfigResult<StockPostingView>> Reverse(StockPostingView p) => Posting.ReverseAsync(Admin.Id, Company.Id, p.DocumentId, new StockReverseInput(p.EffectiveDate, "wrong"));

    private static readonly string[] Reads = [Base + "/settings", Base + "/balances", Base + "/trace/lot?itemId=6f1d3c0a-0000-4000-8000-000000000001&lotCode=X", Base + "/trace/serial?itemId=6f1d3c0a-0000-4000-8000-000000000001&serial=X",
        Base + "/trace/line?documentId=6f1d3c0a-0000-4000-8000-000000000001&lineNo=1"];

    [PostgresFact]
    public async Task Every_tracking_route_needs_authentication_and_its_own_permission_and_the_two_permissions_are_separate()
    {
        await Prepare();
        foreach (var url in Reads) Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, url)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Put, Base + "/settings", new { expiringSoonDays = 10 }, ifMatch: "\"0\"")).Status);

        var none = await SignIn(await Holder());
        foreach (var url in Reads) { var r = await Send(HttpMethod.Get, url, cookie: none); Assert.Equal(HttpStatusCode.Forbidden, r.Status); Assert.Equal("forbidden", r.Json.GetProperty("error").GetString()); }
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Put, Base + "/settings", new { expiringSoonDays = 10 }, cookie: none, ifMatch: "\"0\"")).Status);

        var viewer = await SignIn(await Holder(PermissionCatalog.Codes.StockTrackingView));
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Base + "/settings", cookie: viewer)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Base + "/balances", cookie: viewer)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Put, Base + "/settings", new { expiringSoonDays = 10 }, cookie: viewer, ifMatch: "\"0\"")).Status);   // view is not configure

        var configurer = await SignIn(await Holder(PermissionCatalog.Codes.StockTrackingConfigure));
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Base + "/settings", cookie: configurer)).Status);   // configure is not view
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Base + "/balances", cookie: configurer)).Status);

        // the company comes from the session only: a company parameter changes nothing
        var admin = await SignIn(Admin);
        var withParam = await Send(HttpMethod.Get, Base + $"/balances?companyId={Guid.NewGuid()}", cookie: viewer);
        Assert.Equal(HttpStatusCode.OK, withParam.Status);
        Assert.Contains("no-store", (await Send(HttpMethod.Get, Base + "/settings", cookie: viewer)).Headers.CacheControl?.ToString() ?? "");
    }

    [PostgresFact]
    public async Task The_settings_read_and_update_use_if_match_and_refuse_bad_values_with_the_contract_codes()
    {
        await Prepare();
        var admin = await Holder(PermissionCatalog.Codes.StockTrackingView, PermissionCatalog.Codes.StockTrackingConfigure);
        var cookie = await SignIn(admin);
        var first = await Send(HttpMethod.Get, Base + "/settings", cookie: cookie);
        Assert.Equal((30, true, 0L), (first.Json.GetProperty("expiringSoonDays").GetInt32(), first.Json.GetProperty("isDefault").GetBoolean(), first.Json.GetProperty("revision").GetInt64()));
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Send(HttpMethod.Put, Base + "/settings", new { expiringSoonDays = 10 }, cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, Base + "/settings", new { expiringSoonDays = 10 }, cookie: cookie, ifMatch: "garbage")).Status);
        var bad = await Send(HttpMethod.Put, Base + "/settings", new { expiringSoonDays = 366 }, cookie: cookie, ifMatch: "\"0\"");
        Assert.Equal(HttpStatusCode.BadRequest, bad.Status);
        Assert.Equal(("expiringSoonDays", "out_of_range"), (bad.Json.GetProperty("fields")[0].GetProperty("field").GetString(), bad.Json.GetProperty("fields")[0].GetProperty("code").GetString()));
        var missing = await Send(HttpMethod.Put, Base + "/settings", new { }, cookie: cookie, ifMatch: "\"0\"");
        Assert.Equal(("expiringSoonDays", "required"), (missing.Json.GetProperty("fields")[0].GetProperty("field").GetString(), missing.Json.GetProperty("fields")[0].GetProperty("code").GetString()));
        var ok = await Send(HttpMethod.Put, Base + "/settings", new { expiringSoonDays = 10 }, cookie: cookie, ifMatch: "\"0\"");
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Equal((10, false, 1L), (ok.Json.GetProperty("expiringSoonDays").GetInt32(), ok.Json.GetProperty("isDefault").GetBoolean(), ok.Json.GetProperty("revision").GetInt64()));
        var stale = await Send(HttpMethod.Put, Base + "/settings", new { expiringSoonDays = 5 }, cookie: cookie, ifMatch: "\"0\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.Status);
        Assert.Equal(1L, stale.Json.GetProperty("currentRevision").GetInt64());
        Assert.Equal("\"1\"", ok.Headers.ETag!.Tag);
        var got = await Send(HttpMethod.Get, Base + "/settings", cookie: cookie);
        Assert.Equal((10, "\"1\""), (got.Json.GetProperty("expiringSoonDays").GetInt32(), got.Headers.ETag!.Tag));
    }

    [PostgresFact]
    public async Task The_balance_read_has_the_contract_shape_filters_and_paging_limits_and_refuses_mistyped_parameters()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotItem, 6, Lt("A", 3, "2026-11-10"), Lt("B", 3, "2027-06-01")), TL_(SerItem, 2, Sr("S-1", "2027-06-01"), Sr("S-2", "2027-06-01")))), Amounts(60m, 20m)));
        var cookie = await SignIn(await Holder(PermissionCatalog.Codes.StockTrackingView));
        var all = await Send(HttpMethod.Get, Base + "/balances", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, all.Status);
        Assert.Equal((4L, 30), (all.Json.GetProperty("total").GetInt64(), all.Json.GetProperty("expiringSoonDays").GetInt32()));
        var a = all.Json.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("lotCode").GetString() == "A");
        Assert.Equal(("lot", "ALOT", "expiring_soon", 3m, "2026-11-10", false), (a.GetProperty("kind").GetString(), a.GetProperty("itemCode").GetString(), a.GetProperty("state").GetString(), a.GetProperty("quantity").GetDecimal(), a.GetProperty("expiresOn").GetString(), a.GetProperty("expiryCorrected").GetBoolean()));
        Assert.Equal(1, a.GetProperty("daysToExpiry").GetInt32());
        var s = all.Json.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("serial").GetString() == "S-1");
        Assert.Equal(("serial", 1m, "valid"), (s.GetProperty("kind").GetString(), s.GetProperty("quantity").GetDecimal(), s.GetProperty("state").GetString()));
        foreach (var name in new[] { "registeredExpiresOn", "warehouseCode", "warehouseId", "manufacturedOn" }) Assert.True(a.TryGetProperty(name, out _), name);
        Assert.Equal(2, (await Send(HttpMethod.Get, Base + "/balances?kind=serial", cookie: cookie)).Json.GetProperty("total").GetInt64());
        Assert.Equal(1, (await Send(HttpMethod.Get, Base + "/balances?state=expiring_soon", cookie: cookie)).Json.GetProperty("total").GetInt64());
        var paged = await Send(HttpMethod.Get, Base + "/balances?take=1&skip=3", cookie: cookie);
        Assert.Equal((4L, 1), (paged.Json.GetProperty("total").GetInt64(), paged.Json.GetProperty("items").GetArrayLength()));
        foreach (var bad in new[] { "take=0", "take=201", "skip=-1", "take=x", "skip=1.5", "kind=box", "state=old", "itemId=nope", "warehouseId=nope", "asOf=09/11/2026" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, Base + "/balances?" + bad, cookie: cookie)).Status);
        var err = await Send(HttpMethod.Get, Base + "/balances?take=201", cookie: cookie);
        Assert.Equal("validation_failed", err.Json.GetProperty("error").GetString());
        Assert.Equal(("take", "out_of_range"), (err.Json.GetProperty("fields")[0].GetProperty("field").GetString(), err.Json.GetProperty("fields")[0].GetProperty("code").GetString()));
    }

    [PostgresFact]
    public async Task The_trace_of_a_lot_and_of_a_serial_reaches_every_document_across_a_transfer_and_its_reversal_and_a_line_reaches_its_lots_and_serials()
    {
        await Prepare();
        var receipt = Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(LotItem, 10, Lt("L1", 10, "2027-06-01")), TL_(SerItem, 2, Sr("S-1", "2027-06-01"), Sr("S-2", "2027-06-01")))), Amounts(100m, 20m)));
        var transfer = Ok(await Post(await Approved(Transfer(W1, W2, "2026-03-05", TL_(LotItem, 4, Lt("L1", 4, null)), TL_(SerItem, 1, Sr("S-1", null))))));
        Ok(await Reverse(transfer));
        var cookie = await SignIn(await Holder(PermissionCatalog.Codes.StockTrackingView));

        var lot = await Send(HttpMethod.Get, Base + $"/trace/lot?itemId={LotItem.Id}&lotCode=L1", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, lot.Status);
        Assert.Equal(("lot", "L1", "ALOT", 5L), (lot.Json.GetProperty("subject").GetProperty("kind").GetString(), lot.Json.GetProperty("subject").GetProperty("lotCode").GetString(), lot.Json.GetProperty("subject").GetProperty("itemCode").GetString(), lot.Json.GetProperty("total").GetInt64()));
        var m = lot.Json.GetProperty("items").EnumerateArray().Select(x => (x.GetProperty("sourceId").GetGuid(), x.GetProperty("direction").GetString()!, x.GetProperty("warehouseCode").GetString()!, x.GetProperty("quantity").GetDecimal(), x.GetProperty("isReversal").GetBoolean(), x.GetProperty("sourceReversed").GetBoolean(), x.GetProperty("sourceKind").GetString())).ToList();
        Assert.Equal([(receipt.DocumentId, "in", "W1", 10m, false, false, "stock_document")], m.Take(1).Select(x => x).ToList());
        var transferRows = m.Skip(1).ToList();
        Assert.All(transferRows, x => Assert.Equal(transfer.DocumentId, x.Item1));
        Assert.All(transferRows, x => Assert.True(x.Item6));                                                        // every movement of a reversed posting says so
        Assert.Equal([("out", "W1", false), ("in", "W2", false)], transferRows.Take(2).Select(x => (x.Item2, x.Item3, x.Item5)).ToList());
        Assert.Equal([("in", "W1", true), ("out", "W2", true)], transferRows.Skip(2).Select(x => (x.Item2, x.Item3, x.Item5)).OrderBy(x => x.Item1, StringComparer.Ordinal).ToList());   // the two reversal entries of one posting line: their order is not defined
        Assert.Equal(1, lot.Json.GetProperty("items")[0].GetProperty("docType").GetInt32());
        Assert.NotNull(lot.Json.GetProperty("items")[0].GetProperty("sourceNumber").GetString());

        var serial = await Send(HttpMethod.Get, Base + $"/trace/serial?itemId={SerItem.Id}&serial=S-1", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, serial.Status);
        Assert.Equal((true, "W1", 5L), (serial.Json.GetProperty("subject").GetProperty("inStock").GetBoolean(), serial.Json.GetProperty("subject").GetProperty("warehouseCode").GetString(), serial.Json.GetProperty("total").GetInt64()));
        Assert.Equal(2, serial.Json.GetProperty("items").EnumerateArray().Count(x => x.GetProperty("isReversal").GetBoolean()));
        var s2 = await Send(HttpMethod.Get, Base + $"/trace/serial?itemId={SerItem.Id}&serial=S-2", cookie: cookie);
        Assert.Equal(1L, s2.Json.GetProperty("total").GetInt64());                                                    // never moved: only its receipt

        var page = await Send(HttpMethod.Get, Base + $"/trace/lot?itemId={LotItem.Id}&lotCode=L1&skip=4&take=1", cookie: cookie);
        Assert.Equal((5L, 1), (page.Json.GetProperty("total").GetInt64(), page.Json.GetProperty("items").GetArrayLength()));

        var line = await Send(HttpMethod.Get, Base + $"/trace/line?documentId={receipt.DocumentId}&lineNo=2", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, line.Status);
        Assert.Equal(("ASER", true, false, 2L), (line.Json.GetProperty("itemCode").GetString(), line.Json.GetProperty("posted").GetBoolean(), line.Json.GetProperty("reversed").GetBoolean(), line.Json.GetProperty("total").GetInt64()));
        Assert.Equal(["S-1", "S-2"], line.Json.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("serial").GetString()!).OrderBy(x => x).ToArray());
        Assert.All(line.Json.GetProperty("items").EnumerateArray(), x => Assert.True(x.GetProperty("registered").GetBoolean()));
        var tl = await Send(HttpMethod.Get, Base + $"/trace/line?documentId={transfer.DocumentId}&lineNo=1", cookie: cookie);
        Assert.Equal((true, true), (tl.Json.GetProperty("posted").GetBoolean(), tl.Json.GetProperty("reversed").GetBoolean()));
        Assert.Equal("L1", tl.Json.GetProperty("items")[0].GetProperty("lotCode").GetString());

        // refusals: unknown subject 404 with its code, missing or mistyped parameters 400, paging limits
        Assert.Equal("lot_not_found", (await Send(HttpMethod.Get, Base + $"/trace/lot?itemId={LotItem.Id}&lotCode=NOPE", cookie: cookie)).Json.GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, Base + $"/trace/serial?itemId={SerItem.Id}&serial=NOPE", cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, Base + $"/trace/line?documentId={receipt.DocumentId}&lineNo=9", cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, Base + $"/trace/line?documentId={Guid.NewGuid()}&lineNo=1", cookie: cookie)).Status);
        foreach (var url in new[] { "/trace/lot", "/trace/lot?itemId=nope&lotCode=L1", $"/trace/lot?itemId={LotItem.Id}", $"/trace/serial?itemId={SerItem.Id}", $"/trace/lot?itemId={LotItem.Id}&lotCode=L1&take=201", $"/trace/lot?itemId={LotItem.Id}&lotCode=L1&skip=-1",
                                   "/trace/line", $"/trace/line?documentId={receipt.DocumentId}", $"/trace/line?documentId={receipt.DocumentId}&lineNo=0", $"/trace/line?documentId={receipt.DocumentId}&lineNo=x", $"/trace/line?documentId={receipt.DocumentId}&lineNo=1&take=0" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, Base + url, cookie: cookie)).Status);
    }

    [PostgresFact]
    public async Task The_stock_document_response_carries_the_tracking_details_of_each_line_and_with_the_gate_off_a_tracked_line_is_still_refused()
    {
        await Prepare(gate: false);
        var admin = await SignIn(Admin);
        var body = new { docType = 1, targetWarehouseId = W1.Id, documentDate = "2026-03-01", lines = new object[] { new { itemId = LotItem.Id, unitId = Pcs.Id, quantity = 3, tracking = new object[] { new { lotCode = "G1", baseQuantity = 3, expiryDate = "2027-01-01" } } } } };
        var off = await Send(HttpMethod.Post, "/api/v1/company/stock-documents", body, cookie: admin);
        Assert.Equal(HttpStatusCode.BadRequest, off.Status);
        Assert.Contains("tracked_item_not_supported_yet", off.Body);                                                       // unchanged refusal code, gate OFF

        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        var on = await Send(HttpMethod.Post, "/api/v1/company/stock-documents", body, cookie: admin);
        Assert.Equal(HttpStatusCode.Created, on.Status);
        var line = on.Json.GetProperty("lines")[0];
        var t = line.GetProperty("tracking")[0];
        Assert.Equal(("G1", 3m, "2027-01-01"), (t.GetProperty("lotCode").GetString(), t.GetProperty("baseQuantity").GetDecimal(), t.GetProperty("expiryDate").GetString()));
        var again = await Send(HttpMethod.Get, "/api/v1/company/stock-documents/" + on.Json.GetProperty("id").GetGuid(), cookie: admin);
        var tg = again.Json.GetProperty("lines")[0].GetProperty("tracking");
        Assert.Equal(1, tg.GetArrayLength());
        Assert.Equal(("G1", 3m, "2027-01-01"), (tg[0].GetProperty("lotCode").GetString(), tg[0].GetProperty("baseQuantity").GetDecimal(), tg[0].GetProperty("expiryDate").GetString()));
        // an untracked line carries an empty array, never a missing field
        var plain = await Send(HttpMethod.Post, "/api/v1/company/stock-documents", new { docType = 1, targetWarehouseId = W1.Id, documentDate = "2026-03-01", lines = new object[] { new { itemId = Fifo.Id, unitId = Pcs.Id, quantity = 1 } } }, cookie: admin);
        Assert.Equal(0, plain.Json.GetProperty("lines")[0].GetProperty("tracking").GetArrayLength());
    }

    [PostgresFact]
    public async Task A_line_edited_to_an_untracked_item_no_longer_traces_the_old_lot_details()
    {
        await Prepare();
        var admin = await SignIn(Admin);
        var made = await Send(HttpMethod.Post, "/api/v1/company/stock-documents", new { docType = 1, targetWarehouseId = W1.Id, documentDate = "2026-03-01", lines = new object[] { new { itemId = LotItem.Id, unitId = Pcs.Id, quantity = 5, tracking = new object[] { new { lotCode = "OLD", baseQuantity = 5, expiryDate = "2027-01-01" } } } } }, cookie: admin);
        Assert.Equal(HttpStatusCode.Created, made.Status);
        var id = made.Json.GetProperty("id").GetGuid();
        var viewer = await SignIn(await Holder(PermissionCatalog.Codes.StockTrackingView));
        Assert.Equal(1L, (await Send(HttpMethod.Get, Base + $"/trace/line?documentId={id}&lineNo=1", cookie: viewer)).Json.GetProperty("total").GetInt64());
        var edit = await Send(HttpMethod.Put, "/api/v1/company/stock-documents/" + id, new { docType = 1, targetWarehouseId = W1.Id, documentDate = "2026-03-01", lines = new object[] { new { itemId = Fifo.Id, unitId = Pcs.Id, quantity = 1 } } }, cookie: admin, ifMatch: Etag(made));
        Assert.Equal(HttpStatusCode.OK, edit.Status);
        Assert.Equal(0, (await Send(HttpMethod.Get, "/api/v1/company/stock-documents/" + id, cookie: admin)).Json.GetProperty("lines")[0].GetProperty("tracking").GetArrayLength());
        var trace = await Send(HttpMethod.Get, Base + $"/trace/line?documentId={id}&lineNo=1", cookie: viewer);
        Assert.Equal((0L, 0, "FIFO1"), (trace.Json.GetProperty("total").GetInt64(), trace.Json.GetProperty("items").GetArrayLength(), trace.Json.GetProperty("itemCode").GetString()));   // the trace agrees with the document read
    }
    /// <summary>PR 636 L-1: the "item is still tracked" predicate of <c>TrackingLineCurrentSet</c> (mutation: dropping it left every other test green). The line keeps its item; only the item stops being tracked.</summary>
    [PostgresFact]
    public async Task Tracking_rows_of_an_item_that_is_no_longer_tracked_are_neither_read_on_the_document_nor_traced()
    {
        await Prepare();
        var admin = await SignIn(Admin);
        var made = await Send(HttpMethod.Post, "/api/v1/company/stock-documents", new { docType = 1, targetWarehouseId = W1.Id, documentDate = "2026-03-01", lines = new object[] { new { itemId = LotItem.Id, unitId = Pcs.Id, quantity = 5, tracking = new object[] { new { lotCode = "STILL", baseQuantity = 5, expiryDate = "2027-01-01" } } } } }, cookie: admin);
        Assert.Equal(HttpStatusCode.Created, made.Status);
        var id = made.Json.GetProperty("id").GetGuid();
        var viewer = await SignIn(await Holder(PermissionCatalog.Codes.StockTrackingView));
        Assert.Equal(1, (await Send(HttpMethod.Get, "/api/v1/company/stock-documents/" + id, cookie: admin)).Json.GetProperty("lines")[0].GetProperty("tracking").GetArrayLength());
        Assert.Equal(1L, (await Send(HttpMethod.Get, Base + $"/trace/line?documentId={id}&lineNo=1", cookie: viewer)).Json.GetProperty("total").GetInt64());
        // the database refuses un-tracking an item that is in use (0054 trigger); the predicate is the read's own second line of defence, so the guard is switched off for this single statement to prove the READ does not depend on it
        await Sql($"ALTER TABLE {CompanySchema.Item.Table} DISABLE TRIGGER {CompanySchema.ItemTracking.TrRow}");
        try
        {
            await Sql($"UPDATE {CompanySchema.Item.Table} SET {CompanySchema.Item.IsLot} = false, {CompanySchema.Item.IsSerial} = false, {CompanySchema.Item.HasExpiry} = false, {CompanySchema.Item.Revision} = {CompanySchema.Item.Revision} + 1 WHERE {CompanySchema.Item.Id} = '{LotItem.Id}'");
        }
        finally { await Sql($"ALTER TABLE {CompanySchema.Item.Table} ENABLE TRIGGER {CompanySchema.ItemTracking.TrRow}"); }
        Assert.Equal(0, (await Send(HttpMethod.Get, "/api/v1/company/stock-documents/" + id, cookie: admin)).Json.GetProperty("lines")[0].GetProperty("tracking").GetArrayLength());
        Assert.Equal(0L, (await Send(HttpMethod.Get, Base + $"/trace/line?documentId={id}&lineNo=1", cookie: viewer)).Json.GetProperty("total").GetInt64());
    }
}
