using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.BankReconciliation.Api;

namespace Hasm.Api.Tests;

/// <summary>C1b review M-3 (D-638): the bank reconciliation report export code can be held by a principal, and is refused to one without it.</summary>
public class ReconciliationExportGateTests
{
    private static EffectivePermissions Eff(params string[] codes) =>
        new(PermissionCatalog.Default, [new GrantedRole(Guid.NewGuid(), Guid.NewGuid(), ScopeKind.Company, null, new HashSet<string>(codes))]);

    [Fact]
    public void A_company_wide_holder_of_the_export_code_carries_it_in_the_principal_set_and_passes_the_gate()
    {
        var held = SessionReconciliationAccess.HeldFrom(Eff("company.reconciliation.view", "company.reconciliation.export"));
        Assert.Contains("company.reconciliation.export", held);
        Assert.Contains("company.reconciliation.view", held);
    }

    [Fact]
    public void A_view_only_holder_does_not_carry_the_export_code()
    {
        var held = SessionReconciliationAccess.HeldFrom(Eff("company.reconciliation.view"));
        Assert.DoesNotContain("company.reconciliation.export", held);
        Assert.Contains("company.reconciliation.view", held);
    }

    [Fact]
    public void The_served_set_itself_is_unchanged_and_never_contains_the_export_code()
    {
        Assert.DoesNotContain("company.reconciliation.export", ReconciliationApiPermissions.Served);
        Assert.Equal("company.reconciliation.export", SessionReconciliationAccess.ReportExport);
        Assert.True(PermissionCatalog.Default.TryGet("company.reconciliation.export", out _));
    }

    [Fact]
    public void A_branch_scoped_grant_does_not_carry_the_export_code_or_the_view_code()
    {
        // C1b round-3 L-5: the principal set requires a COMPANY-WIDE grant (the reconciliation resource is Company scope; a branch grant must never count).
        var branchOnly = new EffectivePermissions(PermissionCatalog.Default, [new GrantedRole(Guid.NewGuid(), Guid.NewGuid(), ScopeKind.Branch, Guid.NewGuid(), new HashSet<string> { "company.reconciliation.view", "company.reconciliation.export" })]);
        var held = SessionReconciliationAccess.HeldFrom(branchOnly);
        Assert.DoesNotContain("company.reconciliation.export", held);
        Assert.Empty(held);
    }
}
