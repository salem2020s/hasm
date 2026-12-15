using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Pins the runtime privilege rows of company migration 0078 (reviews D4-M1, D5-L1): without the SELECT row on the reservation table every outflow, whose posting guard reads it, would raise 42501 once the migration is applied.
/// The completeness facts walk every table of the 0078 dictionary and the registered schema map, so a table dropped from the map or from the privilege catalogue fails here. No database.
/// </summary>
public class StockReservationRuntimePrivilegesTests
{
    private static readonly string[] Tables0078 =
    [
        CompanySchema.StockReservation.Table, CompanySchema.ReservationResolutionRequest.Table, CompanySchema.ReservationResolution.Table, CompanySchema.ReservationResolutionItem.Table,
    ];

    [Fact]
    public void Every_0078_table_has_a_privilege_row_with_select_and_insert_and_never_update_delete_or_truncate()
    {
        foreach (var table in Tables0078)
        {
            var row = Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == table);
            Assert.Contains("SELECT", row.Privileges);
            Assert.Contains("INSERT", row.Privileges);
            Assert.DoesNotContain("DELETE", row.Privileges);
            Assert.DoesNotContain("TRUNCATE", row.Privileges);
            Assert.DoesNotContain("UPDATE", row.Privileges);
        }
    }

    [Fact]
    public void Every_0078_table_is_registered_in_the_schema_map_so_the_completeness_tests_see_it()
    {
        // removing the dictionary concatenation from CompanySchema.Map makes this fail (D5-M1 a, D5-L1)
        var mapped = CompanySchema.Map.Where(kv => !kv.Key.Contains('.')).Select(kv => kv.Value).ToHashSet();
        foreach (var table in Tables0078) Assert.Contains(table, mapped);
    }

    [Fact]
    public void The_reservation_table_changes_only_the_release_columns()
    {
        var cols = Assert.Single(CompanyRuntimePrivileges.ColumnUpdates, t => t.Table == CompanySchema.StockReservation.Table).Columns;
        string[] expected = [CompanySchema.StockReservation.Status, CompanySchema.StockReservation.ReleasedBy, CompanySchema.StockReservation.ReleasedAtUtc, CompanySchema.StockReservation.ReleaseKind, CompanySchema.StockReservation.ReleaseReason, CompanySchema.StockReservation.ResolutionRef, CompanySchema.StockReservation.Revision];
        Assert.Equal(expected.OrderBy(x => x), cols.OrderBy(x => x));
        Assert.DoesNotContain(CompanySchema.StockReservation.Quantity, cols);
        Assert.DoesNotContain(CompanySchema.StockReservation.ExpiresAtUtc, cols);
    }
}
