using Hasm.Infrastructure.CommercialAccounting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Tests;

/// <summary>S4d3-5d: the REAL API composition registers the COGS clearing flag as FALSE (production can never enable it); the exact registration expressions are also pinned by a source test (IssueClearingSelectorTests).</summary>
public class InventoryAccountingClearingCompositionTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public void The_production_composition_registers_the_clearing_flag_as_false()
    {
        var options = factory.Services.GetRequiredService<CommercialClearingOptions>();
        Assert.False(options.ClearingEnabled);
        Assert.Same(CommercialClearingOptions.Production, options);
    }
}
