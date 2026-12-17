using Hasm.Infrastructure.Companies;
using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Receivables;
using Microsoft.Extensions.DependencyInjection;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Q-L1 / T-QA-003 gap G-1 (SRS 19.4, scenario 21.3), receivables family. LOCAL EVIDENCE (disposable loopback:5433 cluster). Company OWNER holds an approved receivable (and a payable) of a customer whose local record carries a
/// <c>GlobalPartyId</c> that a second REAL company (OUTSIDER) also holds on its own customer. A principal of the OUTSIDER company (member of that company only) reads the receivables open items, the ageing and its CSV export,
/// the document allocation routes and the commercial document list: empty or refused, zero rows of the OWNER, no OWNER id anywhere. The owner's own principal reads the rows (the probe is not vacuous). Documented behaviour only:
/// a company is selected from the session, a user cannot select a company they are not a member of, and a company id in the query is refused or ignored.
/// </summary>
public class AcceptanceCrossCompanyReceivablesReadPgTests : PurchaseTestBase
{
    private const string R = "/api/v1/company/receivables";
    private const string Day = "asOf=2026-08-20";

    private sealed class Types(IReadOnlyCollection<string> receivable, IReadOnlyCollection<string> payable) : IReceivableDocumentTypes
    {
        public IReadOnlyCollection<string> Receivable { get; } = receivable;
        public IReadOnlyCollection<string> Payable { get; } = payable;
    }

    private sealed record World(CompanyRecord Outsider, UserRecord OutsiderAdmin, string OwnerCookie, string OutsiderCookie, Guid OwnerParty, Guid OutsiderParty, Guid Global, Guid ReceivableDoc, Guid PayableDoc, Guid OwnerBranch, decimal Gross);


    private int outsiders;

    /// <summary>A member of <paramref name="company"/> holding exactly the permissions, assigned in the system database like <c>PHolder</c> does for the fixture company (the administrator preset cannot grant these codes).</summary>
    private async Task<UserRecord> HolderOf(CompanyRecord company, UserRecord admin, params string[] permissions)
    {
        var n = Interlocked.Increment(ref outsiders);
        var user = await NewUser($"outsiderholder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(admin.Id, company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(admin.Id, company.Id, $"outsiderrole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new Npgsql.NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new Npgsql.NpgsqlCommand($"INSERT INTO {Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission.Table} ({Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission.RoleId}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        var A = Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.Table;
        await using var ins = new Npgsql.NpgsqlCommand(
            $"INSERT INTO {A} ({Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.Id}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.UserId}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.CompanyId}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.RoleId}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.ScopeKind}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.ScopeId}, " +
            $"{Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.ScopeEpoch}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.GrantedAtUtc}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, 0, NULL, NULL, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id); ins.Parameters.AddWithValue("g", admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }

    private async Task<World> Build()
    {
        await StartApi(configure: b => b.ConfigureServices(s =>
        {
            RegisterTestType(s);
            s.AddSingleton<IReceivableDocumentTypes>(new Types([CommercialTestType.Name], [CommercialTestType.Other]));
        }));
        await ComposeAsync();
        var branch = await NewBranchId("AQ1"); var party = await NewCustomerId("AQC"); var (item, unit) = await NewItemAndUnit("AQ1"); var approver = await NewApprover();
        var global = Guid.NewGuid();
        await Sql($"UPDATE {LP.Table} SET {LP.GlobalPartyId} = '{global}', {LP.LinkState} = 2, {LP.Revision} = {LP.Revision} + 1 WHERE {LP.Id} = '{party}'");
        var rec = await NewApproved(branch, party, "acc-g1-0001", approver, CommercialTestType.Name, (item, unit, 3m));
        var pay = await NewApproved(branch, party, "acc-g1-0002", approver, CommercialTestType.Other, (item, unit, 5m));

        // the outsider: a second real company with a customer that carries the SAME global identity
        var other = await ReadyCompany();
        SinglePrincipalResolver(other);
        var adminB = await NewAdminOf(other);
        var partyB = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.GlobalPartyId}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{partyB}', 'AQC', 'p', NULL, true, 1, 1, '{Admin.Id}', now(), now())", other);
        await Sql($"UPDATE {LP.Table} SET {LP.GlobalPartyId} = '{global}', {LP.LinkState} = 2, {LP.Revision} = {LP.Revision} + 1 WHERE {LP.Id} = '{partyB}'", other);
        var viewerB = await HolderOf(other, adminB, PermissionCatalog.Codes.ReceivablesView, PermissionCatalog.Codes.CommercialView);
        var viewerA = await PHolder([PermissionCatalog.Codes.ReceivablesView, PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null);
        var cookieA = await SignIn(viewerA);
        var cookieB = await SignIn(viewerB, selectCompany: false);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = other.Id }, cookieB)).Status);
        return new World(other, adminB, cookieA, cookieB, party, partyB, global, rec.Id, pay.Id, branch, rec.TotalGross!.Value);
    }

    private static void NoOwnerTrace(ApiResponse r, World w, string where)
    {
        foreach (var id in new[] { w.OwnerParty, w.ReceivableDoc, w.PayableDoc, w.OwnerBranch })
            Assert.False(r.Body.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase), $"{where} leaked the owner id {id}");
    }

    [PostgresFact]
    public async Task The_shared_global_party_identity_is_real_and_the_owner_principal_reads_its_receivable_through_every_probe_route()
    {
        var w = await Build();
        // precondition: both companies hold the same GlobalPartyId value and only the owner holds documents
        Assert.Equal(w.Global, await Sql<Guid>($"SELECT {LP.GlobalPartyId} FROM {LP.Table} WHERE {LP.Id} = '{w.OwnerParty}'"));
        Assert.Equal(w.Global, await Sql<Guid>($"SELECT {LP.GlobalPartyId} FROM {LP.Table} WHERE {LP.Id} = '{w.OutsiderParty}'", w.Outsider));
        Assert.Equal(2L, await DocCount());
        Assert.Equal(0L, await Count(w.Outsider, CD.Table));
        // the owner principal sees the receivable on every route (positive control: the matrix below is not vacuous)
        var items = await Send(HttpMethod.Get, $"{R}/open-items?kind=receivable", cookie: w.OwnerCookie);
        Assert.Equal(HttpStatusCode.OK, items.Status);
        Assert.Contains(w.OwnerParty.ToString(), items.Body, StringComparison.OrdinalIgnoreCase);
        var ageing = await Send(HttpMethod.Get, $"{R}/ageing?kind=receivable&{Day}", cookie: w.OwnerCookie);
        Assert.Equal(HttpStatusCode.OK, ageing.Status);
        Assert.Single(ageing.Json.GetProperty("rows").EnumerateArray());
        Assert.Equal(w.OwnerParty, ageing.Json.GetProperty("rows")[0].GetProperty("partyId").GetGuid());
        var list = await Send(HttpMethod.Get, "/api/v1/company/commercial-documents/", cookie: w.OwnerCookie);
        Assert.Equal(HttpStatusCode.OK, list.Status);
        Assert.Contains(w.ReceivableDoc.ToString(), list.Body, StringComparison.OrdinalIgnoreCase);
    }

    [PostgresFact]
    public async Task A_principal_of_the_other_company_gets_empty_receivables_open_items_ageing_export_and_document_lists_even_with_the_shared_global_identity()
    {
        var w = await Build();
        var outsider = w.OutsiderCookie;
        // the same routes the owner reads: 200 with zero owner rows (the outsider is a member of its own company, its own tables are empty)
        var items = await Send(HttpMethod.Get, $"{R}/open-items?kind=receivable", cookie: outsider);
        Assert.Equal(HttpStatusCode.OK, items.Status);
        NoOwnerTrace(items, w, "open-items");
        var payables = await Send(HttpMethod.Get, $"{R}/open-items?kind=payable", cookie: outsider);
        Assert.Equal(HttpStatusCode.OK, payables.Status);
        NoOwnerTrace(payables, w, "open-items payable");
        var ageing = await Send(HttpMethod.Get, $"{R}/ageing?kind=receivable&{Day}", cookie: outsider);
        Assert.Equal(HttpStatusCode.OK, ageing.Status);
        Assert.Empty(ageing.Json.GetProperty("rows").EnumerateArray());
        Assert.Empty(ageing.Json.GetProperty("currencyTotals").EnumerateArray());
        NoOwnerTrace(ageing, w, "ageing");
        var csv = await Lw6Http.Get(client, $"{R}/ageing/export?kind=receivable&{Day}&format=csv", outsider);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.DoesNotContain(w.OwnerParty.ToString(), csv.Text, StringComparison.OrdinalIgnoreCase);
        Assert.All(Lw6Http.CsvRows(csv).Skip(1), l => Assert.DoesNotContain(l.Skip(1), c => decimal.TryParse(c, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v) && v == w.Gross));   // no owner amount in any data cell
        var docs = await Send(HttpMethod.Get, "/api/v1/company/commercial-documents/", cookie: outsider);
        Assert.Equal(HttpStatusCode.OK, docs.Status);
        NoOwnerTrace(docs, w, "commercial list");
    }

    [PostgresFact]
    public async Task The_owners_ids_and_party_filters_used_by_the_other_company_are_unknown_never_data_and_a_company_cannot_be_selected_or_named_in_the_request()
    {
        var w = await Build();
        var outsider = w.OutsiderCookie;
        // by-id reads of the owner's document through the other company's session: unknown (404) or refused, never the body
        foreach (var path in new[] { $"/api/v1/company/commercial-documents/{w.ReceivableDoc}", $"/api/v1/company/commercial-documents/{w.ReceivableDoc}/flow", $"{R}/documents/{w.ReceivableDoc}/allocations", $"{R}/allocations/{w.ReceivableDoc}" })
        {
            var r = await Send(HttpMethod.Get, path, cookie: outsider);
            Assert.True(r.Status is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, $"{path} answered {(int)r.Status} {r.Body}");
            NoOwnerTrace(r, w, path);
        }
        // party filters: the owner's party id (and the shared global id value) filter nothing in the other company
        foreach (var path in new[] { $"{R}/open-items?kind=receivable&partyId={w.OwnerParty}", $"{R}/open-items?kind=receivable&partyId={w.Global}", $"{R}/ageing?kind=receivable&{Day}&partyId={w.OwnerParty}" })
        {
            var r = await Send(HttpMethod.Get, path, cookie: outsider);
            Assert.True(r.Status is HttpStatusCode.OK or HttpStatusCode.NotFound or HttpStatusCode.BadRequest, $"{path} answered {(int)r.Status}");
            NoOwnerTrace(r, w, path);
            if (r.Status == HttpStatusCode.OK && r.Body.Contains("\"rows\"", StringComparison.Ordinal)) Assert.Empty(r.Json.GetProperty("rows").EnumerateArray());
        }
        // a company id in the request is not authority (refused or ignored), the session company is
        foreach (var path in new[] { $"{R}/open-items?kind=receivable&companyId={w.Outsider.Id}", $"{R}/open-items?kind=receivable&companyId={Company.Id}", $"{R}/ageing?kind=receivable&{Day}&companyId={Company.Id}" })
        {
            var r = await Send(HttpMethod.Get, path, cookie: outsider);
            Assert.True(r.Status is HttpStatusCode.OK or HttpStatusCode.BadRequest, $"{path} answered {(int)r.Status}");
            NoOwnerTrace(r, w, path);
        }
        // a member of the other company only can never switch the session to the owner, and the session keeps serving its own company
        Assert.NotEqual(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = Company.Id }, outsider)).Status);
        var after = await Send(HttpMethod.Get, $"{R}/open-items?kind=receivable", cookie: outsider);
        Assert.Equal(HttpStatusCode.OK, after.Status);
        NoOwnerTrace(after, w, "open-items after the refused switch");
        // the owner's side is untouched: the same rows, nothing was written by any of the reads
        Assert.Equal(2L, await DocCount());
        Assert.Equal(w.Gross, (await Docs.GetAsync(Company.Id, w.ReceivableDoc))!.TotalGross);
    }
}
