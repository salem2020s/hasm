using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.DataMigration.Reader;
using Hasm.Infrastructure.Imports;
using Hasm.Infrastructure.Receivables;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasm.Api.Company;

/// <summary>
/// DATA-09 (T-MIG-001): composition of the read-only M2b analysis: the control-configuration snapshot, the reference-data snapshot, the company context (base currency, minor units, multi-currency entitlement) and the company CALENDAR (company time zone and fiscal
/// periods) feed one <see cref="MigrationAnalysisRunner"/> whose enable gate is OFF (<c>migration_analysis_not_enabled</c>: the runner answers before it reads anything). NO route is mapped here: <c>MapMigrationAnalysisEndpoints</c> waits for the exact-hash authorization of the
/// system migration 0049 (WIRING-REQUEST W-1 of lw-m19), and the permission <c>company.migration.analyze</c> is held by no preset. Nothing is written, applied, audited or authorized by this composition.
/// </summary>
public static class MigrationAnalysisSetup
{
    public static IServiceCollection AddHasmMigrationAnalysis(this IServiceCollection services)
    {
        services.TryAddSingleton<IControlConfigurationSource>(sp => new ControlConfigurationReader(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<IAllocatableDocumentTypes>()));
        services.TryAddSingleton<IReferenceDataSource>(sp => new MigrationReferenceDataReader(sp.GetRequiredService<CompanyDatabaseResolver>()));
        services.TryAddSingleton<IMigrationContextProvider>(sp => new CompanyMigrationContextReader(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<IEntitlementPolicy>()));
        services.TryAddSingleton<IMigrationCalendarSource>(sp => new CompanyMigrationCalendarReader(sp.GetRequiredService<CompanyConfigurationService>(), sp.GetRequiredService<CompanyDatabaseResolver>()));
        services.TryAddSingleton(sp => new MigrationAnalysisRunner(sp.GetRequiredService<IControlConfigurationSource>(), sp.GetRequiredService<IReferenceDataSource>(), sp.GetRequiredService<IMigrationContextProvider>(),
            sp.GetRequiredService<ImportOptions>(), enabled: false, calendar: sp.GetRequiredService<IMigrationCalendarSource>()));
        return services;
    }
}
