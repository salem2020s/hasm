namespace Hasm.Database.IntegrationTests;

/// <summary>The four tables of company migration 0048 (Phase 3.13 G7). The old-data migration tests create them as empty placeholders while the old schema is under test (the runtime-access check requires every table) and drop them just before the migrator applies 0048.</summary>
internal static class FlowModeTestTables
{
    internal static string[] All { get; } =
    [
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowAnchor.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialTypeFlow.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowModePolicyDraft.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowModePolicy.Table,
    ];
}
