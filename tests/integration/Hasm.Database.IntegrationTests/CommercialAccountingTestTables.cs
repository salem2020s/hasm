namespace Hasm.Database.IntegrationTests;

/// <summary>The four tables of company migration 0049 (Phase 3.13 S4a). Like <see cref="FlowModeTestTables"/>: the old-data migration tests create them as empty placeholders while the old schema is under test and drop them just before the migrator applies 0049.</summary>
internal static class CommercialAccountingTestTables
{
    internal static string[] All { get; } =
    [
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingDraft.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingDraftLine.Table,
        Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersion.Table, Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersionLine.Table,
    ];
}
