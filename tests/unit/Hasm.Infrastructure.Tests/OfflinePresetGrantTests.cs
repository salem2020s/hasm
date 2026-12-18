
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Preview 18 (D-677 L-1): which presets the generic offline commands may assign, at which scope kind, and how the arguments and the approval payload bind the scope.</summary>
public sealed class OfflinePresetGrantTests
{
    private static readonly Guid Company = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Branch = Guid.Parse("22222222-2222-4222-8222-222222222222");

    [Fact]
    public void Administrator_access_presets_and_presets_with_their_own_command_are_never_assignable()
    {
        foreach (var id in new[] { PresetRoles.CompanyAdministratorId, PresetRoles.AccessManagerId, PresetRoles.AccessAuditorId, PresetRoles.FiscalApproverId, PresetRoles.JournalApproverId,
                     PresetRoles.ImportApproverId, PresetRoles.CommercialApproverId, PresetRoles.RetentionApproverId, PresetRoles.CashAccountManagerId, PresetRoles.CashAccountSensitiveViewerId, PresetRoles.CommercialDocumentCloserId })
            Assert.False(OfflinePresetGrants.IsAssignable(id, out _), id.ToString());
        Assert.False(OfflinePresetGrants.TryResolve("company-administrator", out _, out _));
        Assert.False(OfflinePresetGrants.TryResolve("no-such-preset", out _, out _));
        Assert.False(OfflinePresetGrants.IsAssignable(Guid.NewGuid(), out _));
    }

    [Fact]
    public void The_0046_and_0049_presets_get_a_grant_path_at_their_own_scope_kind()
    {
        Assert.True(OfflinePresetGrants.IsAssignable(PresetRoles.CashApproverId, out var cash));
        Assert.Equal(ScopeKind.Branch, cash);
        Assert.True(OfflinePresetGrants.IsAssignable(PresetRoles.MigrationAnalystId, out var analyst));
        Assert.Equal(ScopeKind.Company, analyst);
    }

    [Fact]
    public void Every_assignable_preset_has_exactly_one_scope_kind_and_every_other_non_excluded_preset_is_reported()
    {
        var all = OfflinePresetGrants.All();
        Assert.True(all.Count >= 2);
        foreach (var (key, scope) in all)
        {
            var id = PresetRoles.Definitions.Single(d => d.Value.Key == key).Key;
            var kinds = PresetRoles.Definitions[id].Permissions.Select(c => PermissionCatalog.Default.All.Single(p => p.Code == c).Resource.Scope).Distinct().ToList();
            Assert.Equal([scope], kinds);
        }
        Assert.DoesNotContain(all, a => a.Key == "company-administrator");
    }

    [Fact]
    public void The_arguments_accept_only_the_presets_own_scope_kind()
    {
        Assert.NotNull(PresetGrantSpec.TryParse(["grant-preset", "clerk1", Company.ToString(), "--preset", "cash-approver", "--branch", Branch.ToString(), "--approval", Guid.NewGuid().ToString()]));
        Assert.Null(PresetGrantSpec.TryParse(["grant-preset", "clerk1", Company.ToString(), "--preset", "cash-approver"]));                                         // company-wide refused for a Branch preset
        Assert.Null(PresetGrantSpec.TryParse(["grant-preset", "clerk1", Company.ToString(), "--preset", "cash-approver", "--warehouse", Branch.ToString()]));      // wrong kind
        Assert.Null(PresetGrantSpec.TryParse(["grant-preset", "clerk1", Company.ToString(), "--preset", "migration-analyst", "--branch", Branch.ToString()]));     // a Company preset takes no scope
        Assert.NotNull(PresetGrantSpec.TryParse(["grant-preset", "clerk1", Company.ToString(), "--preset", "migration-analyst"]));
        Assert.Null(PresetGrantSpec.TryParse(["grant-preset", "clerk1", Company.ToString(), "--preset", "company-administrator"]));
        Assert.Null(PresetGrantSpec.TryParse(["grant-preset", "clerk1", Company.ToString(), "--preset", "cash-approver", "--branch", Branch.ToString(), "--branch", Branch.ToString()]));
        Assert.Null(PresetGrantSpec.TryParse(["grant-preset", "clerk1", Company.ToString(), "--preset", "migration-analyst", "--operator", "admin1"]));          // --operator only on the request
        Assert.Null(PresetGrantSpec.TryParse(["approval-request-preset", "clerk1", Company.ToString(), "--preset", "migration-analyst"]));                       // the request needs --operator
        Assert.Null(PresetGrantSpec.TryParse(["approval-request-preset", "clerk1", Company.ToString(), "--preset", "migration-analyst", "--operator", "a", "--approval", Guid.NewGuid().ToString()]));
        var req = PresetGrantSpec.TryParse(["approval-request-preset", "clerk1", Company.ToString(), "--preset", "cash-approver", "--branch", Branch.ToString(), "--operator", "admin1"]);
        Assert.NotNull(req);
        Assert.Equal((ScopeKind.Branch, (Guid?)Branch, "admin1"), (req!.Scope, req.ScopeId, req.OperatorLogin));
    }

    [Fact]
    public void A_scoped_approval_payload_binds_the_scope_and_differs_from_the_company_wide_grant()
    {
        var role = PresetRoles.CashApproverId; var user = Guid.NewGuid(); var other = Guid.NewGuid();
        var scoped = ApprovalPayload.ScopedRoleGrant(Company, role, user, ScopeKind.Branch, Branch);
        Assert.Contains("\"kind\":\"role-grant-scoped\"", scoped.Json);
        Assert.Contains($"\"scope-id\":\"{Branch:D}\"", scoped.Json);
        Assert.NotEqual(scoped.Hash, ApprovalPayload.RoleGrant(Company, role, user).Hash);
        Assert.NotEqual(scoped.Hash, ApprovalPayload.ScopedRoleGrant(Company, role, user, ScopeKind.Branch, other).Hash);
        Assert.NotEqual(scoped.Hash, ApprovalPayload.ScopedRoleGrant(Company, role, user, ScopeKind.Warehouse, Branch).Hash);
        Assert.Throws<ArgumentException>(() => ApprovalPayload.ScopedRoleGrant(Company, role, user, ScopeKind.Company, Branch));
        Assert.Throws<ArgumentException>(() => ApprovalPayload.ScopedRoleGrant(Company, role, user, ScopeKind.Branch, Guid.Empty));
    }

    [Fact]
    public void The_generic_commands_are_classified_and_guarded_during_an_open_update()
    {
        Assert.Equal(RouteClass.Routed, ApprovalRouting.AdminCommands["grant-preset"].Class);
        Assert.Equal(RouteClass.NotPrivilegeGranting, ApprovalRouting.AdminCommands["revoke-preset"].Class);
        Assert.Equal(RouteClass.NotPrivilegeGranting, ApprovalRouting.AdminCommands["approval-request-preset"].Class);
        foreach (var c in new[] { "grant-preset", "revoke-preset", "approval-request-preset" }) Assert.Contains(c, Hasm.Infrastructure.Updates.UpdateOpenMarkerGuard.GuardRequired);
        Assert.DoesNotContain("grant-preset", ApprovalRouting.GrantedPreset.Keys);   // never reachable through approval-request --role
    }
}
