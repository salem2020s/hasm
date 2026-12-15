using Hasm.Api.Company;
using Hasm.Infrastructure.PrintTemplates.Sources;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hasm.Api.Tests;

/// <summary>Program.cs registers the print sources; a test or host that composes them again must not register a second commercial source (the composite refuses a document type registered twice).</summary>
public class PrintCommercialSourceRegistrationTests
{
    [Fact]
    public void Registering_the_commercial_print_source_twice_registers_it_once()
    {
        var once = new ServiceCollection();
        once.AddHasmCommercialPrintSource();
        var twice = new ServiceCollection();
        twice.AddHasmCommercialPrintSource();
        twice.AddHasmCommercialPrintSource();
        Assert.Equal(once.Count(d => d.ServiceType == typeof(IExtendedPrintSource)), twice.Count(d => d.ServiceType == typeof(IExtendedPrintSource)));
        Assert.Equal(1, twice.Count(d => d.ServiceType == typeof(IExtendedPrintSource)));
    }
}
