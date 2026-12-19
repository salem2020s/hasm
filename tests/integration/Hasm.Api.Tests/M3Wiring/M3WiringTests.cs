using Hasm.Infrastructure.PrintTemplates.CommercialSources;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.Sources;
using Hasm.Infrastructure.Reporting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hasm.Api.Tests.M3Wiring;

/// <summary>LB-MASTER-03 wiring (Cloud): report discovery DI and route, cheque print source registration. Composition only, no database is opened.</summary>
public class M3WiringTests(WebApplicationFactory<Program> baseFactory) : IClassFixture<WebApplicationFactory<Program>>
{
    private WebApplicationFactory<Program> Host() => baseFactory.WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Production");
        b.UseSetting("Hasm:Database:Host", "127.0.0.1"); b.UseSetting("Hasm:Database:Port", "5433"); b.UseSetting("Hasm:Database:SystemDatabaseName", "hasm_wiring_unused");
        b.UseSetting("Hasm:Database:Username", "u"); b.UseSetting("Hasm:Database:Password", "p"); b.UseSetting("Hasm:Database:AdminUsername", "a"); b.UseSetting("Hasm:Database:AdminPassword", "p");
        b.UseSetting("Hasm:Database:AllowInsecureTransport", "true"); b.UseSetting("Hasm:Database:CompanyCredentialDirectory", Path.Combine(Path.GetTempPath(), "hasm-wiring-cred-unused"));
    });

    [Fact]
    public void Report_discovery_is_resolvable_and_its_single_route_is_a_protected_GET()
    {
        using var host = Host();
        Assert.NotNull(host.Services.GetRequiredService<ReportDiscoveryService>());
        var routes = host.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Where(e => (e.RoutePattern.RawText ?? "").TrimStart('/').Contains("reports/discovery", StringComparison.Ordinal)).ToList();
        var route = Assert.Single(routes);
        Assert.Equal("api/v1/company/reports/discovery", route.RoutePattern.RawText!.TrimStart('/'));
        Assert.Equal(["GET"], route.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods);
        Assert.NotEmpty(route.Metadata.GetOrderedMetadata<IAuthorizeData>());
        Assert.Null(route.Metadata.GetMetadata<IAllowAnonymous>());
    }

    [Fact]
    public async Task The_cheque_print_source_is_registered_read_only_and_answers_null_without_a_user()
    {
        using var host = Host();
        var sources = host.Services.GetServices<IExtendedPrintSource>().ToList();
        var cheque = Assert.Single(sources, s => s.DocumentType == ExtendedPrintDocumentTypes.Cheque);
        Assert.IsType<ChequePrintSource>(cheque);
        Assert.Equal("cheque", ExtendedPrintDocumentTypes.Cheque);
        Assert.Null(await cheque.LoadAsync(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), false, default));   // no user: nothing is read
        var composite = host.Services.GetRequiredService<IPrintDocumentSource>();
        Assert.Null(await composite.LoadAsync(Guid.NewGuid(), Guid.Empty, "cheque", Guid.NewGuid(), false, default));
        Assert.Same(ChequePrintSource.Layout, host.Services.GetRequiredService<Hasm.Infrastructure.PrintTemplates.IPrintDataDictionaryProvider>().For("cheque"));
    }
}
