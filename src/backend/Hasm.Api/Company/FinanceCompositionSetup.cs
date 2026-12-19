using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Source;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Reports;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasm.Api.Company;

/// <summary>
/// CLOUD-NIGHT-FIN integration wiring of components that already existed (FIN-01 to FIN-04, FIN-13): every registration here is inert or fail-closed by default (no receivable document type is registered in production, no gate is opened, no statement source
/// directory is configured). Nothing here posts, opens a gate, adds a permission code or registers a note type (D-049, D-214).
/// </summary>
public static class FinanceCompositionSetup
{
    /// <summary>Configuration key (absolute directory, outside the web root) of the encrypted statement source store. Absent or invalid: no store is composed and statement import keeps answering 501 <c>statement_source_store_not_configured</c>.</summary>
    public const string StatementSourceDirectoryKey = "Reconciliation:StatementSourceDirectory";

    /// <summary>
    /// The enforcement implementation of the 3.16 credit-limit seam under the approved default policy: WARN-ONLY (docs/PHASE-3.17.md Q-R6; D-595 is the L4a licence-limit decision and is NOT the authority for this rule). The outcome is always NotEvaluated, so a document
    /// approves exactly as with the no-op default; the exposure source reads the approved open items of the registered receivable types (an empty set in production). No warning is persisted (the sink is the null sink: a table is a migration request). The Refuse policy is never composed.
    /// </summary>
    public static IServiceCollection AddHasmReceivableCreditLimit(this IServiceCollection services)
    {
        services.TryAddSingleton<ICreditLimitCheck>(sp => new ReceivableCreditLimitCheck(
            new OpenItemExposureSource(sp.GetRequiredService<OpenItemReader>(), sp.GetRequiredService<IReceivableDocumentTypes>().Receivable.ToArray()),
            NullCreditLimitWarningSink.Instance, CreditLimitPolicy.WarnOnly));
        return services;
    }

    /// <summary>The open-items export service (LW-M17); the route authorizes on <c>company.receivables.view</c>, branch scoped.</summary>
    public static IServiceCollection AddHasmOpenItemsExport(this IServiceCollection services)
    {
        services.TryAddSingleton(sp => new OpenItemsExportService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<OpenItemReader>(), sp.GetRequiredService<IReceivableDocumentTypes>(), sp.GetRequiredService<TimeProvider>()));
        return services;
    }

    /// <summary>
    /// The production statement source store and import pipeline (LB-2, V-36 condition 2), composed ONLY when <see cref="StatementSourceDirectoryKey"/> names a usable absolute directory. Otherwise the registered store is the <see cref="NoStatementSourceStore"/> (fail closed, 501).
    /// The store never deletes, replaces or overwrites a retained original.
    /// </summary>
    public static IServiceCollection AddHasmStatementSourceStore(this IServiceCollection services, IConfiguration configuration)
    {
        var directory = configuration[StatementSourceDirectoryKey]?.Trim();
        services.TryAddSingleton(sp => new StatementSourceComposition(Build(directory, sp)));
        services.TryAddSingleton<IStatementSourceStore>(sp => (IStatementSourceStore?)sp.GetRequiredService<StatementSourceComposition>().Store ?? new NoStatementSourceStore());
        return services;
    }

    /// <summary>The composed store (null when not configured or unusable) and the import pipeline built over it; the pipeline exists only with a store.</summary>
    public sealed class StatementSourceComposition(EncryptedStatementSourceStore? store)
    {
        public EncryptedStatementSourceStore? Store { get; } = store;
        public StatementImportPipeline? Pipeline { get; } = store is null ? null : new StatementImportPipeline(store, store);
    }

    private static EncryptedStatementSourceStore? Build(string? directory, IServiceProvider sp)
    {
        if (string.IsNullOrWhiteSpace(directory)) return null;
        try
        {
            // read-only probe (review L-2): a path that is an existing FILE, or an existing directory the process cannot list, fails closed here instead of as a 500 at first use; nothing is created or written
            if (File.Exists(directory)) return null;
            if (Directory.Exists(directory)) _ = Directory.EnumerateFileSystemEntries(directory).FirstOrDefault();
            return new EncryptedStatementSourceStore(directory, sp.GetRequiredService<EnvelopeEncryptor>(), sp.GetRequiredService<EncryptionOptions>());
        }
        catch (Exception ex) when (ex is StatementSourceException or ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or NotSupportedException) { return null; }   // unusable configuration: fail closed (no store, 501)
    }
}
