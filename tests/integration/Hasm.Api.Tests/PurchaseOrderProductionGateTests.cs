using Hasm.Api.Company;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Purchasing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Tests;

/// <summary>
/// The activation gate of Phase 3.15 slice S2 (D-287): the PRODUCTION composition registers exactly the purchase order, with no link pair, no short-closable type and no physical effect, and the type has a numbering
/// prefix. A change that registers any other type, a link pair or a short close in production fails here and must come with the slice that is allowed to do it (receipts and invoices need S3 and Block B, short close needs
/// the owner's SHORT-CLOSE-READINGS answers).
/// </summary>
public class PurchaseOrderProductionGateTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public void Production_registers_only_the_purchase_order_with_no_link_pair_no_short_close_and_no_physical_effect()
    {
        var effective = factory.Services.GetRequiredService<ICommercialDocumentTypeRegistry>();
        Assert.Equal(PurchaseDocumentTypes.PurchaseOrder, Assert.Single(effective.Types));
        Assert.Empty(effective.LinkPairs);
        Assert.Empty(effective.ShortCloseTypes);
        Assert.All(effective.Types, t => Assert.False(string.IsNullOrEmpty(DocumentTypes.DefaultPrefix(t))));   // a registered type never issues a number with an empty prefix
        Assert.Contains(PurchaseDocumentTypes.PurchaseOrder, DocumentTypes.All);
        var physical = factory.Services.GetRequiredService<ICommercialPhysicalEffectRegistry>();
        Assert.All(effective.Types, t => Assert.Null(physical.EffectOf(t)));                                  // an order has no stock effect (D-200)
        // 3.13-S3h (D-303): no production type declares a physical role (the activation condition of D-274 (7)); the composition is valid and the start-up check is registered
        Assert.Equal([(PurchaseDocumentTypes.PurchaseOrder, PhysicalRole.None)], effective.Roles);
        Assert.All(effective.Types, t => Assert.Equal(PhysicalRole.None, effective.RoleOf(t)));
        Assert.Empty(CommercialComposition.Validate(effective, physical));

        var services = new ServiceCollection().AddHasmCommercial();
        var own = Assert.IsAssignableFrom<ICommercialDocumentTypeRegistry>(Assert.Single(services, d => d.ServiceType == typeof(ICommercialDocumentTypeRegistry)).ImplementationInstance);
        Assert.Equal(PurchaseDocumentTypes.PurchaseOrder, Assert.Single(own.Types));
        Assert.Equal([(PurchaseDocumentTypes.PurchaseOrder, PhysicalRole.None)], own.Roles);
        var hosted = Assert.Single(services, d => d.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService) && d.ImplementationFactory is not null);   // the F-5 start-up check
        using var provider = services.BuildServiceProvider();
        Assert.IsType<CommercialCompositionCheck>(hosted.ImplementationFactory!(provider));
    }

    [Fact]
    public void Production_registers_NO_accounting_effect_until_S4d_8_and_the_start_up_check_judges_the_accounting_registry_too()
    {
        // Phase 3.13 S4d-4: the accounting seam exists in the code, the production composition registers none (the effect is registered by test compositions only)
        var accounting = factory.Services.GetRequiredService<ICommercialAccountingEffectRegistry>();
        Assert.Empty(accounting.AccountingTypes);
        var effective = factory.Services.GetRequiredService<ICommercialDocumentTypeRegistry>();
        Assert.All(effective.Types, t => { Assert.False(accounting.HasAccountingEffect(t)); Assert.Null(accounting.EffectOf(t)); });
        var services = new ServiceCollection().AddHasmCommercial();
        var own = Assert.IsAssignableFrom<ICommercialAccountingEffectRegistry>(Assert.Single(services, d => d.ServiceType == typeof(ICommercialAccountingEffectRegistry)).ImplementationInstance);
        Assert.Empty(own.AccountingTypes);
        Assert.Empty(services.Where(d => d.ServiceType == typeof(ICommercialAccountingEffect)));           // no effect is registered as a service either
        Assert.Empty(CommercialComposition.Validate(effective, factory.Services.GetRequiredService<ICommercialPhysicalEffectRegistry>(), accounting));
        // the registry reaches the document service: an approval resolves its (empty) registry from the composition, never a hidden default
        Assert.Contains(services, d => d.ServiceType == typeof(CommercialDocumentService) && d.ImplementationFactory is not null);
    }

    [Fact]
    public async Task The_start_up_check_refuses_an_executing_role_without_its_effect_and_an_effect_for_a_role_0_type()
    {
        var invoiceNoEffect = new CommercialDocumentTypeRegistry(["invoice"], null, null, [("invoice", PhysicalRole.ExecutesInDirectMode)]);
        var ex = await Assert.ThrowsAsync<CommercialCompositionException>(() => new CommercialCompositionCheck(invoiceNoEffect, new CommercialPhysicalEffectRegistry([])).StartAsync(CancellationToken.None));
        Assert.Equal(["executing_role_without_effect:invoice"], ex.Problems);
        var undeclared = await Assert.ThrowsAsync<CommercialCompositionException>(() => new CommercialCompositionCheck(new CommercialDocumentTypeRegistry(["purchase_order"]), new CommercialPhysicalEffectRegistry([])).StartAsync(CancellationToken.None));
        Assert.Equal(["role_not_declared:purchase_order"], undeclared.Problems);   // D-274 (7): omission is refused
        await new CommercialCompositionCheck(new CommercialDocumentTypeRegistry(["purchase_order"], null, null, [("purchase_order", PhysicalRole.None)]), new CommercialPhysicalEffectRegistry([])).StartAsync(CancellationToken.None);
    }
}
