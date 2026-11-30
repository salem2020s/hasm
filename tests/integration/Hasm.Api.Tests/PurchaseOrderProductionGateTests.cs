using Hasm.Api.Company;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Purchasing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Tests;

/// <summary>
/// The activation gate of Phase 3.15 slice S2 (D-286): the PRODUCTION composition registers exactly the purchase order, with no link pair, no short-closable type and no physical effect, and the type has a numbering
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

        var services = new ServiceCollection().AddHasmCommercial();
        var own = Assert.IsAssignableFrom<ICommercialDocumentTypeRegistry>(Assert.Single(services, d => d.ServiceType == typeof(ICommercialDocumentTypeRegistry)).ImplementationInstance);
        Assert.Equal(PurchaseDocumentTypes.PurchaseOrder, Assert.Single(own.Types));
    }
}
