using Hasm.Api.Company;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Sales;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Tests;

/// <summary>
/// The inertness gate of Phase 3.16 slices S1 to S4: the PRODUCTION composition registers NO sales document type, no link pair, no physical effect and no accounting effect (the sales types, their pairs and their skeleton roles exist as
/// DEFINITIONS in <see cref="SalesComposition"/> and are used by the test composition only). Registering the role-0 pair (quotation, sales order) is the S2 ACTIVATION step: it needs a sales gate in the generic commercial services first
/// (docs/PHASE-3.16.md section 5a), so a change that registers a sales type in production fails here and must come with that gate.
/// </summary>
public class SalesProductionGateTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public void Production_registers_no_sales_type_no_sales_link_pair_no_physical_and_no_accounting_effect()
    {
        var effective = factory.Services.GetRequiredService<ICommercialDocumentTypeRegistry>();
        Assert.DoesNotContain(effective.Types, SalesDocumentTypes.IsSalesType);
        Assert.DoesNotContain(effective.LinkPairs, p => SalesDocumentTypes.IsSalesType(p.Source) || SalesDocumentTypes.IsSalesType(p.Target));
        var physical = factory.Services.GetRequiredService<ICommercialPhysicalEffectRegistry>();
        Assert.All(SalesDocumentTypes.All, t => Assert.Null(physical.EffectOf(t)));
        var accounting = factory.Services.GetRequiredService<ICommercialAccountingEffectRegistry>();
        Assert.All(SalesDocumentTypes.All, t => { Assert.False(accounting.HasAccountingEffect(t)); Assert.Null(accounting.EffectOf(t)); });
        var own = Assert.IsAssignableFrom<ICommercialDocumentTypeRegistry>(Assert.Single(new ServiceCollection().AddHasmCommercial(), d => d.ServiceType == typeof(ICommercialDocumentTypeRegistry)).ImplementationInstance);
        Assert.DoesNotContain(own.Types, SalesDocumentTypes.IsSalesType);
    }
}
