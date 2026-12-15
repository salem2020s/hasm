using System.Net;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;
using Microsoft.Extensions.DependencyInjection;
using Bs = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankReconciliationSession;
using Ca = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// N-4 entity lookup over real HTTP and PostgreSQL (the service and endpoint class are mounted by the test host only; Program.cs does not map them yet). Disposable cluster only.
/// The unit tests (EntityLookupTests) prove the authorization rules with a fake store; these facts prove that the SQL applies the same restrictions, ordering, cursor and company isolation.
/// </summary>
public class EntityLookupPostgresTests : Lw14TestBase
{
    private const string L = "/api/v1/company/lookup";

    private new Task Start() => StartLw14Async(s => s.AddHasmEntityLookup(), e => e.MapEntityLookupEndpoints());

    private static JsonElement Json(string body) => JsonDocument.Parse(body).RootElement;
    private static Guid[] Ids(string body) => [.. Json(body).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())];

    [PostgresFact]
    public async Task Party_lookup_searches_pages_in_code_order_and_shows_only_the_server_label()
    {
        await Start();
        var a = await NewCustomerId("ELA1"); var b = await NewCustomerId("ELA2"); var c = await NewCustomerId("ELA3");
        var cookie = await SignIn(await Holder([PermissionCatalog.Codes.PartiesView], ScopeKind.Company, null));
        var first = await Get($"{L}/party?q=ELA&limit=2", cookie);
        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.Equal([a, b], Ids(first.Body));
        var cursor = Json(first.Body).GetProperty("nextCursor").GetString();
        Assert.NotNull(cursor);
        var second = await Get($"{L}/party?q=ELA&limit=2&cursor={Uri.EscapeDataString(cursor!)}", cookie);
        Assert.Equal([c], Ids(second.Body));
        Assert.Equal(JsonValueKind.Null, Json(second.Body).GetProperty("nextCursor").ValueKind);
        Assert.Contains("ELA1", Json(first.Body).GetProperty("items")[0].GetProperty("label").GetString());
        // the search is a literal substring: a wildcard matches nothing
        Assert.Empty(Ids((await Get($"{L}/party?q=%25", cookie)).Body));
        // a cursor of another search text is refused
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{L}/party?q=ELA1&cursor={Uri.EscapeDataString(cursor!)}", cookie)).Status);
    }

    [PostgresFact]
    public async Task A_branch_scoped_holder_sees_only_the_branches_and_branch_documents_of_the_grant()
    {
        await Start();
        var br1 = await NewBranchId("ELB1"); var br2 = await NewBranchId("ELB2"); var customer = await NewCustomerId("ELBC"); var (item, unit) = await NewItemAndUnit("ELBI"); var approver = await NewApprover();
        var d1 = await ApprovedSale(SalesDocumentTypes.SalesInvoice, br1, customer, approver, null, null, (item, unit, 1m));
        var d2 = await ApprovedSale(SalesDocumentTypes.SalesInvoice, br2, customer, approver, null, null, (item, unit, 1m));
        var cookie = await SignIn(await Holder([PermissionCatalog.Codes.BranchesView, PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView], ScopeKind.Branch, br1));
        Assert.Equal([br1], Ids((await Get($"{L}/branch", cookie)).Body));
        Assert.Equal([d1.Id], Ids((await Get($"{L}/document", cookie)).Body));
        // labels: the hidden branch is absent exactly like an unknown id
        var labels = Json((await Get($"{L}/branch/labels?ids={br1}&ids={br2}&ids={Guid.NewGuid()}", cookie)).Body).GetProperty("labels");
        Assert.Equal(1, labels.GetArrayLength());
        Assert.Equal(br1, labels[0].GetProperty("id").GetGuid());
        // a scope on the other branch, or another company, is refused like a missing permission
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{L}/branch?scope=c:{Company.Id:N}/b:{br2:N}", cookie)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{L}/branch?scope=c:{Guid.NewGuid():N}", cookie)).Status);
        Assert.Equal([br1], Ids((await Get($"{L}/branch?scope=c:{Company.Id:N}/b:{br1:N}", cookie)).Body));
    }

    [PostgresFact]
    public async Task Every_refusal_is_the_same_403_and_a_session_never_reads_another_company()
    {
        await Start();
        await NewCustomerId("ELC1");
        // not ConfigView: every test role is created with ConfigView already, so granting it again violates the role_permission key
        var none = await SignIn(await Holder([PermissionCatalog.Codes.WarehousesView], ScopeKind.Company, null));
        var denied = await Get($"{L}/party", none);
        var unknown = await Get($"{L}/nonsense", none);
        var recurring = await Get($"{L}/recurringTemplate", none);
        var badInputDenied = await Get($"{L}/party?q={new string('x', 400)}&limit=999999&cursor=%21", none);
        foreach (var r in new[] { denied, unknown, recurring, badInputDenied }) { Assert.Equal(HttpStatusCode.Forbidden, r.Status); Assert.Equal(denied.Body, r.Body); }
        var holder = await SignIn(await Holder([PermissionCatalog.Codes.PartiesView], ScopeKind.Company, null));
        Assert.Equal(HttpStatusCode.OK, (await Get($"{L}/party", holder)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{L}/party?companyId={Guid.NewGuid()}", holder)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{L}/recurringTemplate", holder)).Status);
    }

    [PostgresFact]
    public async Task Hostile_input_is_refused_cleanly_without_server_errors_or_leaks()
    {
        await Start();
        await NewCustomerId("ELH1");
        var cookie = await SignIn(await Holder([PermissionCatalog.Codes.PartiesView], ScopeKind.Company, null));
        // a short printable text is a legitimate literal search (parameterized, wildcards escaped): the injection text is a normal 200 that matches nothing and never widens the result
        var inj = await Get($"{L}/party?q={Uri.EscapeDataString("' OR 1=1 --")}", cookie);
        Assert.Equal(HttpStatusCode.OK, inj.Status);
        Assert.Empty(Ids(inj.Body));
        Assert.DoesNotContain("Exception", inj.Body); Assert.DoesNotContain("   at ", inj.Body); Assert.DoesNotContain("Npgsql", inj.Body); Assert.DoesNotContain("ELH1", inj.Body);
        foreach (var extra in new[] { "q=" + new string('a', 5000), "limit=-5", "limit=99999999999999999999", "cursor=" + new string('A', 5000), "lang=zz", "scope=%00", "q=a%0Ab", "x=1" })
        {
            var r = await Get($"{L}/party?{extra}", cookie);
            Assert.True((int)r.Status is 400 or 403 or 414, $"{extra[..Math.Min(30, extra.Length)]}: {r.Status}");
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("   at ", r.Body); Assert.DoesNotContain("Npgsql", r.Body);
        }
        Assert.Equal(HttpStatusCode.OK, (await Get($"{L}/party?limit=100000", cookie)).Status);   // clamped, never "all"
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{L}/party/labels?ids=" + string.Join("&ids=", Enumerable.Range(0, 101).Select(_ => Guid.NewGuid())), cookie)).Status);
    }

    // ---- N-4 review M-2: restrictions of the SQL itself (the unit tests use a fake store)

    private async Task<Guid> NewGl(string code) =>
        Ok(await new ChartOfAccountsService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), new AccountUsageGuard(), new FinancialHistoryGuard(), Clock)
            .CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, "asset", null, false, null, null))).Id;

    /// <summary>A cash (kind 1) or bank (kind 2) account row with dummy cipher and tail (the number is never read by the lookup).</summary>
    private async Task<Guid> NewCash(short kind, string code, Guid branch)
    {
        var id = Guid.NewGuid(); var gl = await NewGl("11" + code);
        await Sql($"INSERT INTO {Ca.Table} ({Ca.Id}, {Ca.Kind}, {Ca.Code}, {Ca.NameEn}, {Ca.BranchId}, {Ca.AccountId}, {Ca.Currency}, {Ca.BankName}, {Ca.BankBranchName}, {Ca.NumberCipher}, {Ca.NumberKeyId}, {Ca.NumberTail}, {Ca.IsActive}, {Ca.Revision}, {Ca.CreatedBy}, {Ca.CreatedAtUtc}, {Ca.UpdatedAtUtc}) " +
            $"VALUES ('{id}', {kind}, '{code}', 'Name {code}', '{branch}', '{gl}', 'JOD', {(kind == 2 ? "'SECRETBANK'" : "NULL")}, {(kind == 2 ? "'BB'" : "NULL")}, {(kind == 2 ? "'\\x00ff'::bytea" : "NULL")}, {(kind == 2 ? "'k1'" : "NULL")}, {(kind == 2 ? "'7519'" : "NULL")}, true, 1, '{Guid.NewGuid()}', now(), now())");
        return id;
    }

    [PostgresFact]
    public async Task Warehouse_lookup_applies_the_warehouse_grant_and_the_branch_scope_in_the_query()
    {
        await Start();
        var br1 = await NewBranchId("ELW1"); var br2 = await NewBranchId("ELW2");
        var w1 = await NewWarehouseId("ELWH1", br1); var w2 = await NewWarehouseId("ELWH2", br2);
        var scoped = await SignIn(await Holder([PermissionCatalog.Codes.WarehousesView], ScopeKind.Warehouse, w1));
        Assert.Equal([w1], Ids((await Get($"{L}/warehouse", scoped)).Body));
        var wide = await SignIn(await Holder([PermissionCatalog.Codes.WarehousesView], ScopeKind.Company, null));
        Assert.Equal(new[] { w1, w2 }.Order(), Ids((await Get($"{L}/warehouse", wide)).Body).Order());
        Assert.Equal([w2], Ids((await Get($"{L}/warehouse?scope=c:{Company.Id:N}/b:{br2:N}", wide)).Body));   // the branch scope narrows by the warehouse's branch
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{L}/warehouse?scope=c:{Company.Id:N}/b:{Guid.NewGuid():N}", wide)).Status);
    }

    [PostgresFact]
    public async Task Bank_accounts_exclude_cashboxes_follow_the_branch_grant_and_widen_through_nothing_else()
    {
        await Start();
        var br1 = await NewBranchId("ELK1"); var br2 = await NewBranchId("ELK2");
        var bank1 = await NewCash(2, "ELBK1", br1); var bank2 = await NewCash(2, "ELBK2", br2); var box1 = await NewCash(1, "ELBX1", br1);
        var per = await SignIn(await Holder([PermissionCatalog.Codes.CashAccountsView], ScopeKind.Branch, br1));
        var r = await Get($"{L}/bankAccount", per);
        Assert.Equal([bank1], Ids(r.Body));
        Assert.DoesNotContain("SECRETBANK", r.Body); Assert.DoesNotContain("7519", r.Body);
        var wide = await SignIn(await Holder([PermissionCatalog.Codes.CashAccountsView], ScopeKind.Company, null));
        var all = Ids((await Get($"{L}/bankAccount", wide)).Body);
        Assert.Equal(new[] { bank1, bank2 }.Order(), all.Order()); Assert.DoesNotContain(box1, all);
        Assert.Empty(Json((await Get($"{L}/bankAccount/labels?ids={box1}", wide)).Body).GetProperty("labels").EnumerateArray());
        // the company-wide reconciliation view alone is NOT a path to bank account names (M-1)
        var recon = await SignIn(await Holder([PermissionCatalog.Codes.ReconciliationView], ScopeKind.Company, null));
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{L}/bankAccount", recon)).Status);
    }

    [PostgresFact]
    public async Task Bank_sessions_are_listed_only_for_accounts_the_caller_may_view_and_need_the_reconciliation_view()
    {
        await Start();
        var br1 = await NewBranchId("ELS1"); var br2 = await NewBranchId("ELS2");
        var bank1 = await NewCash(2, "ELSB1", br1); var bank2 = await NewCash(2, "ELSB2", br2);
        var s1 = Guid.NewGuid(); var s2 = Guid.NewGuid();
        foreach (var (s, acct) in new[] { (s1, bank1), (s2, bank2) })
            await Sql($"INSERT INTO {Bs.Table} ({Bs.Id}, {Bs.BankAccountId}, {Bs.Status}, {Bs.OpenedBy}, {Bs.OpenedAtUtc}, {Bs.Revision}) VALUES ('{s}', '{acct}', 1, '{Guid.NewGuid()}', now(), 1)");
        var user = await Holder([PermissionCatalog.Codes.ReconciliationView], ScopeKind.Company, null);
        await GrantAsync(user, [PermissionCatalog.Codes.CashAccountsView], ScopeKind.Branch, br1, "l14cashview");
        var cookie = await SignIn(user);
        var list = await Get($"{L}/bankSession", cookie);
        Assert.Equal([s1], Ids(list.Body));
        Assert.Contains("ELSB1", list.Body);
        Assert.Equal([s1], Json((await Get($"{L}/bankSession/labels?ids={s1}&ids={s2}", cookie)).Body).GetProperty("labels").EnumerateArray().Select(l => l.GetProperty("id").GetGuid()));
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{L}/bankSession", await SignIn(await Holder([PermissionCatalog.Codes.ReconciliationView], ScopeKind.Company, null)))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{L}/bankSession", await SignIn(await Holder([PermissionCatalog.Codes.CashAccountsView], ScopeKind.Company, null)))).Status);
    }

    [PostgresFact]
    public async Task A_descending_document_cursor_chain_with_tied_dates_visits_every_document_once_in_the_unpaged_order()
    {
        await Start();
        var branch = await NewBranchId("ELD1"); var customer = await NewCustomerId("ELDC"); var (item, unit) = await NewItemAndUnit("ELDI"); var approver = await NewApprover();
        var day = new DateOnly(2026, 3, 1);
        var docs = new List<Guid>();
        for (var i = 0; i < 3; i++) docs.Add((await ApprovedSale(SalesDocumentTypes.SalesInvoice, branch, customer, approver, day, null, (item, unit, 1m))).Id);
        var cookie = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView], ScopeKind.Company, null));
        var unpaged = Ids((await Get($"{L}/document?limit=50", cookie)).Body);
        Assert.Equal(docs.Order(), unpaged.Order());
        var chain = new List<Guid>(); string? cursor = null; var pages = 0;
        do
        {
            var r = await Get($"{L}/document?limit=1" + (cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}"), cookie);
            chain.AddRange(Ids(r.Body)); var n = Json(r.Body).GetProperty("nextCursor"); cursor = n.ValueKind == JsonValueKind.Null ? null : n.GetString(); pages++;
        } while (cursor is not null && pages < 10);
        Assert.Equal(3, pages); Assert.Equal(unpaged, chain);
        // L-2: the label is the official number and the date, never the internal document type token
        var label = Json((await Get($"{L}/document?limit=1", cookie)).Body).GetProperty("items")[0].GetProperty("label").GetString();
        Assert.Contains("2026-03-01", label); Assert.DoesNotContain("invoice", label, StringComparison.OrdinalIgnoreCase);
    }

    [PostgresFact]
    public async Task Purchase_documents_need_the_purchasing_view_of_their_branch_in_the_query()
    {
        await Start();
        var branch = await NewBranchId("ELP1"); var customer = await NewCustomerId("ELPC"); var supplier = await NewSupplier("ELPS"); var (item, unit) = await NewItemAndUnit("ELPI"); var approver = await NewApprover();
        var sale = await ApprovedSale(SalesDocumentTypes.SalesInvoice, branch, customer, approver, null, null, (item, unit, 1m));
        var purchase = await ApprovedPurchase(PurchaseDocumentTypes.SupplierInvoice, branch, supplier, approver, null, null, (item, unit, 1m, 5m));
        var noPurchasing = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView], ScopeKind.Company, null));
        Assert.Equal([sale.Id], Ids((await Get($"{L}/document?limit=50", noPurchasing)).Body));
        var both = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.PurchasingView], ScopeKind.Company, null));
        Assert.Equal(new[] { sale.Id, purchase.Id }.Order(), Ids((await Get($"{L}/document?limit=50", both)).Body).Order());
        Assert.Equal([sale.Id], Json((await Get($"{L}/document/labels?ids={sale.Id}&ids={purchase.Id}", noPurchasing)).Body).GetProperty("labels").EnumerateArray().Select(l => l.GetProperty("id").GetGuid()));
    }

    [PostgresFact]
    public async Task Sales_documents_need_the_sales_view_in_the_query()
    {
        await Start();
        var branch = await NewBranchId("ELS1"); var customer = await NewCustomerId("ELSC"); var supplier = await NewSupplier("ELSS"); var (item, unit) = await NewItemAndUnit("ELSI"); var approver = await NewApprover();
        var sale = await ApprovedSale(SalesDocumentTypes.SalesInvoice, branch, customer, approver, null, null, (item, unit, 1m));
        var purchase = await ApprovedPurchase(PurchaseDocumentTypes.SupplierInvoice, branch, supplier, approver, null, null, (item, unit, 1m, 5m));
        var noSales = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.PurchasingView], ScopeKind.Company, null));
        var withSales = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView], ScopeKind.Company, null));
        Assert.Contains(sale.Id, Ids((await Get($"{L}/document?limit=50", withSales)).Body));   // positive control: the sale is visible with sales.view
        Assert.Equal([purchase.Id], Ids((await Get($"{L}/document?limit=50", noSales)).Body));
        Assert.Equal([purchase.Id], Json((await Get($"{L}/document/labels?ids={sale.Id}&ids={purchase.Id}", noSales)).Body).GetProperty("labels").EnumerateArray().Select(l => l.GetProperty("id").GetGuid()));
    }

    [PostgresFact]
    public async Task Every_remaining_kind_runs_its_query_item_item_group_account_cost_center_and_fiscal_year()
    {
        await Start();
        var (item, _) = await NewItemAndUnit("ELX1");
        var cookie = await SignIn(await Holder([PermissionCatalog.Codes.ItemsView, PermissionCatalog.Codes.ItemGroupsView, PermissionCatalog.Codes.AccountsView, PermissionCatalog.Codes.CostCentersView, PermissionCatalog.Codes.FiscalYearsView], ScopeKind.Company, null));
        Assert.Contains(item, Ids((await Get($"{L}/item?q=ELX1", cookie)).Body));
        Assert.NotEmpty(Ids((await Get($"{L}/itemGroup?q=G-ELX1", cookie)).Body));
        Assert.NotEmpty(Ids((await Get($"{L}/fiscalYear", cookie)).Body));
        Assert.Contains("FY2026", (await Get($"{L}/fiscalYear?q=fy2026", cookie)).Body);   // case-insensitive literal search
        foreach (var kind in new[] { "account", "costCenter" }) Assert.Equal(HttpStatusCode.OK, (await Get($"{L}/{kind}", cookie)).Status);   // may be empty in this fixture; the statement must run
        Assert.Equal(HttpStatusCode.OK, (await Get($"{L}/item/labels?ids={item}", cookie)).Status);
        var denied = await SignIn(await Holder([PermissionCatalog.Codes.PartiesView], ScopeKind.Company, null));
        foreach (var kind in new[] { "item", "itemGroup", "account", "costCenter", "fiscalYear" }) Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{L}/{kind}", denied)).Status);
    }
}
