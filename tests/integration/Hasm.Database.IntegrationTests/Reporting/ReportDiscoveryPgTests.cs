using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// B-2: the report discovery service reading the caller's permissions AS THE REAL RESTRICTED SYSTEM RUNTIME ROLE (a LOGIN role granted by the real grant routine; role-capable disposable cluster only).
/// Fixtures (company, users, roles) are written through the owner connection; every service under test runs on the runtime role. The ledger family is compared with the existing
/// <see cref="LedgerReportManagementService.DefinitionsAsync"/>. Isolated PostgreSQL only; nothing is registered or routed.
/// </summary>
public class ReportDiscoveryPgTests : RestrictedRuntimeIdentityTestBase
{
    private int holders;

    private async Task<Guid> NewCompanyRow()
    {
        var company = Guid.NewGuid();
        await Exec($"INSERT INTO {SystemSchema.Company.Table} ({SystemSchema.Company.Id},{SystemSchema.Company.PhysicalDatabaseName},{SystemSchema.Company.ProvisioningState},{SystemSchema.Company.CreatedAtUtc},{SystemSchema.Company.StateChangedAtUtc}) VALUES (@i,@n,@s,now(),now())",
            ("i", company), ("n", Hasm.Infrastructure.Naming.PhysicalIdentifier.GenerateDatabaseName()), ("s", (short)Hasm.Infrastructure.Companies.ProvisioningState.Ready));
        return company;
    }

    /// <summary>A member holding exactly <paramref name="perms"/> company-wide through a role the TEST creates (the role is created with a code the administrator holds, then the real codes are inserted; test infrastructure only).</summary>
    private async Task<Hasm.Infrastructure.Identity.UserRecord> Who(AccessService owner, Guid adminId, Guid company, params string[] perms)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"rdholder{n}");
        Assert.True((await owner.GrantMembershipAsync(adminId, company, user.Login)).IsOk);
        if (perms.Length == 0) return user;
        var role = await owner.CreateRoleAsync(adminId, company, $"rdrole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        foreach (var code in perms)
            await Exec($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", ("r", role.Value!.Id), ("p", code));
        await Exec($"INSERT INTO {SystemSchema.RoleAssignment.Table} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, NULL, NULL, now(), @g)",
            ("i", Guid.NewGuid()), ("u", user.Id), ("c", company), ("r", role.Value!.Id), ("k", (short)ScopeKind.Company), ("g", adminId));
        return user;
    }

    [PostgresRoleFact]
    public async Task Discovery_as_the_runtime_role_matches_the_ledger_service_lists_the_b1_families_and_isolates_companies()
    {
        await StartRestricted();
        var company = await NewCompanyRow();
        var otherCompany = await NewCompanyRow();
        var validator = new KnownScopeValidator();
        await using var owner = new AccessService(Options.BuildSystemConnectionString(admin: true), Clock, PermissionCatalog.Default, Audit, validator, keys: TestIdentityKeys.Instance) { UnapprovedPrivilegedChangesForTests = true };
        var admin = await NewUser("rdadmin");
        Assert.Equal(AccessService.BootstrapStatus.Granted, await owner.BootstrapCompanyAdministratorUnapprovedAsync(admin.Login, company));
        var none = await Who(owner, admin.Id, company);
        var viewer = await Who(owner, admin.Id, company, PermissionCatalog.Codes.LedgerReportsView, PermissionCatalog.Codes.ReceivablesView, PermissionCatalog.Codes.ChequesView, PermissionCatalog.Codes.StockBalanceView);
        var exporter = await Who(owner, admin.Id, company, PermissionCatalog.Codes.LedgerReportsView, PermissionCatalog.Codes.LedgerReportsExport, PermissionCatalog.Codes.StockBalanceView, PermissionCatalog.Codes.StockBalanceExport,
            PermissionCatalog.Codes.CashAccountsView, PermissionCatalog.Codes.ReceivablesView);
        var stockExportOnly = await Who(owner, admin.Id, company, PermissionCatalog.Codes.StockBalanceExport);

        // the service under test and the existing ledger service both run on the RESTRICTED RUNTIME ROLE
        await using (var probe = new NpgsqlConnection(RuntimeConnection))
        {
            await probe.OpenAsync();
            await using var who = new NpgsqlCommand("SELECT current_user", probe);
            Assert.Equal(runtimeRole, (string)(await who.ExecuteScalarAsync())!);
        }
        await using var runtime = new AccessService(RuntimeConnection, Clock, PermissionCatalog.Default, Audit, validator, keys: TestIdentityKeys.Instance);
        var discovery = new ReportDiscoveryService(runtime);
        var ledger = new LedgerReportManagementService(runtime, null!, null!);   // DefinitionsAsync reads only the permissions of the caller (company-wide grants here: no database is touched)

        foreach (var u in new[] { none, viewer, exporter, stockExportOnly, admin })
        {
            var expected = (await ledger.DefinitionsAsync(u.Id, company)).Select(x => (x.Definition.Id, x.CanExport)).ToArray();
            var actual = (await discovery.DiscoverAsync(u.Id, company)).Where(r => r.Family == "ledger").Select(r => (r.Definition.Id, r.CanExport)).ToArray();
            Assert.Equal(expected, actual);
        }

        Assert.Empty(await discovery.DiscoverAsync(none.Id, company));
        Assert.Empty(await discovery.DiscoverAsync(stockExportOnly.Id, company));   // an export code alone lists nothing
        var v = await discovery.DiscoverAsync(viewer.Id, company);
        Assert.Equal(["trial-balance", "general-ledger", "receivables-ageing", "payables-ageing", "stock-valuation", "cheque-register"], v.Select(r => r.Definition.Id).ToArray());
        Assert.All(v, r => Assert.False(r.CanExport));
        var e = await discovery.DiscoverAsync(exporter.Id, company);
        Assert.Contains(e, r => r.Definition.Id == "cash-movement" && r.CanExport);
        Assert.Contains(e, r => r.Definition.Id == "stock-valuation" && r.CanExport);
        Assert.Contains(e, r => r.Definition.Id == "receivables-ageing" && !r.CanExport);
        Assert.DoesNotContain(e, r => r.Definition.Id is "aggregation-trial-balance" or "receivables-statement" or "payables-statement" or "receivables-open-items" or "payables-open-items" or "cheque-register");
        // determinism and company isolation: a grant of one company is not a grant of another
        Assert.Equal(v.Select(r => r.Definition.Id), (await discovery.DiscoverAsync(viewer.Id, company)).Select(r => r.Definition.Id));
        Assert.Empty(await discovery.DiscoverAsync(viewer.Id, otherCompany));
        Assert.Empty(await discovery.DiscoverAsync(Guid.NewGuid(), company));
    }
}
