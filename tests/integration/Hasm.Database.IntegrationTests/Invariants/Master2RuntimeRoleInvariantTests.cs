using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using FP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalPeriod;
using FR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxRateSource;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using RD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesign;
using RT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringTemplate;
using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-QA-05 LOCAL EVIDENCE (real PostgreSQL; every statement runs on a connection of the ACTUAL per-company runtime role, never the administrator): the grants the role really holds equal the catalogue (no violation, every required access); the tables the new MASTER-02 adapters READ
/// (commercial documents and links, fiscal periods, the ledger tables behind the trial balance, the clearing register, reservations, confirmed FX rate sources, report designs, recurring templates) are readable; and the writes the adapters must never perform are refused by the DATABASE with
/// SQLSTATE 42501: deleting ledger, stock-posting, cost-entry and clearing-register rows, and changing a FROZEN column of a recurring template (the M2-REC-00 correction). No grant, dictionary or privilege file is touched by this class; a missing SELECT would be a NEEDS row, never a grant.
/// </summary>
public class Master2RuntimeRoleInvariantTests : ChainPgTestBase
{
    private static readonly (string Name, string Table)[] Readable =
    [
        ("commercial_document", CD.Table), ("document_link", DL.Table), ("fiscal_period", FP.Table), ("journal_entry", JE.Table), ("journal_line", JL.Table),
        ("clearing_register", SIC.Table), ("stock_reservation", SR.Table), ("fx_rate_source", FR.Table), ("report_design", RD.Table), ("recurring_template", RT.Table),
    ];

    private static readonly (string Name, string Table)[] NeverDeleted = [("journal_entry", JE.Table), ("stock_posting", SP.Table), ("cost_entry", CE.Table), ("clearing_register", SIC.Table)];

    private async Task<bool> Has(NpgsqlConnection conn, string table, string privilege)
    {
        await using var cmd = new NpgsqlCommand($"SELECT has_table_privilege(current_user, '{table}', '{privilege}')", conn);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    [PostgresRoleFact]
    public async Task P01_the_grants_the_runtime_role_holds_equal_the_catalogue_without_any_violation()
    {
        await PrepareInventory();
        await using var runtime = await AsRuntime();
        await AssertGrants(runtime);
        await using var who = new NpgsqlCommand("SELECT current_user", runtime);
        Assert.NotEqual(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), runtime.ConnectionString);
        Assert.StartsWith("hasm_", (string)(await who.ExecuteScalarAsync())!, StringComparison.OrdinalIgnoreCase);   // a company runtime role, not the owner
    }

    [PostgresRoleFact]
    public async Task P02_every_table_the_new_adapters_read_is_selectable_by_the_runtime_role_and_a_real_select_runs()
    {
        await PrepareInventory();
        await using var runtime = await AsRuntime();
        foreach (var (name, table) in Readable)
        {
            Assert.True(await Has(runtime, table, "SELECT"), $"{name}: SELECT is not granted (a NEEDS row, never a grant)");
            var (state, message) = await RunOn(runtime, $"SELECT count(*) FROM {table}");
            Assert.True(state is null, $"{name}: {state} {message}");
        }
    }

    [PostgresRoleFact]
    public async Task P03_deleting_ledger_stock_posting_cost_or_clearing_rows_is_refused_by_the_database_for_the_runtime_role()
    {
        await PrepareInventory();
        await using var runtime = await AsRuntime();
        foreach (var (name, table) in NeverDeleted)
        {
            Assert.False(await Has(runtime, table, "DELETE"), $"{name}: DELETE is granted");
            Assert.False(await Has(runtime, table, "TRUNCATE"), $"{name}: TRUNCATE is granted");
            var (state, _) = await RunOn(runtime, $"DELETE FROM {table} WHERE false");
            Assert.Equal(Privilege, state);
        }
    }

    [PostgresRoleFact]
    public async Task P04_a_frozen_recurring_template_column_cannot_be_updated_by_the_runtime_role_while_the_mutable_columns_can()
    {
        await PrepareInventory();
        await using var runtime = await AsRuntime();
        foreach (var frozen in new[] { RT.DocumentType, RT.Unit, RT.Every, RT.StartDate, RT.TimeZone, RT.CreatedBy, RT.CreatedAtUtc })
        {
            Assert.False(await HasColumn(runtime, frozen), $"frozen column {frozen} is updatable");
            Assert.Equal(Privilege, (await RunOn(runtime, $"UPDATE {RT.Table} SET {frozen} = {frozen} WHERE false")).State);
        }
        foreach (var mutable in new[] { RT.EndDate, RT.PayloadReference, RT.IsPaused, RT.PausedAtUtc, RT.PausedBy, RT.Revision, RT.UpdatedBy, RT.UpdatedAtUtc })
        {
            Assert.True(await HasColumn(runtime, mutable), $"mutable column {mutable} is not updatable");
            Assert.Null((await RunOn(runtime, $"UPDATE {RT.Table} SET {mutable} = {mutable} WHERE false")).State);
        }
    }

    private async Task<bool> HasColumn(NpgsqlConnection conn, string column)
    {
        await using var cmd = new NpgsqlCommand($"SELECT has_column_privilege(current_user, '{RT.Table}', '{column}', 'UPDATE')", conn);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }
}
