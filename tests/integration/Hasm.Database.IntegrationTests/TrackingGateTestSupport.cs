using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using ISR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingLine;
using TG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingGate;
using TR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingReconcile;
using PLN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlan;
using EPM = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochMember;
using EPL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochEntryLineage;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// TEST-ONLY helper that turns the tracking activation gate (Phase 3.8C S2a, plan section 3 rule 4 and "Gate safety") ON or OFF for a disposable test company, through the guarded database function, as the
/// database OWNER on the isolated test cluster. It lives in this test assembly only: no production assembly references it or the function (a source-scan unit test asserts that), the function is granted to no runtime
/// role (a PostgreSQL test as the runtime role asserts it), and the slices S2c to S2e use it to run their behaviour tests with the gate ON.
/// </summary>
internal static class TrackingGateTestSupport
{
    internal static async Task SetAsync(string ownerCompanyConnectionString, bool active)
    {
        await using var conn = new NpgsqlConnection(ownerCompanyConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT {TG.FnSet}(@a)", conn);
        cmd.Parameters.AddWithValue("a", active);
        await cmd.ExecuteScalarAsync();
    }

    /// <summary>
    /// TEST-ONLY (owner statements on the isolated test cluster): switches the three deferred reconciliation triggers of company migration 0057 (Phase 3.8C S2b) OFF for one disposable test company, so that a test of an EARLIER slice
    /// (the S1b registers, the S2a ledger guards, the S2.0 engine opt-in) can write tracking rows or opted-in cost entries without a matching cost position: those tests pin the guards of their own slice, the S2b tests pin the
    /// reconciliation itself with the triggers ON. A migration can never do this (the migration guard refuses trigger switching of this form outside its own re-enable rule); production code never references it.
    /// </summary>
    internal static string DisableReconciliationSql =>
        $"ALTER TABLE {TE.Table} DISABLE TRIGGER {TR.TrEntry}; ALTER TABLE {TB.Table} DISABLE TRIGGER {TR.TrBalance}; ALTER TABLE {CE.Table} DISABLE TRIGGER {TR.TrCost}";

    /// <summary>TEST-ONLY: the inverse of <see cref="DisableReconciliationSql"/> (the owner switches the three triggers of 0057 back on).</summary>
    internal static string EnableReconciliationSql =>
        $"ALTER TABLE {TE.Table} ENABLE TRIGGER {TR.TrEntry}; ALTER TABLE {TB.Table} ENABLE TRIGGER {TR.TrBalance}; ALTER TABLE {CE.Table} ENABLE TRIGGER {TR.TrCost}";

    /// <summary>
    /// The column list of an EMPTY placeholder table that a migration drill creates for a table of a later migration (the runtime-access check of this build requires the table to exist): plain, except the two tables whose COLUMN-level
    /// UPDATE privileges the check also asks PostgreSQL about (<c>CompanyRuntimePrivileges.ColumnUpdates</c>), which need those columns to exist (the serial register already has them from 0054, a drill below 0054 does not); S2b: the balance and serial placeholders also carry the item and warehouse columns that the extended ReconcileAsync reads.
    /// </summary>
    internal static string PlaceholderColumns(string table) =>
        table == TB.Table ? $"placeholder integer, {TB.Quantity} numeric, {TB.UpdatedAtUtc} timestamptz, {TB.ItemId} uuid, {TB.WarehouseId} uuid"
        : table == TL.Table ? $"placeholder integer, {TL.DocumentId} uuid, {TL.LineNo} integer, {TL.DocumentRevision} bigint, {TL.ItemId} uuid, {TL.LotCode} varchar, {TL.SerialNo} varchar, {TL.ManufacturedOn} date, {TL.ExpiresOn} date, {TL.BaseQuantity} numeric"   // S2c: the document read selects the tracking details
        : table == TG.Table ? $"placeholder integer, {TG.Id} smallint, {TG.Active} boolean"                                                                                                                                                              // S2c: the receipt validation reads the gate
        // company 0078: the costing posting guard (SqlReservedStockReader) reads these columns of the reservation table in every outflow, so a drill below 0078 needs them on the placeholder (else 42703)
        : table == CompanySchema.StockReservation.Table ? $"placeholder integer, {CompanySchema.StockReservation.Id} uuid, {CompanySchema.StockReservation.ItemId} uuid, {CompanySchema.StockReservation.WarehouseId} uuid, {CompanySchema.StockReservation.Quantity} numeric, {CompanySchema.StockReservation.Status} smallint, {CompanySchema.StockReservation.ExpiresAtUtc} timestamptz, {CompanySchema.StockReservation.ReleasedBy} uuid, {CompanySchema.StockReservation.ReleasedAtUtc} timestamptz, {CompanySchema.StockReservation.ReleaseKind} smallint, {CompanySchema.StockReservation.ReleaseReason} text, {CompanySchema.StockReservation.ResolutionRef} uuid, {CompanySchema.StockReservation.Revision} bigint"
        : table == CompanySchema.TrackingReassignment.Table || CommercialAccountingTestTables.Since0072.Contains(table) && CompanyRuntimePrivileges.ColumnUpdates.Any(c => c.Table == table) ? "placeholder integer, " + string.Join(", ", CompanyRuntimePrivileges.ColumnUpdates.Single(c => c.Table == table).Columns.Select(c => c + " integer"))
        : table == ISR.Table ? $"placeholder integer, {ISR.State} smallint, {ISR.WarehouseId} uuid, {ISR.ItemId} uuid"
        // 3.8D E2c: the ordinary posting, reversal and readers now ask these tables (empty until a plan or an epoch exists), so a drill below company migration 0036 needs the columns they read
        : table == PLN.Table ? $"placeholder integer, {PLN.Id} uuid, {PLN.DocumentId} uuid, {PLN.Status} smallint"
        : table == EPM.Table ? $"placeholder integer, {EPM.OperationId} uuid"
        : table == EPL.Table ? $"placeholder integer, {EPL.OriginalEntryId} bigint"
        : "placeholder integer";
}
