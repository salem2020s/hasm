using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

public class ReservationWarehouseDeactivationCheckTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly Guid _wh = Guid.NewGuid();
    private StockReservation R(Guid wh, ReservationStatus s = ReservationStatus.Active, int hours = 1) =>
        new(Guid.NewGuid(), Guid.NewGuid(), wh, 1m, s, null, "r", Guid.NewGuid(), T, T.AddHours(hours), null, null, null, null, null, 1);

    [Fact] public void No_rows_allowed() { var v = ReservationWarehouseDeactivationCheck.Check(_wh, [], T); Assert.True(v.Allowed); Assert.Null(v.Code); }
    [Fact] public void Active_holding_refused_with_code_and_count() { var v = ReservationWarehouseDeactivationCheck.Check(_wh, [R(_wh), R(_wh)], T); Assert.False(v.Allowed); Assert.Equal("warehouse_has_active_reservations", v.Code); Assert.Equal(2, v.HoldingCount); }
    [Fact] public void Allowed_after_release() { Assert.True(ReservationWarehouseDeactivationCheck.Check(_wh, [R(_wh, ReservationStatus.Released)], T).Allowed); }
    [Fact] public void Allowed_when_only_expired_remain() { Assert.True(ReservationWarehouseDeactivationCheck.Check(_wh, [R(_wh, hours: 0), R(_wh, hours: -3)], T).Allowed); }
    [Fact] public void Other_warehouse_rows_ignored() { Assert.True(ReservationWarehouseDeactivationCheck.Check(_wh, [R(Guid.NewGuid())], T).Allowed); }
    [Fact] public void Request_file_names_call_site() { var t = File.ReadAllText(Path.Combine(Root(), "docs/evidence/lb-next-b2/n3b/REQUEST-warehouse-deactivation-wiring.md")); Assert.Contains("WarehouseManagementService.DeactivateAsync", t); Assert.Contains("WarehouseManagementService.cs", t); }

    private static string Root() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "docs"))) d = d.Parent; return d!.FullName; }
}
