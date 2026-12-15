using Hasm.Infrastructure.Inventory.Reservations;
using Xunit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// N7-T4 invariants of stock reservations (0078 candidate rules; D-662, D-665, D-667). STATUS: PENDING-CLOUD for PostgreSQL. Schema 0078 is not installed in any test base and the physical-name constants (CompanySchema.StockReservation) exist only as a candidate,
/// so this class cannot yet run against PostgreSQL. It is written as a store CONTRACT: <see cref="CreateStore"/> returns the in-memory fake today (plain facts, no PostgreSQL needed, nothing skipped), and Cloud overrides ONLY that factory (a derived class over the SQL
/// store) once 0078 is installed, so the same invariants then run against the database with the strict wrapper. Nothing here posts and no real reversal poster is used (the real poster is Cloud).
/// </summary>
public class ReservationResolutionInvariantTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly Guid _item = Guid.NewGuid(), _wh = Guid.NewGuid(), _user = Guid.NewGuid();

    protected virtual IReservationStore CreateStore(Guid item, Guid warehouse, decimal onHand)
    {
        var s = new InMemoryReservationStore(() => T0);
        s.SetItem(item, new ItemFacts(true, true, false, false)); s.SetWarehouse(warehouse, true); s.SetOnHand(item, warehouse, onHand);
        return s;
    }

    private StockReservation Row(decimal qty, string? key = null, Guid? by = null) =>
        new(Guid.NewGuid(), _item, _wh, qty, ReservationStatus.Active, null, "r", by ?? _user, T0, T0.AddHours(24), null, null, null, key, key is null ? null : "fp", 1);

    /// <summary>The reservation procedure the service performs: under the position lock, refuse what the available stock cannot cover, otherwise insert.</summary>
    private static Task<bool> Reserve(IReservationStore s, StockReservation r) =>
        s.WithPositionLockAsync(r.ItemId, r.WarehouseId, async p =>
        {
            if (r.IdempotencyKey is not null && await p.FindByKeyAsync(r.CreatedBy, r.IdempotencyKey, default) is not null) return false;
            if (await p.ActiveSumAsync(default) + r.Quantity > await p.OnHandAsync(default)) return false;
            return await p.InsertAsync(r, new ReservationAuditEntry(ReservationAuditEvents.Created, r.CreatedBy, r.Id, "x"), default);
        }, default);

    [Fact]
    public async Task Racing_reservations_never_commit_more_than_the_on_hand_quantity()
    {
        var s = CreateStore(_item, _wh, 10m);
        var rows = Enumerable.Range(0, 16).Select(_ => Row(2m, by: Guid.NewGuid())).ToList();
        var ok = await Task.WhenAll(rows.Select(r => Task.Run(() => Reserve(s, r))));
        Assert.Equal(5, ok.Count(x => x));
        var committed = await s.WithPositionLockAsync(_item, _wh, p => p.ActiveSumAsync(default), default);
        Assert.Equal(10m, committed);
    }

    [Fact]
    public async Task Racing_creations_with_one_idempotency_key_of_one_creator_store_exactly_one_row()
    {
        var s = CreateStore(_item, _wh, 100m);
        var ok = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => Reserve(s, Row(1m, key: "same")))));
        Assert.Equal(1, ok.Count(x => x));
        Assert.Equal(1m, await s.WithPositionLockAsync(_item, _wh, p => p.ActiveSumAsync(default), default));
    }

    [Fact]
    public async Task Racing_releases_of_one_reservation_succeed_once_and_free_the_quantity_once()
    {
        var s = CreateStore(_item, _wh, 10m);
        var r = Row(4m);
        Assert.True(await Reserve(s, r));
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => s.ReleaseIfActiveAsync(r.Id, _user, "done", new ReservationAuditEntry(ReservationAuditEvents.Released, _user, r.Id, "x"), default))));
        Assert.Equal(1, results.Count(x => x is not null));
        Assert.Equal(0m, await s.WithPositionLockAsync(_item, _wh, p => p.ActiveSumAsync(default), default));
        var stored = (await s.GetAsync(r.Id, default))!;
        Assert.Equal((ReservationStatus.Released, 2L), (stored.Status, stored.Revision));
    }

    [Fact]
    public async Task A_released_reservation_is_final_and_its_row_is_never_removed()
    {
        var s = CreateStore(_item, _wh, 10m);
        var r = Row(1m);
        Assert.True(await Reserve(s, r));
        Assert.NotNull(await s.ReleaseIfActiveAsync(r.Id, _user, "done", new ReservationAuditEntry(ReservationAuditEvents.Released, _user, r.Id, "x"), default));
        Assert.Null(await s.ReleaseIfActiveAsync(r.Id, _user, "again", new ReservationAuditEntry(ReservationAuditEvents.Released, _user, r.Id, "x"), default));
        Assert.NotNull(await s.GetAsync(r.Id, default));
        if (s is InMemoryReservationStore mem) Assert.Throws<ReservationRuleViolationException>(() => mem.Delete(r.Id));
    }

    [Fact]
    public async Task Work_that_fails_after_an_insert_leaves_neither_a_row_nor_an_audit_entry()
    {
        var s = CreateStore(_item, _wh, 10m);
        var r = Row(1m);
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.WithPositionLockAsync<int>(_item, _wh, async p =>
        {
            await p.InsertAsync(r, new ReservationAuditEntry(ReservationAuditEvents.Created, _user, r.Id, "x"), default);
            throw new InvalidOperationException("boom");
        }, default));
        Assert.Null(await s.GetAsync(r.Id, default));
        Assert.Equal(0m, await s.WithPositionLockAsync(_item, _wh, p => p.ActiveSumAsync(default), default));
    }
}
