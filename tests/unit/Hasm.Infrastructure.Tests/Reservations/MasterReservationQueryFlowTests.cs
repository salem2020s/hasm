using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>M-RES-04: the service listing applies the B2 query spec (scope before total and paging) over the reference in-memory store.</summary>
public class MasterReservationQueryFlowTests
{
    private static readonly Guid Co = Guid.NewGuid(), Reader = Guid.NewGuid(), Admin = Guid.NewGuid(), W1 = Guid.NewGuid(), W2 = Guid.NewGuid(), W3 = Guid.NewGuid(), I1 = Guid.NewGuid(), I2 = Guid.NewGuid();
    private DateTimeOffset _now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly InMemoryReservationStore _store;
    private readonly MasterResAccess _access = new();
    private readonly ReservationService _svc;

    public MasterReservationQueryFlowTests()
    {
        _store = new InMemoryReservationStore(() => _now);
        foreach (var w in new[] { W1, W2, W3 }) { _store.SetWarehouse(w, true); foreach (var i in new[] { I1, I2 }) { _store.SetItem(i, new ItemFacts(true, true, false, false)); _store.SetOnHand(i, w, 1000m); } }
        foreach (var w in new[] { W1, W2, W3 }) { _access.Grant(Admin, ReservationPermissions.Create, w); _access.Grant(Admin, ReservationPermissions.View, w); }
        _access.Grant(Reader, ReservationPermissions.View, W1, W2);
        _svc = new ReservationService(_store, _access, new ConstantReservationPolicy(), new ReservationGate(true));
    }

    private async Task Reserve(Guid item, Guid wh, decimal qty, int minuteOffset)
    {
        _now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero).AddMinutes(minuteOffset);
        var r = await _svc.CreateAsync(Admin, Co, new ReservationRequest(item, wh, qty, null, "test", null, null));
        Assert.True(r.IsOk, r.Code);
    }

    private async Task Seed()
    {
        await Reserve(I1, W1, 1m, 0); await Reserve(I2, W1, 2m, 1); await Reserve(I1, W2, 3m, 2); await Reserve(I1, W3, 4m, 3); await Reserve(I2, W3, 5m, 4);
        _now = new DateTimeOffset(2026, 12, 15, 11, 0, 0, TimeSpan.Zero);
    }

    [Fact] public async Task Total_and_pages_count_only_the_callers_warehouses()
    {
        await Seed();
        var all = (await _svc.ListAsync(Reader, Co, null, null, false, 0, 50)).Value!;
        Assert.Equal(3, all.Total); Assert.All(all.Items, r => Assert.NotEqual(W3, r.WarehouseId));
        var page = (await _svc.ListAsync(Reader, Co, null, null, false, 1, 1)).Value!;
        Assert.Equal(3, page.Total); Assert.Single(page.Items);   // the total is the scoped total, not 5
        Assert.Equal(5, (await _svc.ListAsync(Admin, Co, null, null, false, 0, 50)).Value!.Total);
    }

    [Fact] public async Task An_out_of_scope_warehouse_is_indistinguishable_from_an_empty_permitted_one()
    {
        await Seed();
        var outOfScope = (await _svc.ListAsync(Reader, Co, null, W3, false, 0, 50)).Value!;           // exists, not permitted
        var unknown = (await _svc.ListAsync(Reader, Co, null, Guid.NewGuid(), false, 0, 50)).Value!;  // does not exist
        var permittedEmpty = (await _svc.ListAsync(Reader, Co, Guid.NewGuid(), W1, false, 0, 50)).Value!;   // permitted warehouse, item without rows
        foreach (var p in new[] { outOfScope, unknown, permittedEmpty }) { Assert.Empty(p.Items); Assert.Equal(0, p.Total); }
    }

    [Fact] public async Task Caller_with_no_viewable_warehouse_is_denied_and_paging_bounds_are_refused()
    {
        await Seed();
        Assert.Equal(Hasm.Infrastructure.CompanyConfiguration.ConfigStatus.Forbidden, (await _svc.ListAsync(Guid.NewGuid(), Co, null, null, false, 0, 10)).Status);
        foreach (var (o, l) in new[] { (-1, 10), (0, 0), (0, ReservationQuerySpec.MaxLimit + 1) })
        {
            var r = await _svc.ListAsync(Reader, Co, null, null, false, o, l);
            Assert.Equal(Hasm.Infrastructure.CompanyConfiguration.ConfigStatus.Invalid, r.Status); Assert.Equal(ReservationQuerySpec.InvalidPaging, r.Fields![0].Code);
        }
        Assert.Equal(ReservationCodes.NotEnabled, (await new ReservationService(_store, _access, new ConstantReservationPolicy(), new ReservationGate()).ListAsync(Reader, Co, null, null, false, 0, 10)).Code);
    }

    [Fact] public async Task Active_only_keeps_holding_rows_at_the_store_instant_and_item_filter_applies()
    {
        await Seed();
        _now = new DateTimeOffset(2026, 12, 16, 10, 2, 0, TimeSpan.Zero);   // 24h default: the first two expire (boundary 12-16 10:00 and 10:01), W2's (10:02) is exactly at its boundary
        var active = (await _svc.ListAsync(Reader, Co, null, null, true, 0, 50)).Value!;
        Assert.Empty(active.Items);   // all three Reader-visible rows are due at or before the instant
        _now = new DateTimeOffset(2026, 12, 16, 10, 1, 30, TimeSpan.Zero);
        var some = (await _svc.ListAsync(Reader, Co, null, null, true, 0, 50)).Value!;
        Assert.Single(some.Items); Assert.Equal(W2, some.Items[0].WarehouseId);
        Assert.Equal(2, (await _svc.ListAsync(Reader, Co, I1, null, false, 0, 50)).Value!.Total);   // I1 in W1 and W2
    }

    [Fact] public async Task Service_and_reference_spec_agree_on_scope_total_and_membership()
    {
        await Seed();
        var all = (await _svc.ListAsync(Admin, Co, null, null, false, 0, 200)).Value!.Items;
        foreach (var (item, wh, active) in new (Guid?, Guid?, bool)[] { (null, null, false), (I1, null, false), (null, W1, true), (I2, W3, false) })
        {
            var permitted = (await _access.WarehousesAsync(Reader, Co, ReservationPermissions.View, default));
            var spec = ReservationQuerySpec.Apply(ReservationQuerySpec.Build(permitted, wh, item, active, 0, 200), all, _now);
            var viaService = (await _svc.ListAsync(Reader, Co, item, wh, active, 0, 200)).Value!;
            Assert.Equal(spec.Total, viaService.Total);
            Assert.Equal(spec.Items.Select(r => r.Id).Order(), viaService.Items.Select(r => r.Id).Order());   // same membership; the store defines the order (see n3/PROGRESS.md finding)
        }
    }
}
