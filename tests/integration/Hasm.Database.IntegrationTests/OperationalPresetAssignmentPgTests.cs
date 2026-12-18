using Hasm.Infrastructure.Access;
using Npgsql;
using Ra = Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment;
using Ro = Hasm.Infrastructure.SystemDatabase.SystemSchema.Role;
using Rp = Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Preview 18 (D-677 L-1; system 0050; operational preset matrix 2026-12-18): against real PostgreSQL, the seeded presets equal their code definitions and nobody holds them;
/// no operational preset holds a preparer code together with the approval of the same duty; and the offline SCOPED assignment (grant-preset) assigns a preset only at its
/// own scope kind, to an ACTIVE target of the company, isolates branches and warehouses, refuses a privileged preset without an approval, never reaches Company Administrator,
/// and revokes exactly one scope.
/// </summary>
public class OperationalPresetAssignmentPgTests : WarehouseTestBase
{
    private int people;

    private static Guid Preset(string key) => OfflinePresetGrants.TryResolve(key, out var id, out _) ? id : throw new InvalidOperationException(key);

    private AccessService Offline() => new(Options.BuildSystemConnectionString(admin: true), Clock, PermissionCatalog.Default, Audit, new AdminCompanyScopeValidator(Options));

    private async Task<Hasm.Infrastructure.Identity.UserRecord> Member()
    {
        var u = await NewUser($"opmember{Interlocked.Increment(ref people)}");
        Assert.True((await Access.GrantMembershipAsync(Admin.Id, Company.Id, u.Login)).IsOk);
        return u;
    }

    private async Task<T> SystemScalar<T>(string sql, params (string, object)[] p)
    {
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v);
        return (T)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<Dictionary<Guid, (string Key, HashSet<string> Codes)>> SeededPresets()
    {
        var result = new Dictionary<Guid, (string, HashSet<string>)>();
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT r.{Ro.Id}, r.{Ro.PresetKey}, p.{Rp.Permission} FROM {Ro.Table} r LEFT JOIN {Rp.Table} p ON p.{Rp.RoleId} = r.{Ro.Id} WHERE r.{Ro.CompanyId} IS NULL", conn);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var id = r.GetGuid(0);
            if (!result.TryGetValue(id, out var e)) result[id] = e = (r.IsDBNull(1) ? "" : r.GetString(1), new HashSet<string>(StringComparer.Ordinal));
            if (!r.IsDBNull(2)) e.Item2.Add(r.GetString(2));
        }
        return result;
    }

    private static readonly string[] Preparers = [".create", ".request", ".prepare", ".configure", ".submit", ".design", ".import", ".match", ".allocate", ".unallocate.request", ".profile.request"];

    [PostgresFact]
    public async Task Every_seeded_preset_equals_its_definition_and_no_operational_preset_is_held_by_anybody()
    {
        await Prepare();
        var seeded = await SeededPresets();
        foreach (var (id, def) in PresetRoles.Definitions)
        {
            Assert.True(seeded.TryGetValue(id, out var row), $"preset {def.Key} is not seeded");
            Assert.Equal(def.Key, row.Key);
            Assert.Equal(def.Permissions.Order(StringComparer.Ordinal), row.Codes.Order(StringComparer.Ordinal));
        }
        Assert.Equal(PresetRoles.Definitions.Count, seeded.Count);
        foreach (var (key, _) in OfflinePresetGrants.All())
            Assert.Equal(0L, await SystemScalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.RoleId} = @r", ("r", Preset(key))));   // no automatic grant
        var admin = await Access.GetEffectivePermissionsAsync(Admin.Id, Company.Id);
        foreach (var code in new[] { "company.cashvouchers.create", "company.reservations.create", "company.reconciliation.review", "company.migration.apply" })
            Assert.DoesNotContain(admin.Grants, g => g.Permissions.Contains(code));                                                             // Company Administrator is not widened
    }

    [PostgresFact]
    public async Task No_operational_preset_holds_a_preparer_code_and_the_approval_of_the_same_duty()
    {
        await Prepare();
        var seeded = await SeededPresets();
        foreach (var (key, _) in OfflinePresetGrants.All())
        {
            var codes = seeded[Preset(key)].Codes;
            foreach (var approve in codes.Where(c => c.EndsWith(".approve", StringComparison.Ordinal) || c.EndsWith(".review", StringComparison.Ordinal) || c.EndsWith(".accept", StringComparison.Ordinal) || c.EndsWith(".publish", StringComparison.Ordinal)))
            {
                var resource = approve[..approve.LastIndexOf('.')].Replace(".unallocate", "").Replace(".profile", "");
                var clash = codes.Where(c => c.StartsWith(resource + ".", StringComparison.Ordinal) && Preparers.Any(p => c.EndsWith(p, StringComparison.Ordinal))).ToList();
                Assert.True(clash.Count == 0, $"{key} holds {approve} together with {string.Join(", ", clash)}");
            }
        }
    }

    [PostgresFact]
    public async Task A_branch_preset_is_assigned_only_at_an_active_branch_of_the_company_and_isolates_branches()
    {
        await Prepare();
        var b1 = await Make("B1"); var b2 = await Make("B2");
        var cashier = Preset("cashier"); var user = await Member();
        await using var tool = Offline();
        Assert.Equal(AccessService.FiscalApproverStatus.ApprovalRefused, await tool.GrantPresetScopedOfflineAsync(user.Login, Company.Id, cashier, ScopeKind.Branch, b1.Id));   // privileged: no approval, no grant
        Assert.Equal(AccessService.FiscalApproverStatus.ScopeInvalid, await tool.GrantPresetScopedUnapprovedAsync(user.Login, Company.Id, cashier, ScopeKind.Company, null));    // never company-wide
        Assert.Equal(AccessService.FiscalApproverStatus.ScopeInvalid, await tool.GrantPresetScopedUnapprovedAsync(user.Login, Company.Id, cashier, ScopeKind.Warehouse, b1.Id));
        Assert.Equal(AccessService.FiscalApproverStatus.ScopeInvalid, await tool.GrantPresetScopedUnapprovedAsync(user.Login, Company.Id, cashier, ScopeKind.Branch, Guid.NewGuid()));   // not a branch of this company
        Assert.Equal(0L, await SystemScalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.UserId} = @u", ("u", user.Id)));

        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await tool.GrantPresetScopedUnapprovedAsync(user.Login, Company.Id, cashier, ScopeKind.Branch, b1.Id));
        Assert.Equal(AccessService.FiscalApproverStatus.AlreadyApprover, await tool.GrantPresetScopedUnapprovedAsync(user.Login, Company.Id, cashier, ScopeKind.Branch, b1.Id));
        var eff = await tool.GetEffectivePermissionsAsync(user.Id, Company.Id);
        Assert.True(eff.Has("company.cashvouchers.create", new ScopeTarget(ScopeKind.Branch, b1.Id)));
        Assert.False(eff.Has("company.cashvouchers.create", new ScopeTarget(ScopeKind.Branch, b2.Id)));                  // another branch: nothing
        Assert.False(eff.Has("company.cashvouchers.approve", new ScopeTarget(ScopeKind.Branch, b1.Id)));                 // the approver duty is another preset
        Assert.False(eff.Has("company.cashvouchers.create", new ScopeTarget(ScopeKind.Company, null)));                  // not company-wide

        Ok(await Branches().DeactivateAsync(Admin.Id, Company.Id, b2.Id, 1));
        Assert.Equal(AccessService.FiscalApproverStatus.ScopeInvalid, await tool.GrantPresetScopedUnapprovedAsync(user.Login, Company.Id, cashier, ScopeKind.Branch, b2.Id));   // inactive target
    }

    [PostgresFact]
    public async Task A_warehouse_preset_isolates_warehouses_and_an_ordinary_preset_needs_no_approval()
    {
        await Prepare();
        var w1 = await MakeWarehouse("W1"); var w2 = await MakeWarehouse("W2");
        var storekeeper = Preset("storekeeper"); var user = await Member();
        Assert.False(PrivilegedAccess.IsPrivilegedRole(storekeeper, PresetRoles.Definitions[storekeeper].Permissions));
        await using var tool = Offline();
        Assert.Equal(AccessService.FiscalApproverStatus.ScopeInvalid, await tool.GrantPresetScopedOfflineAsync(user.Login, Company.Id, storekeeper, ScopeKind.Branch, (await Main()).Id));
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await tool.GrantPresetScopedOfflineAsync(user.Login, Company.Id, storekeeper, ScopeKind.Warehouse, w1.Id));
        var eff = await tool.GetEffectivePermissionsAsync(user.Id, Company.Id);
        Assert.True(eff.Has("company.reservations.view", new ScopeTarget(ScopeKind.Warehouse, w1.Id)));
        Assert.False(eff.Has("company.reservations.view", new ScopeTarget(ScopeKind.Warehouse, w2.Id)));
        Assert.Equal(1L, await SystemScalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.UserId} = @u AND {Ra.ScopeKind} = 2 AND {Ra.WarehouseScopeEpoch} IS NOT NULL AND {Ra.GrantedBy} IS NULL", ("u", user.Id)));
    }

    [PostgresFact]
    public async Task A_company_preset_is_company_wide_excluded_presets_are_refused_and_a_revocation_removes_exactly_one_scope()
    {
        await Prepare();
        var b1 = await Make("B1"); var b2 = await Make("B2");
        var user = await Member(); var outsider = await NewUser($"opoutsider{Interlocked.Increment(ref people)}");
        await using var tool = Offline();
        Assert.Equal(AccessService.FiscalApproverStatus.PresetNotAssignable, await tool.GrantPresetScopedUnapprovedAsync(user.Login, Company.Id, PresetRoles.CompanyAdministratorId, ScopeKind.Company, null));
        Assert.Equal(AccessService.FiscalApproverStatus.PresetNotAssignable, await tool.GrantPresetScopedUnapprovedAsync(user.Login, Company.Id, PresetRoles.FiscalApproverId, ScopeKind.Company, null));
        Assert.Equal(AccessService.FiscalApproverStatus.NotMember, await tool.GrantPresetScopedUnapprovedAsync(outsider.Login, Company.Id, PresetRoles.MigrationAnalystId, ScopeKind.Company, null));

        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await tool.GrantPresetScopedUnapprovedAsync(user.Login, Company.Id, PresetRoles.MigrationAnalystId, ScopeKind.Company, null));
        Assert.True((await tool.GetEffectivePermissionsAsync(user.Id, Company.Id)).Has("company.migration.analyze", new ScopeTarget(ScopeKind.Company, null)));

        var cashApprover = PresetRoles.CashApproverId;   // system 0046 preset: now reachable, at Branch scope only
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await tool.GrantPresetScopedUnapprovedAsync(user.Login, Company.Id, cashApprover, ScopeKind.Branch, b1.Id));
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await tool.GrantPresetScopedUnapprovedAsync(user.Login, Company.Id, cashApprover, ScopeKind.Branch, b2.Id));
        Assert.Equal(AccessService.FiscalApproverStatus.Revoked, await tool.RevokePresetScopedOfflineAsync(user.Login, Company.Id, cashApprover, ScopeKind.Branch, b1.Id));
        Assert.Equal(AccessService.FiscalApproverStatus.NotApprover, await tool.RevokePresetScopedOfflineAsync(user.Login, Company.Id, cashApprover, ScopeKind.Branch, b1.Id));
        var eff = await tool.GetEffectivePermissionsAsync(user.Id, Company.Id);
        Assert.False(eff.Has("company.cashvouchers.approve", new ScopeTarget(ScopeKind.Branch, b1.Id)));
        Assert.True(eff.Has("company.cashvouchers.approve", new ScopeTarget(ScopeKind.Branch, b2.Id)));                  // the other branch keeps its assignment
        Assert.True(eff.Has("company.migration.analyze", new ScopeTarget(ScopeKind.Company, null)));
    }
}
