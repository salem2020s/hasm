using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Reporting;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M6 / P2 (Phase 3.8E): GET /stock-balances/valuation over real HTTP and real costing data: authentication, permission before validation (403 before 400), view AND export together per warehouse, validation,
/// an export equal to the screen, the as-of date, the row limit and the audit record. Disposable cluster only.
/// </summary>
public class StockValuationEndpointTests : StockExportTestBase
{
    private const string Base = "/api/v1/company/stock-balances";
    private const string Cols = "columns=itemCode,warehouseCode,quantity,value";

    private async Task Seed(Action<Microsoft.AspNetCore.Hosting.IWebHostBuilder>? configure = null)
    {
        await StartApi(configure: configure);
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10))), Amounts(100m)));
        Ok(await Post(await Approved(Receipt(W2, "2026-03-10", L(Fifo, Pcs, 4))), Amounts(40m)));
    }

    private Task<long> Exports() => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {ReportAuditEvents.Exported}");

    [PostgresFact]
    public async Task Authentication_permission_and_parameters_are_enforced_in_that_order()
    {
        await Seed();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, $"{Base}/valuation?format=csv")).Status);
        var noCompany = await SignIn(Admin, selectCompany: false);
        Assert.Equal("company_not_selected", (await Send(HttpMethod.Get, $"{Base}/valuation?format=csv", cookie: noCompany)).Error);
        var nothing = await SignIn(await Holder([], [], ScopeKind.Company, null));
        var viewOnly = await SignIn(await Holder(View, [], ScopeKind.Company, null));
        var exportOnly = await SignIn(await Holder([], Export, ScopeKind.Company, null));
        foreach (var c in new[] { nothing, viewOnly, exportOnly, await SignIn(Admin) })                                                  // the Administrator preset holds neither code
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Lw6Http.Get(client, $"{Base}/valuation?format=csv", c)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await Lw6Http.Get(client, $"{Base}/valuation?bogus=1", c)).Status);                   // 403 before 400
        }
        var both = await SignIn(await Holder(View, Export, ScopeKind.Company, null));
        var ok = await Lw6Http.Get(client, $"{Base}/valuation?format=csv", both);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Contains("no-store", ok.CacheControl);
        Assert.Equal("stock-valuation-current.csv", ok.Disposition);
        foreach (var bad in new[] { "format=csv&bogus=1", "format=csv&asOf=garbage", "format=csv&itemId=x", $"format=csv&warehouseId={Guid.Empty}", "format=csv&includeZero=maybe", "format=csv&lang=fr", $"format=csv&search={new string('x', 101)}" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Lw6Http.Get(client, $"{Base}/valuation?{bad}", both)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Lw6Http.Get(client, $"{Base}/valuation", both)).Status);                           // a file route: the screen is GET /stock-balances
        Assert.Equal(HttpStatusCode.BadRequest, (await Lw6Http.Get(client, $"{Base}/valuation?format=ods", both)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Lw6Http.Get(client, $"{Base}/valuation?format=csv&columns=itemCode,secret", both)).Status);
    }

    [PostgresFact]
    public async Task The_export_equals_the_screen_the_total_is_the_sum_of_the_rows_and_every_file_is_audited()
    {
        await Seed();
        var both = await SignIn(await Holder(View, Export, ScopeKind.Company, null));
        var screen = await Send(HttpMethod.Get, Base, cookie: both);
        var before = await Exports();
        var csv = await Lw6Http.Get(client, $"{Base}/valuation?format=csv&{Cols}", both);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        var lines = Lw6Http.CsvRows(csv);
        Assert.Equal(new[] { "Item code", "Warehouse code", "Quantity", "Value" }, lines[0]);
        var rows = screen.Json.GetProperty("balances").EnumerateArray().ToList();
        Assert.Equal(rows.Count + 2, lines.Count);                                                                                      // header + one line per item and warehouse + the total
        foreach (var r in rows)
        {
            var line = lines.Single(l => l[0] == r.GetProperty("itemCode").GetString() && l[1] == r.GetProperty("warehouseCode").GetString());
            Assert.Equal((r.GetProperty("quantity").GetDecimal(), r.GetProperty("value").GetDecimal()), (decimal.Parse(line[2], System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(line[3], System.Globalization.CultureInfo.InvariantCulture)));
        }
        Assert.Equal(140m, screen.Json.GetProperty("totalValue").GetDecimal());
        Assert.Equal(140m, decimal.Parse(lines[^1][3], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(140m, lines.Skip(1).SkipLast(1).Sum(l => decimal.Parse(l[3], System.Globalization.CultureInfo.InvariantCulture)));
        var x = await Lw6Http.Get(client, $"{Base}/valuation?format=xlsx&lang=ar", both);
        Assert.Equal((HttpStatusCode.OK, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"), (x.Status, x.ContentType));
        var pdf = await Lw6Http.Get(client, $"{Base}/valuation?format=pdf&lang=en", both);
        Assert.Equal((HttpStatusCode.OK, "application/pdf"), (pdf.Status, pdf.ContentType));
        Assert.Equal(before + 3, await Exports());
    }

    [PostgresFact]
    public async Task The_export_is_restricted_per_warehouse_to_those_holding_both_permissions_and_a_hidden_warehouse_filter_yields_nothing()
    {
        await Seed();
        var user = await Holder(View, [], ScopeKind.Company, null);
        await AddOfflineRole(user, Export, ScopeKind.Warehouse, W1.Id);                                                                 // export on W1 only
        var cookie = await SignIn(user);
        var csv = Lw6Http.CsvRows(await Lw6Http.Get(client, $"{Base}/valuation?format=csv&{Cols}", cookie));
        Assert.Equal(3, csv.Count);                                                                                                     // header, the W1 row, the total
        Assert.Equal(W1.Data.Code, csv[1][1]);
        Assert.Equal(100m, decimal.Parse(csv[^1][3], System.Globalization.CultureInfo.InvariantCulture));
        var hidden = Lw6Http.CsvRows(await Lw6Http.Get(client, $"{Base}/valuation?format=csv&{Cols}&warehouseId={W2.Id}", cookie));
        Assert.Equal(2, hidden.Count);                                                                                                  // header + total of nothing: the warehouse is not disclosed
        Assert.Equal(0m, decimal.Parse(hidden[^1][3], System.Globalization.CultureInfo.InvariantCulture));
    }

    [PostgresFact]
    public async Task The_as_of_date_selects_the_history_not_the_current_stock()
    {
        await Seed();
        var both = await SignIn(await Holder(View, Export, ScopeKind.Company, null));
        var before = Lw6Http.CsvRows(await Lw6Http.Get(client, $"{Base}/valuation?format=csv&{Cols}&asOf=2026-03-09", both));
        Assert.Equal(2, before.Count);                                                                                                  // nothing was on hand yet
        Assert.Equal(0m, decimal.Parse(before[^1][3], System.Globalization.CultureInfo.InvariantCulture));
        var on = Lw6Http.CsvRows(await Lw6Http.Get(client, $"{Base}/valuation?format=csv&{Cols}&asOf=2026-03-10", both));
        Assert.Equal(4, on.Count);
        Assert.Equal(140m, decimal.Parse(on[^1][3], System.Globalization.CultureInfo.InvariantCulture));
    }

    [PostgresFact]
    public async Task An_export_above_the_row_limit_is_refused_before_any_file_is_produced_and_the_refusal_is_audited()
    {
        await Seed(b => b.UseSetting("Hasm:Reports:MaxExportRows", "2"));                                                              // 2 detail rows + the total = 3 > 2
        var both = await SignIn(await Holder(View, Export, ScopeKind.Company, null));
        var before = await Exports();
        var refused = await Lw6Http.Get(client, $"{Base}/valuation?format=csv", both);
        Assert.Equal(HttpStatusCode.Conflict, refused.Status);
        Assert.Contains("export_too_large", refused.Text);
        Assert.Equal(before, await Exports());
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {ReportAuditEvents.ExportRefused}"));
        Assert.Equal(HttpStatusCode.OK, (await Lw6Http.Get(client, $"{Base}/valuation?format=csv&warehouseId={W1.Id}", both)).Status);   // one row + total = 2: within the limit
    }
}
