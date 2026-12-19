using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.CommercialSources;
using Hasm.Infrastructure.PrintTemplates.Sources;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hasm.Api.Tests.CloudNightData;

/// <summary>DATA-05: the production print source is built with the shared permission-aware label resolver (journal accounts and the voucher party print code and name where the caller may read them, the id otherwise).</summary>
public class PrintLabelWiringTests(WebApplicationFactory<Program> baseFactory) : IClassFixture<WebApplicationFactory<Program>>
{
    private WebApplicationFactory<Program> Host() => baseFactory.WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Production");
        b.UseSetting("Hasm:Database:Host", "127.0.0.1"); b.UseSetting("Hasm:Database:Port", "5433"); b.UseSetting("Hasm:Database:SystemDatabaseName", "hasm_wiring_unused");
        b.UseSetting("Hasm:Database:Username", "u"); b.UseSetting("Hasm:Database:Password", "p"); b.UseSetting("Hasm:Database:AdminUsername", "a"); b.UseSetting("Hasm:Database:AdminPassword", "p");
        b.UseSetting("Hasm:Database:AllowInsecureTransport", "true"); b.UseSetting("Hasm:Database:CompanyCredentialDirectory", Path.Combine(Path.GetTempPath(), "hasm-wiring-cred-unused"));
    });

    private static string Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Fact]
    public void The_single_label_resolver_of_the_host_is_the_permission_aware_one_and_the_journal_voucher_source_receives_it()
    {
        using var host = Host();
        Assert.IsType<PermissionAwarePrintLabelResolver>(host.Services.GetRequiredService<IPrintLabelResolver>());
        Assert.NotNull(host.Services.GetRequiredService<IPrintDocumentSource>());
        var setup = File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "Company", "PrintSetup.cs"));
        Assert.Contains("new ServicePrintDocumentSource(sp.GetRequiredService<JournalManagementService>(), sp.GetRequiredService<CashVoucherManagementService>(), sp.GetService<Hasm.Infrastructure.PrintTemplates.Sources.IPrintLabelResolver>())", setup);
    }
}

/// <summary>DATA-09: the migration analysis runner is composed with the calendar reader and its enable gate stays OFF; the route is not mapped.</summary>
public class MigrationAnalysisCompositionTests(WebApplicationFactory<Program> baseFactory) : IClassFixture<WebApplicationFactory<Program>>
{
    private WebApplicationFactory<Program> Host() => baseFactory.WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Production");
        b.UseSetting("Hasm:Database:Host", "127.0.0.1"); b.UseSetting("Hasm:Database:Port", "5433"); b.UseSetting("Hasm:Database:SystemDatabaseName", "hasm_wiring_unused");
        b.UseSetting("Hasm:Database:Username", "u"); b.UseSetting("Hasm:Database:Password", "p"); b.UseSetting("Hasm:Database:AdminUsername", "a"); b.UseSetting("Hasm:Database:AdminPassword", "p");
        b.UseSetting("Hasm:Database:AllowInsecureTransport", "true"); b.UseSetting("Hasm:Database:CompanyCredentialDirectory", Path.Combine(Path.GetTempPath(), "hasm-wiring-cred-unused"));
    });

    [Fact]
    public async Task The_runner_is_composed_with_the_calendar_reader_and_answers_not_enabled_before_it_reads_anything()
    {
        using var host = Host();
        Assert.IsType<Hasm.Infrastructure.DataMigration.Reader.CompanyMigrationCalendarReader>(host.Services.GetRequiredService<Hasm.Infrastructure.DataMigration.Reader.IMigrationCalendarSource>());
        var runner = host.Services.GetRequiredService<Hasm.Infrastructure.DataMigration.Reader.MigrationAnalysisRunner>();
        var r = await runner.RunAsync(Guid.NewGuid(), new DateOnly(2027, 1, 1), null, new Hasm.Infrastructure.DataMigration.Reader.AnalysisFiles(null, null, null, null));
        Assert.False(r.IsOk);
        Assert.Equal(Hasm.Infrastructure.DataMigration.Reader.MigrationAnalysisRunner.NotEnabled, r.Code);   // gate OFF: no database was touched (the configured host does not exist)
    }

    [Fact]
    public void No_analysis_route_is_mapped_before_the_0049_authorization()
    {
        using var host = Host();
        var routes = host.Services.GetServices<Microsoft.AspNetCore.Routing.EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>().Select(e => e.RoutePattern.RawText ?? "");
        Assert.DoesNotContain(routes, p => p.Contains("data-migration/analysis", StringComparison.Ordinal));
    }
}
