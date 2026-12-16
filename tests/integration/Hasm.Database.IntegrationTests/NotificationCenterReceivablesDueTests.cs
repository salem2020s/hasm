using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inbox;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using DD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentDueDate;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Notification Center S7 (receivable and payable due alerts, FR-NC-9, Phase 3.17): the adapter reads the SAME <see cref="ReceivablesReadService.OpenItemsAsync"/> as the open-items route. Proven against the real services:
/// no alert without <c>company.receivables.view</c>, BRANCH scoping (a hidden branch is never shown), overdue versus due-soon, far-future and no-due-date items excluded, both kinds, stable ids and order between requests, inert
/// without registered document types. Disposable cluster only (never 5432). NOT RUN by the author on PostgreSQL (the lead runs it through scripts/test-pg/cloud-validate.sh); expected count: 1 test.
/// </summary>
public class NotificationCenterReceivablesDueTests : CommercialTestBase
{
    private int holders;

    private sealed class Types(IReadOnlyCollection<string> receivable, IReadOnlyCollection<string> payable) : IReceivableDocumentTypes
    {
        public IReadOnlyCollection<string> Receivable { get; } = receivable;
        public IReadOnlyCollection<string> Payable { get; } = payable;
    }

    private async Task<Hasm.Infrastructure.Identity.UserRecord> Holder(string[] permissions, ScopeKind scope, Guid? scopeId)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"ncrcv{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"ncrcvrole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p) ON CONFLICT DO NOTHING", conn);   // the role is created holding ConfigView, so a holder of that code would insert it twice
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

    private Task SetSeal(string due) => Sql($@"CREATE OR REPLACE FUNCTION zz_seal() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
            IF OLD.{CD.Status} = 2 AND NEW.{CD.Status} = 3 THEN NEW.{DD.DueDate} := {due}; NEW.{DD.TermsDaysSealed} := ({due}) - NEW.{CD.DocumentDate}; END IF; RETURN NEW; END; $$;");

    [PostgresFact]
    public async Task Receivable_and_payable_due_alerts_are_branch_scoped_overdue_or_due_soon_only_inert_without_types_and_equal_to_the_open_items_rows()
    {
        await Prepare();
        var b1 = await NewBranchId("NR1"); var b2 = await NewBranchId("NR2"); var party = await NewCustomerId("NRA");
        var (item, unit) = await NewItemAndUnit("NR1"); var approver = await NewApprover();
        var today = DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);
        await Sql($@"CREATE FUNCTION zz_seal() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;
            CREATE TRIGGER r_aa_zz_seal BEFORE UPDATE ON {CD.Table} FOR EACH ROW EXECUTE FUNCTION zz_seal();");
        async Task<Guid> Doc(Guid branch, string key, string type, int? dueInDays)
        {
            await SetSeal(dueInDays is { } d ? $"DATE '{today.AddDays(d):yyyy-MM-dd}'" : "NULL");
            return (await NewApproved(branch, party, key, approver, type, (item, unit, 2m))).Id;
        }
        var overdue = await Doc(b1, "nr-doc-0001", CommercialTestType.Name, -3);
        var soon = await Doc(b1, "nr-doc-0002", CommercialTestType.Name, 5);
        var other = await Doc(b2, "nr-doc-0003", CommercialTestType.Name, 0);
        var far = await Doc(b1, "nr-doc-0004", CommercialTestType.Name, 90);
        var nodue = await Doc(b1, "nr-doc-0005", CommercialTestType.Name, null);
        var payable = await Doc(b1, "nr-doc-0006", CommercialTestType.Other, 1);

        var svc = new ReceivablesReadService(Rbac, new OpenItemReader(Resolver, new AllocationOpenItemAllocations(Resolver)), new Types([CommercialTestType.Name], [CommercialTestType.Other]));
        var inbox = new InboxService(Rbac, [], [new ReceivablesDueAlertSource(svc, Clock)], null, Clock);
        var all = await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Company, null);
        var only1 = await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Branch, b1);
        var only2 = await Holder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Branch, b2);
        var none = await Holder([PermissionCatalog.Codes.ConfigView], ScopeKind.Company, null);
        async Task<IReadOnlyList<InboxAlert>> Alerts(Guid user) => (await inbox.AlertsAsync(user, Company.Id)).Items;

        Assert.Empty(await Alerts(none.Id));                                                   // another permission: no alert, no error
        Assert.Empty(await Alerts(Admin.Id));                                                  // the administrator preset holds no receivables code
        var a = await Alerts(all.Id);
        Assert.All(a, x => Assert.Equal(InboxSources.ReceivableDue, x.Source));
        Assert.Equal([overdue, other, payable, soon], a.Select(x => Guid.Parse(x.Fields["documentId"]!)));   // due date first; far-future and no-due-date excluded
        Assert.Equal(["overdue", "dueSoon", "dueSoon", "dueSoon"], a.Select(x => x.Fields["status"]));
        Assert.Equal(["-3", "0", "1", "5"], a.Select(x => x.Fields["daysToDue"]));
        Assert.Equal(["receivable", "receivable", "payable", "receivable"], a.Select(x => x.Fields["kind"]));
        Assert.DoesNotContain(a, x => x.Key == far.ToString("N") || x.Key == nodue.ToString("N"));
        Assert.Equal(overdue.ToString("N"), a[0].Key);

        var a1 = await Alerts(only1.Id);
        Assert.Equal([overdue, payable, soon], a1.Select(x => Guid.Parse(x.Fields["documentId"]!)));          // branch 2 never shown
        Assert.Equal([other], (await Alerts(only2.Id)).Select(x => Guid.Parse(x.Fields["documentId"]!)));
        Assert.Equal(a1.Select(x => x.Key), (await Alerts(only1.Id)).Select(x => x.Key));                       // deterministic between requests

        var rows = Ok(await svc.OpenItemsAsync(only1.Id, Company.Id, ReceivablesReadService.Receivable, null, null, 0, 200)).Items
            .Where(x => x.DueDate is { } d && d <= today.AddDays(ReceivablesDueAlertSource.DueDays)).Select(x => x.DocumentId.ToString("N"));
        Assert.Equal(rows.Order(), a1.Where(x => x.Fields["kind"] == "receivable").Select(x => x.Key).Order());   // the same rows as the open-items route
        Assert.False((await inbox.AlertsAsync(only1.Id, Company.Id)).Truncated.Any());

        // inert while no receivable or payable type is registered: the production composition has none
        var inert = new InboxService(Rbac, [], [new ReceivablesDueAlertSource(new ReceivablesReadService(Rbac, new OpenItemReader(Resolver, new AllocationOpenItemAllocations(Resolver)), NoReceivableDocumentTypes.Instance), Clock)], null, Clock);
        Assert.Empty((await inert.AlertsAsync(all.Id, Company.Id)).Items);
    }
}
