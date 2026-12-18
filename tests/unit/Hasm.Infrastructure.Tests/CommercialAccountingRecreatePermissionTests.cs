using Hasm.Infrastructure.Access;

namespace Hasm.Infrastructure.Tests;

/// <summary>S4d3-5j (D-473, owner decision P1-2 of D-471): <c>company.commercialaccounting.recreate</c> is a CATALOG-ONLY, independent, privileged permission that no preset role holds.</summary>
public class CommercialAccountingRecreatePermissionTests
{
    private const string Code = "company.commercialaccounting.recreate";

    [Fact]
    public void The_code_exists_in_the_catalog_company_scoped_and_is_privileged()
    {
        Assert.Equal(Code, PermissionCatalog.Codes.CommercialAccountingRecreate);
        Assert.True(PermissionCatalog.Default.TryGet(Code, out var p));
        Assert.Equal((ScopeKind.Company, PermissionAction.Recreate), (p!.Resource.Scope, p.Action));
        Assert.True(PrivilegedAccess.IsPrivilegedRole(null, [Code]));
    }

    [Fact]
    public void No_preset_role_holds_it_not_even_the_company_administrator()
    {
        foreach (var (_, (key, permissions)) in LegacyPresets.Definitions) Assert.DoesNotContain(Code, permissions);
        Assert.DoesNotContain(Code, PresetRoles.Definitions[PresetRoles.CompanyAdministratorId].Permissions);
    }

    [Fact]
    public void It_is_independent_no_other_code_of_the_resource_implies_it()
    {
        foreach (var c in new[] { PermissionCatalog.Codes.CommercialAccountingView, PermissionCatalog.Codes.CommercialAccountingConfigure, PermissionCatalog.Codes.CommercialAccountingApprove })
            Assert.NotEqual(Code, c);
        Assert.Equal(4, PermissionCatalog.Default.All.Count(x => x.Resource.Key == "company.commercialaccounting"));
    }
}
