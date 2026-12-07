using Npgsql;
using ISR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using TG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingGate;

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
    /// The column list of an EMPTY placeholder table that a migration drill creates for a table of a later migration (the runtime-access check of this build requires the table to exist): plain, except the two tables whose COLUMN-level
    /// UPDATE privileges the check also asks PostgreSQL about (<c>CompanyRuntimePrivileges.ColumnUpdates</c>), which need those columns to exist (the serial register already has them from 0054, a drill below 0054 does not).
    /// </summary>
    internal static string PlaceholderColumns(string table) =>
        table == TB.Table ? $"placeholder integer, {TB.Quantity} numeric, {TB.UpdatedAtUtc} timestamptz"
        : table == ISR.Table ? $"placeholder integer, {ISR.State} smallint, {ISR.WarehouseId} uuid"
        : "placeholder integer";
}
