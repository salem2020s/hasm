using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inbox;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Notification Center S7 (cheque due alerts, FR-NC-9): the adapter reads the SAME <see cref="ChequeReadService.DueSoonAsync"/> as the due-soon route. Proven against the real services: a caller without
/// <c>company.cheques.view</c> gets no alert, branch scoping (a hidden branch is never shown or counted), overdue versus due-soon, terminal and far-future cheques excluded, stable ids between requests, and the
/// alert set equals the route's rows. Disposable cluster only.
/// </summary>
public class NotificationCenterChequeTests : CommercialTestBase
{
    private int holders, seq, keyN;

    private async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(string[] permissions, ScopeKind scope, Guid? scopeId)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"ncchq{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"ncchqrole{n}", [PermissionCatalog.Codes.ConfigView]);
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
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id);
        ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("e", scope == ScopeKind.Branch ? 1L : DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }

    [PostgresFact]
    public async Task Cheque_due_alerts_are_branch_scoped_open_only_overdue_or_due_soon_and_equal_to_the_due_soon_route()
    {
        await Prepare();
        var reg = new ChequeRegisterService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        var svc = new ChequeReadService(Rbac, Resolver, Clock);
        var source = new ChequeDueAlertSource(svc);
        var inbox = new InboxService(Rbac, [], [source], null, Clock);
        var b1 = await NewBranchId("NQ1"); var b2 = await NewBranchId("NQ2"); var party = await NewCustomerId("NQA");
        var today = DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);

        async Task<ChequeView> Cheque(Guid branch, int dueInDays)
        {
            var n = ++seq;
            var r = await reg.RegisterAsync(Admin.Id, Company.Id, new ChequeInput(ChequeDirection.Incoming, branch, "National Bank", $"NC-{n:0000}", party, "JOD", 10m, today.AddDays(-60), today.AddDays(dueInDays), $"nc-reg-key-{n:0000}"));
            Assert.True(r.IsOk, r.Code); return r.Value!;
        }
        var overdue = await Cheque(b1, -3); var soon = await Cheque(b1, 5); var other = await Cheque(b2, 0); var far = await Cheque(b1, 90); var cancelled = await Cheque(b1, 1);
        var t = await reg.TransitionAsync(Admin.Id, Company.Id, cancelled.Id, cancelled.Revision, new ChequeTransitionInput(ChequeState.Cancelled, null, $"nc-trn-key-{++keyN:0000}"));
        Assert.True(t.IsOk, t.Code);

        var all = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Company, null);
        var only1 = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Branch, b1);
        var only2 = await Holder([PermissionCatalog.Codes.ChequesView], ScopeKind.Branch, b2);
        var none = await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Company, null);

        async Task<IReadOnlyList<InboxAlert>> Alerts(Guid user) => (await inbox.AlertsAsync(user, Company.Id)).Items;

        Assert.Empty(await Alerts(none.Id));                                                    // another permission: no item, no error
        Assert.Empty(await Alerts(Admin.Id));                                                   // the administrator preset holds no cheque code
        var a = await Alerts(all.Id);
        Assert.Equal([overdue.Id, other.Id, soon.Id], a.Select(x => Guid.Parse(x.Fields["chequeId"]!)));   // earliest due first; far-future and cancelled excluded
        Assert.All(a, x => Assert.Equal(InboxSources.Cheque, x.Source));
        Assert.Equal("overdue", a[0].Fields["status"]); Assert.Equal("-3", a[0].Fields["daysToDue"]);
        Assert.Equal("dueSoon", a[1].Fields["status"]); Assert.Equal("0", a[1].Fields["daysToDue"]);
        Assert.Equal("dueSoon", a[2].Fields["status"]); Assert.Equal("5", a[2].Fields["daysToDue"]);
        Assert.Equal(overdue.Id.ToString("N"), a[0].Key);

        var a1 = await Alerts(only1.Id);
        Assert.Equal([overdue.Id, soon.Id], a1.Select(x => Guid.Parse(x.Fields["chequeId"]!)));            // branch 2 never shown
        Assert.Equal([other.Id], (await Alerts(only2.Id)).Select(x => Guid.Parse(x.Fields["chequeId"]!)));
        Assert.Equal(a1.Select(x => x.Key), (await Alerts(only1.Id)).Select(x => x.Key));                   // deterministic ids and order between requests

        var route = Ok(await svc.DueSoonAsync(only1.Id, Company.Id, null, null, null, null, 0, 200));      // the same rows as the due-soon route
        Assert.Equal(route.Items.Select(x => x.Cheque.Id.ToString("N")), a1.Select(x => x.Key));
        Assert.False((await inbox.AlertsAsync(only1.Id, Company.Id)).Truncated.Any());
    }
}
