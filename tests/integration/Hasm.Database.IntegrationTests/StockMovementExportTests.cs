using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Identity;
using Npgsql;
using Hasm.Infrastructure.SystemDatabase;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// The export permission is in the catalog and in NO preset role, and the existing RBAC rule "cannot grant what you do not possess" (AccessService, cannot_grant_permission) means nobody can obtain such a code through the
/// ordinary role flow today (the same fail-closed state as the cash voucher codes, D-254). These tests therefore add the code to a role OFFLINE, directly in the system database (as the cash tests do); see D-339 and the PR.
/// </summary>
public abstract class StockExportTestBase : StockBalanceTestBase
{
    /// <summary>A member whose role holds <paramref name="ordinary"/> through the real role flow and, additionally, <paramref name="offline"/> codes inserted directly into the role (the export code), at one scope.</summary>
    protected async Task<UserRecord> Holder(string[] ordinary, string[] offline, ScopeKind scope, Guid? scopeId)
    {
        var (user, roleId) = await Member(ordinary.Length == 0 ? [PermissionCatalog.Codes.ConfigView] : ordinary, scope, scopeId);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in offline)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", roleId); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        return user;
    }

    /// <summary>Gives an existing member one more role at one scope: an ordinary role (the real flow) whose offline codes are inserted directly.</summary>
    protected async Task AddOfflineRole(UserRecord user, string[] offline, ScopeKind scope, Guid? scopeId)
    {
        var role = (await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"offrole{Interlocked.Increment(ref offlineRoles)}", [PermissionCatalog.Codes.ConfigView])).Value!;
        Assert.True((await Rbac.AssignRoleAsync(Admin.Id, Company.Id, user.Id, role.Id, scope, scopeId)).IsOk);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in offline)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
    }

    private int offlineRoles;
    protected static string[] View => [PermissionCatalog.Codes.StockBalanceView];
    protected static string[] Export => [PermissionCatalog.Codes.StockBalanceExport];
}

/// <summary>
/// Phase 3.8E export permission (owner decision 2026-12-02 section 4, D-339) against real PostgreSQL, no migration: the export of the inventory movement report needs the view permission AND the separate export permission per
/// warehouse, applied inside the same query as the report; it is audited by the shared export service. Disposable cluster only.
/// </summary>
public class StockMovementExportTests : StockExportTestBase
{
    private static StockMovementFilter M(string from = "2026-03-01", string to = "2026-03-31", Guid? wh = null) =>
        new(DateOnly.Parse(from), DateOnly.Parse(to), null, null, wh, null, false, [], 0, 50);

    private async Task SeedTwoWarehouses()
    {
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10))), Amounts(100m)));
        Ok(await Post(await Approved(Receipt(W2, "2026-03-10", L(Fifo, Pcs, 4))), Amounts(40m)));
    }

    private static async Task<List<ReportRow>> Rows(ReportDocument d)
    {
        var rows = new List<ReportRow>();
        await foreach (var r in d.Rows(CancellationToken.None)) rows.Add(r);
        return rows;
    }

    [PostgresFact]
    public async Task Export_needs_view_and_export_together_the_administrator_preset_has_view_only_and_is_refused()
    {
        await SeedTwoWarehouses();
        var viewOnly = await Holder(View, [], ScopeKind.Company, null);
        var exportOnly = await Holder([], Export, ScopeKind.Company, null);
        var both = await Holder(View, Export, ScopeKind.Company, null);
        Fails(await BalMgmt.MovementExportAsync(Admin.Id, Company.Id, M()), ConfigStatus.Forbidden, "forbidden");        // the preset holds the view code and NOT the export code
        Fails(await BalMgmt.MovementExportAsync(viewOnly.Id, Company.Id, M()), ConfigStatus.Forbidden, "forbidden");
        Fails(await BalMgmt.MovementExportAsync(exportOnly.Id, Company.Id, M()), ConfigStatus.Forbidden, "forbidden");
        await using var doc = Ok(await BalMgmt.MovementExportAsync(both.Id, Company.Id, M()));
        // the view stays available to those who hold only the view permission (the export permission changes nothing on screen)
        Assert.Equal(2L, Ok(await BalMgmt.MovementAsync(viewOnly.Id, Company.Id, M())).Total);
        Assert.Equal(2L + 1 + 1, doc.RowCount);                                                                                  // two rows, one group subtotal, the grand total
        Invalid(await BalMgmt.MovementExportAsync(both.Id, Company.Id, M("2026-03-31", "2026-03-01")), "to", "invalid_range");
    }

    [PostgresFact]
    public async Task Export_is_restricted_per_warehouse_to_those_where_the_caller_holds_both_permissions_and_equals_the_screen()
    {
        await SeedTwoWarehouses();
        // view on every warehouse, export on W1 only: the export holds W1 alone, the screen still shows both
        var user = await Holder(View, [], ScopeKind.Company, null);
        await AddOfflineRole(user, Export, ScopeKind.Warehouse, W1.Id);
        await using var doc = Ok(await BalMgmt.MovementExportAsync(user.Id, Company.Id, M()));
        var rows = await Rows(doc);
        var detail = rows.Where(r => r.Kind == ReportRowKind.Detail).ToList();
        var whCol = doc.Columns.ToList().FindIndex(c => c.Key == "warehouseCode");
        var closing = doc.Columns.ToList().FindIndex(c => c.Key == "closingValue");
        Assert.Equal([W1.Data.Code], detail.Select(r => (string)r.Cells[whCol]!));                                                  // W2 contributes to no row
        Assert.Equal(100m, rows.Single(r => r.Kind == ReportRowKind.Total).Cells[closing]);                                    // nor to the subtotal or the total
        Assert.Equal(100m, rows.Single(r => r.Kind == ReportRowKind.Subtotal).Cells[closing]);
        Assert.Equal(2L, Ok(await BalMgmt.MovementAsync(user.Id, Company.Id, M())).Total);
        // asking for the warehouse that is not exportable reveals nothing
        await using var asked = Ok(await BalMgmt.MovementExportAsync(user.Id, Company.Id, M(wh: W2.Id)));
        Assert.Equal([ReportRowKind.Total], (await Rows(asked)).Select(r => r.Kind));
        // view on W1 and export on W2: no warehouse holds both, so there is nothing to export
        var split = await Holder(View, [], ScopeKind.Warehouse, W1.Id);
        await AddOfflineRole(split, Export, ScopeKind.Warehouse, W2.Id);
        Fails(await BalMgmt.MovementExportAsync(split.Id, Company.Id, M()), ConfigStatus.Forbidden, "forbidden");
        // the export document equals the screen for a full-rights member: same rows, same subtotals, same grand total
        var full = await Holder(View, Export, ScopeKind.Company, null);
        var page = Ok(await BalMgmt.MovementAsync(full.Id, Company.Id, M()));
        await using var fullDoc = Ok(await BalMgmt.MovementExportAsync(full.Id, Company.Id, M()));
        var fullRows = await Rows(fullDoc);
        Assert.Equal(StockMovementDocument.RowCountOf(page), fullDoc.RowCount);
        Assert.Equal(page.Totals.ClosingValue, fullRows.Last().Cells[closing]);
        Assert.Equal(page.Rows.Sum(r => r.Amounts.ClosingValue), fullRows.Where(r => r.Kind == ReportRowKind.Detail).Sum(r => (decimal)r.Cells[closing]!));
    }

    [PostgresFact]
    public async Task A_row_limit_refuses_the_export_before_a_file_is_produced_and_a_report_run_changes_no_stored_cost()
    {
        await SeedTwoWarehouses();
        var full = await Holder(View, Export, ScopeKind.Company, null);
        var before = await Counts();
        await using var real = Ok(await BalMgmt.MovementExportAsync(full.Id, Company.Id, M()));
        Assert.Equal(2L + 1 + 1, real.RowCount);                                                                                 // the TRUE count (rows + group subtotal + total) is known before any row is read
        // a spy over the row stream proves WHEN rows are read
        var rowsRead = 0;
        async IAsyncEnumerable<ReportRow> Spy([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            await foreach (var r in real.Rows(ct)) { rowsRead++; yield return r; }
        }
        var spied = new ReportDocument { ReportId = real.ReportId, TitleAr = real.TitleAr, TitleEn = real.TitleEn, Columns = real.Columns, RowCount = real.RowCount, Rows = Spy, FiltersSummary = real.FiltersSummary };
        var exporter = new ReportExportService(new Hasm.Infrastructure.CompanyDatabase.CompanyAuditedTransactions(Resolver, Audit, Clock), new ReportOptions { MaxExportRows = 3 }, [new CsvReportRenderer()]);
        var refused = await exporter.ExportAsync(new ReportExportRequest(Company.Id, full.Id, spied, "csv", null, "m"));
        Assert.Equal((ConfigStatus.Conflict, "export_too_large"), (refused.Status, refused.Code));
        Assert.Equal(0, rowsRead);                                                                                               // refused from the count: not one row was read
        // within the limit the rows are streamed once and the file holds exactly RowCount lines plus the header
        var ok = new ReportExportService(new Hasm.Infrastructure.CompanyDatabase.CompanyAuditedTransactions(Resolver, Audit, Clock), new ReportOptions(), [new CsvReportRenderer()]);
        await using var file = Ok(await ok.ExportAsync(new ReportExportRequest(Company.Id, full.Id, spied, "csv", null, "m")));
        Assert.Equal(real.RowCount, rowsRead);
        using var reader = new StreamReader(file.Content);
        Assert.Equal(real.RowCount + 1, (await reader.ReadToEndAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(before, await Counts());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }
}

public class StockMovementExportApiTests : StockExportTestBase
{
    private const string Url = "/api/v1/company/stock-balances/movement?from=2026-03-01&to=2026-03-31";

    [PostgresFact]
    public async Task The_export_endpoint_enforces_view_and_export_on_the_server_and_restricts_the_file_to_the_permitted_warehouses_and_audits_it()
    {
        await StartApi();
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10))), Amounts(100m)));
        Ok(await Post(await Approved(Receipt(W2, "2026-03-10", L(Fifo, Pcs, 4))), Amounts(40m)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Url + "&format=csv")).Status);

        // the preset administrator holds the view code but not the export code: the screen works, the export is refused (403)
        var admin = await SignIn(Admin);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Url, cookie: admin)).Status);
        foreach (var f in new[] { "csv", "xlsx", "pdf" }) Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Url + "&format=" + f, cookie: admin)).Status);

        var viewOnly = await Holder(View, [], ScopeKind.Company, null);
        var exportOnly = await Holder([], Export, ScopeKind.Company, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Url + "&format=csv", cookie: await SignIn(viewOnly))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Url + "&format=csv", cookie: await SignIn(exportOnly))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Url, cookie: await SignIn(exportOnly))).Status);      // the export code never opens the screen

        var events = await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {ReportAuditEvents.Exported}");
        var both = await Holder(View, Export, ScopeKind.Company, null);
        var bothCookie = await SignIn(both);
        var csv = await Send(HttpMethod.Get, Url + "&format=csv", cookie: bothCookie);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.Contains(W1.Data.Code, csv.Body); Assert.Contains(W2.Data.Code, csv.Body);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Url + "&format=xlsx&lang=ar", cookie: bothCookie)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Url + "&format=pdf", cookie: bothCookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, Url + "&format=docx", cookie: bothCookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, "/api/v1/company/stock-balances/movement?from=2026-03-31&to=2026-03-01&format=csv", cookie: bothCookie)).Status);
        Assert.Equal(events + 3, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {ReportAuditEvents.Exported}"));   // every successful export is audited by the shared service

        // export on one warehouse only: the file holds that warehouse alone (the view of the same user is unchanged)
        var w1Only = await Holder(View, Export, ScopeKind.Warehouse, W1.Id);
        var mine = await Send(HttpMethod.Get, Url + "&format=csv", cookie: await SignIn(w1Only));
        Assert.Equal(HttpStatusCode.OK, mine.Status);
        Assert.Contains(W1.Data.Code, mine.Body); Assert.DoesNotContain(W2.Data.Code, mine.Body);
    }

    [PostgresFact]
    public async Task Until_a_reviewed_grant_path_exists_the_ordinary_role_flow_cannot_hand_out_the_export_code_because_nobody_holds_it_and_an_offline_grant_works()
    {
        await StartApi();
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10))), Amounts(100m)));
        var admin = await SignIn(Admin);
        // the existing rule "cannot grant what you do not possess" applies to the new code exactly as to every other code that no preset holds: this is the fail-closed state (D-339 documents the open question)
        var refused = await Send(HttpMethod.Post, "/api/v1/access/roles", new { name = "Stock exporter", permissions = new[] { PermissionCatalog.Codes.StockBalanceView, PermissionCatalog.Codes.StockBalanceExport } }, admin);
        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Equal("cannot_grant_permission", refused.Error);
        // the ordinary view-only role is still creatable and assignable, and gives no export
        var viewRole = await Send(HttpMethod.Post, "/api/v1/access/roles", new { name = "Stock viewer", permissions = new[] { PermissionCatalog.Codes.StockBalanceView } }, admin);
        Assert.Equal(HttpStatusCode.Created, viewRole.Status);
        var user = await NewUser("expassign1");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        Assert.Equal(HttpStatusCode.Created, (await Send(HttpMethod.Post, "/api/v1/access/assignments", new { userId = user.Id, roleId = viewRole.Json.GetProperty("id").GetGuid(), scope = "warehouse", scopeId = W1.Id }, admin)).Status);
        var cookie = await SignIn(user);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Url + "&format=csv", cookie: cookie)).Status);
        // an offline grant (database level, as the dedicated presets of D-254 are given) makes the same member able to export
        await AddOfflineRole(user, Export, ScopeKind.Warehouse, W1.Id);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Url + "&format=csv", cookie: cookie)).Status);
    }
}
