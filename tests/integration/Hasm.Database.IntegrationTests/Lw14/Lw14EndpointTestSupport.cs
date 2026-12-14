using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.SystemDatabase;
using Hasm.Infrastructure.Taxes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M14 test support (no tests here). Program.cs is not wired by this package: the endpoints under test are mounted on top of the REAL pipeline (real sessions, CSRF, MFA and authorization middleware) by a startup filter that
/// appends routing and the endpoints after the application's own pipeline, so the HTTP tests exercise the same session and permission paths as production. The sales and purchase families are registered only in this test composition.
/// </summary>
public abstract class Lw14TestBase : CommercialTestBase
{
    protected CommercialDocumentService FDocs = null!;
    protected SalesDocumentService SalesSvc = null!;
    protected PurchaseDocumentService PurchSvc = null!;
    protected Guid VatTaxId;
    private int seq, holders, supplierNo;

    private sealed class MountFilter(Action<IEndpointRouteBuilder> map) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseEndpoints(e => map(e));
        };
    }

    /// <summary>Starts the real host with the given DI additions and the endpoint mapping, then composes the company fixtures and both document families.</summary>
    protected async Task StartLw14Async(Action<IServiceCollection> services, Action<IEndpointRouteBuilder> map)
    {
        await StartApi(configure: b => b.ConfigureServices(s => { services(s); s.AddSingleton<IStartupFilter>(new MountFilter(map)); }));
        await ComposeAsync();
        await ComposeFamiliesAsync();
    }

    protected async Task ComposeFamiliesAsync()
    {
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var registry = new CommercialDocumentTypeRegistry([.. SalesDocumentTypes.All, .. PurchaseDocumentTypes.All], null, null, [.. SalesComposition.SkeletonRoles, .. PurchaseDocumentTypes.All.Select(t => (t, PhysicalRole.None))]);
        FDocs = new CommercialDocumentService(Resolver, tx, Clock, registry, Pricing, Tax);
        SalesSvc = new SalesDocumentService(Resolver, tx, Clock, registry);
        PurchSvc = new PurchaseDocumentService(Resolver, tx, Clock, registry, Pricing);
        var vat = Ok(await Tax.CreateTaxAsync(Admin.Id, Company.Id, new TaxInput("VAT16", "ضريبة", "VAT")));
        Ok(await Tax.AddRateAsync(Admin.Id, Company.Id, vat.Id, new TaxRateInput(new DateOnly(2000, 1, 1), TaxTreatment.Standard, 16m)));
        VatTaxId = vat.Id;
        foreach (var t in new[] { SalesDocumentTypes.SalesInvoice, SalesDocumentTypes.SalesReturn })
            Ok(await Tax.CreateRuleAsync(Admin.Id, Company.Id, new TaxRuleInput(t, CommercialDefaults.TaxOperation, null, null, vat.Id, 10, [], new DateOnly(2000, 1, 1), null)));
    }

    protected async Task<Guid> NewWarehouseId(string code, Guid branch)
    {
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var w = new CompanyWarehouseService(Resolver, tx, new WarehouseLimitPolicy(50), Clock);
        return Ok(await w.CreateAsync(Admin.Id, Company.Id, new WarehouseInput(code, branch, "مستودع", "Warehouse " + code, null, null, null, null, null, null, null, null))).Id;
    }

    protected async Task<Guid> NewSupplier(string code)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{id}', '{code}', 'supplier', true, 1, 1, '{Admin.Id}', now(), now())");
        Ok(await Roles.CreateRoleAsync(Admin.Id, Company.Id, new PartyRoleInput(id, PartyRoleKind.Supplier, PartyPaymentMode.Cash, null, null, null, null)));
        return id;
    }

    /// <summary>An APPROVED sales document (priced from the general list at 10 per unit, 16 percent VAT for invoices and returns).</summary>
    protected async Task<CommercialDocumentView> ApprovedSale(string type, Guid branch, Guid customer, Guid approver, DateOnly? date = null, Guid? warehouse = null, params (Guid Item, Guid Unit, decimal Qty)[] lines) =>
        await ApproveDraft(await DraftSale(type, branch, customer, date, warehouse, null, lines), approver);

    /// <summary>A DRAFT sales document; with a representative the sales header is saved first (it is frozen once the document leaves draft).</summary>
    protected async Task<CommercialDocumentView> DraftSale(string type, Guid branch, Guid customer, DateOnly? date, Guid? warehouse, Guid? representative, params (Guid Item, Guid Unit, decimal Qty)[] lines)
    {
        var input = new CommercialDocumentInput(type, branch, customer, "jod", date ?? Day, 1, null, $"l14-s-{Interlocked.Increment(ref seq):00000}", [.. lines.Select(l => new CommercialLineInput(l.Item, l.Unit, l.Qty, warehouse))]);
        var d = Ok(await FDocs.CreateAsync(Admin.Id, Company.Id, input));
        if (representative is { } rep) Ok(await SalesSvc.SaveHeaderAsync(Admin.Id, Company.Id, d.Id, 0, new SalesHeaderInput(null, null, rep)));
        return (await FDocs.GetAsync(Company.Id, d.Id))!;
    }

    protected async Task<CommercialDocumentView> SubmitDraft(CommercialDocumentView draft) => Ok(await FDocs.SubmitAsync(Admin.Id, Company.Id, draft.Id, draft.Revision));

    protected async Task<CommercialDocumentView> ApproveDraft(CommercialDocumentView draft, Guid approver)
    {
        var s = await SubmitDraft(draft);
        return Ok(await FDocs.ApproveAsync(approver, Company.Id, s.Id, s.Revision));
    }

    /// <summary>An APPROVED purchase document with entered prices (untaxed in this composition).</summary>
    protected async Task<CommercialDocumentView> ApprovedPurchase(string type, Guid branch, Guid supplier, Guid approver, DateOnly? date = null, Guid? warehouse = null, params (Guid Item, Guid Unit, decimal Qty, decimal Price)[] lines)
    {
        var n = Interlocked.Increment(ref seq);
        var input = new CommercialDocumentInput(type, branch, supplier, "jod", date ?? Day, 1, null, $"l14-p-{n:00000}", [.. lines.Select(l => new CommercialLineInput(l.Item, l.Unit, l.Qty, warehouse))]);
        var d = Ok(await FDocs.CreateAsync(Admin.Id, Company.Id, input));
        Ok(await PurchSvc.SaveHeaderAsync(Admin.Id, Company.Id, d.Id, 0, new PurchaseHeaderInput($"SUP-{n:00000}", date ?? Day, "ref")));
        var cur = (await FDocs.GetAsync(Company.Id, d.Id))!;
        Ok(await PurchSvc.SetPricesAsync(Admin.Id, Company.Id, d.Id, 1, new PurchasePricesInput([.. lines.Select((l, i) => new PurchaseLinePriceInput(i + 1, l.Price, 0m, null, "EVID-" + (i + 1)))])));
        cur = (await FDocs.GetAsync(Company.Id, d.Id))!;
        var s = Ok(await FDocs.SubmitAsync(Admin.Id, Company.Id, d.Id, cur.Revision));
        return Ok(await FDocs.ApproveAsync(approver, Company.Id, s.Id, s.Revision));
    }

    /// <summary>A company member holding exactly the given permissions at the given scope (direct role rows, the pattern of the other read-surface tests; these codes are in no preset).</summary>
    protected async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(string[] permissions, ScopeKind scope, Guid? scopeId)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"l14holder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        await GrantAsync(user, permissions, scope, scopeId, $"l14role{n}");
        return user;
    }

    protected async Task GrantAsync(Hasm.Infrastructure.Identity.UserRecord user, string[] permissions, ScopeKind scope, Guid? scopeId, string roleName)
    {
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, roleName, [PermissionCatalog.Codes.ConfigView]);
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
            $"INSERT INTO {SystemSchema.RoleAssignment.Table} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.WarehouseScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, @we, now(), @g)", conn);
        ins.Parameters.AddWithValue("we", scope == ScopeKind.Warehouse ? 1L : DBNull.Value);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id);
        ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("e", scope == ScopeKind.Branch ? 1L : DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
    }

    /// <summary>GET with the session cookie; the body is returned as text and bytes (exports).</summary>
    protected async Task<(HttpStatusCode Status, string Body, byte[] Bytes, HttpResponseMessage Raw)> Get(string path, string? cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Hasm-Request", "1");
        if (cookie is not null) request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        var response = await client.SendAsync(request);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        return (response.StatusCode, System.Text.Encoding.UTF8.GetString(bytes), bytes, response);
    }

    protected static string Money(decimal d) => (d / 1.0000000000000000000000000000m).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
