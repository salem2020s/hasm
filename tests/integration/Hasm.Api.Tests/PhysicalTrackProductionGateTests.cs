using Hasm.Api.Company;
using Hasm.Infrastructure.Commercial;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Tests;

/// <summary>
/// The activation gate of the physical track (Phase 3.13 slice S3a; D-200, D-206, D-215): the PRODUCTION composition registers no physical effect (no document type has one: orders and quotes never do), and the counting hook is the no-op. A change that
/// registers a physical effect in production, or a counter that does something, fails here and must come with 3.13-S3c and the owner's recorded answers. The existing approval tests (<c>CommercialApprovalTests</c> and the rest) stay unchanged
/// and unmodified: nothing in <c>CommercialDocumentService.ApproveAsync</c> was touched, so they are the proof that approval behaves as before.
/// </summary>
public class PhysicalTrackProductionGateTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public void The_production_composition_registers_no_physical_effect_so_no_document_type_has_one()
    {
        var registries = factory.Services.GetServices<ICommercialPhysicalEffectRegistry>().ToList();
        Assert.NotEmpty(registries);
        Assert.All(registries, r => Assert.Empty(r.PhysicalTypes));
        var effective = factory.Services.GetRequiredService<ICommercialPhysicalEffectRegistry>();
        Assert.Empty(effective.PhysicalTypes);
        var types = factory.Services.GetRequiredService<ICommercialDocumentTypeRegistry>();
        Assert.All(types.Types, t => Assert.False(effective.HasPhysicalEffect(t)));                              // whatever types production registers one day, none has a physical effect
        foreach (var t in new[] { "sales_quote", "sales_order", "purchase_order", "sales_invoice", "commercial_test" }) Assert.False(effective.HasPhysicalEffect(t));

        var own = new ServiceCollection().AddHasmCommercial().Where(d => d.ServiceType == typeof(ICommercialPhysicalEffectRegistry)).ToList();
        var registry = Assert.IsAssignableFrom<ICommercialPhysicalEffectRegistry>(Assert.Single(own).ImplementationInstance);
        Assert.Empty(registry.PhysicalTypes);
    }

    [Fact]
    public void The_production_counter_is_the_no_op_and_nothing_else_is_registered_for_it()
    {
        var counters = factory.Services.GetServices<IPostedBusinessTransactionCounter>().ToList();
        Assert.All(counters, c => Assert.IsType<NoOpPostedBusinessTransactionCounter>(c));
        Assert.IsType<NoOpPostedBusinessTransactionCounter>(factory.Services.GetRequiredService<IPostedBusinessTransactionCounter>());
        Assert.Empty(typeof(NoOpPostedBusinessTransactionCounter).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic));   // no state, so no persistence of any kind
    }

    [Fact]
    public void No_physical_effect_implementation_is_registered_in_production_so_the_approval_hook_is_inert()
    {
        Assert.Empty(factory.Services.GetServices<ICommercialPhysicalEffect>());
        var descriptors = new ServiceCollection().AddHasmCommercial();
        Assert.DoesNotContain(descriptors, d => d.ServiceType == typeof(ICommercialPhysicalEffect) || d.ServiceType.IsAssignableTo(typeof(CommercialDirectOutboundEffect)) || (d.ImplementationType?.IsAssignableTo(typeof(CommercialDirectOutboundEffect)) ?? false));   // S3c AND S3d (the delivery effect is a subclass)
        // the approval service is composed WITH the (empty) production registry, so its single guarded hook can never find an effect
        Assert.Contains(descriptors, d => d.ServiceType == typeof(CommercialDocumentService));
        Assert.Empty(factory.Services.GetRequiredService<ICommercialPhysicalEffectRegistry>().PhysicalTypes);
    }

    [Fact]
    public async Task Production_has_no_receipt_valuation_source_and_no_inbound_effect_and_the_inbound_effect_has_no_counting_hook()
    {
        // S3e: the inbound effect takes its amounts only from an explicit IReceiptValuationSource; production registers neither the effect nor a source, so a receipt cannot be approved there
        Assert.Empty(factory.Services.GetServices<IReceiptValuationSource>());
        var descriptors = new ServiceCollection().AddHasmCommercial();
        Assert.DoesNotContain(descriptors, d => d.ServiceType == typeof(IReceiptValuationSource) || d.ServiceType == typeof(CommercialInboundEffect) || d.ImplementationType == typeof(CommercialInboundEffect) || d.ImplementationType == typeof(NoReceiptValuationSource)
            || (d.ImplementationType?.IsAssignableTo(typeof(IReceiptValuationSource)) ?? false));
        // the only source shipped values nothing, so every line would be refused receipt_amount_required
        Assert.Empty(await new NoReceiptValuationSource().ReadAsync(null!, null!));
        // no call site of the counting hook (O-4): the effect cannot even receive a counter
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        Assert.DoesNotContain(typeof(CommercialInboundEffect).GetFields(flags), f => f.FieldType == typeof(IPostedBusinessTransactionCounter));
        Assert.DoesNotContain(typeof(CommercialInboundEffect).GetConstructors().SelectMany(c => c.GetParameters()), p => p.ParameterType == typeof(IPostedBusinessTransactionCounter));
    }
}
