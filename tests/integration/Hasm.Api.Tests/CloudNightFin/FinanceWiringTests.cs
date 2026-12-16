using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Api;
using Hasm.Infrastructure.BankReconciliation.Source;
using Hasm.Infrastructure.Cheques.Register;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Allocation;
using Hasm.Infrastructure.Receivables.Reports;
using Hasm.Infrastructure.Sales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hasm.Api.Tests.CloudNightFin;

/// <summary>
/// CLOUD-NIGHT-FIN integration wiring (FIN-01/02/03/10/11/13) over the REAL host composition, no database: the routes exist and require authorization, every gate is composed in its CLOSED state, the credit-limit check is the warn-only enforcement,
/// no receivable type and no note type is registered, and the statement source store exists only when its directory is configured. Authorization, company scope and refusal over a real session are the PostgreSQL facts of
/// <c>Hasm.Database.IntegrationTests.CloudNightFin.FinanceWiringEndpointTests</c>.
/// </summary>
public class FinanceWiringTests(WebApplicationFactory<Program> baseFactory) : IClassFixture<WebApplicationFactory<Program>>
{
    /// <summary>The real Program composition with a syntactically valid (never connected) database configuration, so the services that need the resolver can be built.</summary>
    private static WebApplicationFactory<Program> Host(WebApplicationFactory<Program> f, string? statementDirectory = null) => f.WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Production");
        b.UseSetting("Hasm:Database:Host", "127.0.0.1"); b.UseSetting("Hasm:Database:Port", "5433"); b.UseSetting("Hasm:Database:SystemDatabaseName", "hasm_wiring_unused");
        b.UseSetting("Hasm:Database:Username", "u"); b.UseSetting("Hasm:Database:Password", "p"); b.UseSetting("Hasm:Database:AdminUsername", "a"); b.UseSetting("Hasm:Database:AdminPassword", "p");
        b.UseSetting("Hasm:Database:AllowInsecureTransport", "true"); b.UseSetting("Hasm:Database:CompanyCredentialDirectory", Path.Combine(Path.GetTempPath(), "hasm-wiring-cred-unused"));
        if (statementDirectory is not null) b.UseSetting(FinanceCompositionSetup.StatementSourceDirectoryKey, statementDirectory);
    });

    private readonly WebApplicationFactory<Program> factory = Host(baseFactory);

    private static readonly string[] WiredRoutes =
    [
        "GET /api/v1/company/receivables/open-items", "GET /api/v1/company/receivables/ageing", "GET /api/v1/company/receivables/open-items/export",
        "GET /api/v1/company/receivables/allocation-suggestion", "GET /api/v1/company/receivables/allocations/{id}", "GET /api/v1/company/receivables/documents/{documentId}/allocations",
        "POST /api/v1/company/receivables/allocations", "POST /api/v1/company/receivables/allocations/{id}/approve",
        "POST /api/v1/company/receivables/allocations/{id}/unallocation-requests", "POST /api/v1/company/receivables/allocation-unallocations/{id}/approve",
        "POST /api/v1/company/cheques", "POST /api/v1/company/cheques/{id}/transitions",
    ];

    private IEnumerable<(string Key, RouteEndpoint Endpoint)> Routes() =>
        factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(m => ($"{m.ToUpperInvariant()} /{(e.RoutePattern.RawText ?? "").Trim('/')}", e)));

    [Fact]
    public void Every_wired_finance_route_exists_exactly_once_and_requires_authorization()
    {
        var all = Routes().ToList();
        foreach (var key in WiredRoutes)
        {
            var hits = all.Where(r => r.Key == key).ToList();
            Assert.True(hits.Count == 1, $"{key}: {hits.Count} registrations; cheque routes: {string.Join(" | ", all.Where(r => r.Key.Contains("cheques")).Select(r => r.Key))}");
            Assert.NotEmpty(hits[0].Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>());
            Assert.Null(hits[0].Endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        }
    }

    [Fact]
    public void The_cheque_write_routes_and_the_allocation_write_routes_are_the_only_new_mutating_finance_routes_and_carry_the_action_body_limit()
    {
        var writes = Routes().Where(r => r.Key.StartsWith("POST /api/v1/company/cheques", StringComparison.Ordinal) || r.Key.StartsWith("POST /api/v1/company/receivables", StringComparison.Ordinal)).ToList();
        Assert.Equal(6, writes.Count);
        Assert.All(writes, r => Assert.Equal(16 * 1024, r.Endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata>()?.MaxRequestBodySize));
        Assert.DoesNotContain(Routes(), r => r.Key.StartsWith("PUT /api/v1/company/cheques", StringComparison.Ordinal) || r.Key.StartsWith("DELETE /api/v1/company/cheques", StringComparison.Ordinal));
    }

    [Fact]
    public void Production_composes_every_write_gate_closed_and_the_approval_authority_denying_everyone()
    {
        var sp = factory.Services;
        Assert.False(sp.GetRequiredService<IChequeWriteGate>().IsOpen);
        Assert.IsType<ClosedChequeWriteGate>(sp.GetRequiredService<IChequeWriteGate>());
        Assert.False(sp.GetRequiredService<IAllocationWriteGate>().IsOpen);
        Assert.IsType<ClosedAllocationWriteGate>(sp.GetRequiredService<IAllocationWriteGate>());
        Assert.IsType<UnavailableAllocationApprovalAuthority>(sp.GetRequiredService<IAllocationApprovalAuthority>());
        Assert.NotNull(sp.GetRequiredService<AuthorizedChequeService>());
        Assert.NotNull(sp.GetRequiredService<AuthorizedAllocationService>());
    }

    [Fact]
    public void No_receivable_payable_allocatable_or_note_type_is_registered_in_production()
    {
        var sp = factory.Services;
        Assert.Empty(sp.GetRequiredService<IReceivableDocumentTypes>().Receivable);
        Assert.Empty(sp.GetRequiredService<IReceivableDocumentTypes>().Payable);
        Assert.IsType<NoAllocatableDocumentTypes>(sp.GetRequiredService<IAllocatableDocumentTypes>());
        var registry = sp.GetRequiredService<Hasm.Infrastructure.Commercial.ICommercialDocumentTypeRegistry>();
        foreach (var note in ReceivableNoteTypes.All) Assert.False(registry.IsRegistered(note), $"{note} must not be registered (D-049)");
    }

    [Fact]
    public async Task The_credit_limit_check_is_the_warn_only_enforcement_and_never_refuses()
    {
        var sp = factory.Services;
        var check = Assert.IsType<ReceivableCreditLimitCheck>(sp.GetRequiredService<ICreditLimitCheck>());
        // BEHAVIOURAL pin (review M-1): limit 1 against a gross total of 100 with no receivable types registered (empty exposure, no database connection) is an EXCEEDED decision; under WarnOnly the outcome is NotEvaluated
        // and nothing throws, under the Refuse policy the very same call throws CreditLimitExceededException (so a mutation of the production composition to Refuse fails this fact).
        var request = new CreditLimitRequest(Guid.NewGuid(), "sales_invoice", Guid.NewGuid(), Guid.NewGuid(), Hasm.Infrastructure.Parties.PartyPaymentMode.Credit, 1m, 100m, "JOD", "JOD", 1m);
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await check.DecideAsync(Guid.NewGuid(), request, CancellationToken.None));
        // the detector itself is live: a Refuse policy over the same exposure source is refused for this request
        var refusing = new ReceivableCreditLimitCheck(new OpenItemExposureSource(sp.GetRequiredService<OpenItemReader>(), sp.GetRequiredService<IReceivableDocumentTypes>().Receivable.ToArray()), NullCreditLimitWarningSink.Instance, CreditLimitPolicy.Refuse);
        await Assert.ThrowsAsync<CreditLimitExceededException>(() => refusing.DecideAsync(Guid.NewGuid(), request, CancellationToken.None));
        Assert.NotNull(sp.GetRequiredService<OpenItemsExportService>());
        // the Refuse policy is never composed by the product (Q-R6 default: record and warn): the registration names only the WarnOnly policy
        var text = File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "Company", "FinanceCompositionSetup.cs"));
        Assert.Contains("CreditLimitPolicy.WarnOnly", text);
        Assert.DoesNotContain("CreditLimitPolicy.Refuse", text);
    }

    [Fact]
    public void Without_a_configured_directory_no_statement_store_exists_and_import_stays_501()
    {
        var sp = factory.Services;
        Assert.IsType<NoStatementSourceStore>(sp.GetRequiredService<IStatementSourceStore>());
        Assert.False(StatementSourceStoreProbe.IsConfigured(sp.GetRequiredService<IStatementSourceStore>()));
        var composition = sp.GetRequiredService<FinanceCompositionSetup.StatementSourceComposition>();
        Assert.Null(composition.Store);
        Assert.Null(composition.Pipeline);
    }

    [Fact]
    public void An_absolute_configured_directory_composes_the_encrypted_store_and_the_pipeline_and_a_relative_one_fails_closed()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hasm-stmt-" + Guid.NewGuid().ToString("N"));
        using var good = Host(baseFactory, dir);
        var store = good.Services.GetRequiredService<IStatementSourceStore>();
        Assert.IsType<EncryptedStatementSourceStore>(store);
        Assert.True(StatementSourceStoreProbe.IsConfigured(store));
        Assert.NotNull(good.Services.GetRequiredService<FinanceCompositionSetup.StatementSourceComposition>().Pipeline);

        using var bad = Host(baseFactory, "relative/path");
        Assert.IsType<NoStatementSourceStore>(bad.Services.GetRequiredService<IStatementSourceStore>());
        Assert.Null(bad.Services.GetRequiredService<FinanceCompositionSetup.StatementSourceComposition>().Pipeline);
    }

    [Fact]
    public void A_configured_path_that_is_an_existing_file_fails_closed_at_composition_and_writes_nothing()
    {
        var file = Path.Combine(Path.GetTempPath(), "hasm-stmt-file-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(file, "x");
        try
        {
            using var host = Host(baseFactory, file);
            Assert.IsType<NoStatementSourceStore>(host.Services.GetRequiredService<IStatementSourceStore>());
            Assert.Null(host.Services.GetRequiredService<FinanceCompositionSetup.StatementSourceComposition>().Pipeline);
            Assert.Equal("x", File.ReadAllText(file));
        }
        finally { File.Delete(file); }
    }

    private static string Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
