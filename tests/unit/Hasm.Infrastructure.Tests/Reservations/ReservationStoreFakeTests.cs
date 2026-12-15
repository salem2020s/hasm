using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>N3-T1: the in-memory store enforces the 0078 candidate's reservation rules (R79_01 insert rules, R79_02 status machine/expiry, R79_03 delete refusal and idempotency).</summary>
public class ReservationStoreFakeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly Guid _item = Guid.NewGuid(), _wh = Guid.NewGuid(), _user = Guid.NewGuid();
    private DateTimeOffset _now = T0;
    private readonly InMemoryReservationStore _s;

    public ReservationStoreFakeTests()
    {
        _s = new InMemoryReservationStore(() => _now);
        _s.SetItem(_item, new ItemFacts(true, true, false, false)); _s.SetWarehouse(_wh, true); _s.SetOnHand(_item, _wh, 10);
    }

    private StockReservation Row(decimal qty = 2, TimeSpan? ttl = null, string? key = null, Guid? by = null, string reason = "r") =>
        new(Guid.NewGuid(), _item, _wh, qty, ReservationStatus.Active, null, reason, by ?? _user, _now, _now + (ttl ?? TimeSpan.FromHours(24)), null, null, null, key, key is null ? null : "fp", 1);

    private Task<bool> Insert(StockReservation r) => _s.WithPositionLockAsync(r.ItemId, r.WarehouseId, p => p.InsertAsync(r, new ReservationAuditEntry(ReservationAuditEvents.Created, _user, r.Id, "x"), default), default);
    private static string RuleOf(Exception e) => ((ReservationRuleViolationException)e).Rule;

    // ---- R79_01 insert rules
    [Fact] public async Task Valid_insert_is_stored_and_audited() { var r = Row(); Assert.True(await Insert(r)); Assert.Equal(r, await _s.GetAsync(r.Id, default)); Assert.Single(_s.AuditLog); }

    [Theory]
    [InlineData(0)] [InlineData(-1)]
    public async Task Non_positive_quantity_refused(int q) => Assert.Equal(ReservationRules.ShapeCheck, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row(q)))));

    [Fact] public async Task Must_start_active_at_revision_one()
    {
        var e = await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row() with { Revision = 2 }));
        Assert.Equal(ReservationRules.StartsActiveRevisionOne, e.Rule);
        e = await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row() with { Status = ReservationStatus.Released }));
        Assert.Equal(ReservationRules.StartsActiveRevisionOne, e.Rule);
    }

    [Fact] public async Task Creation_in_the_future_refused() =>
        Assert.Equal(ReservationRules.CreationNotInFuture, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row() with { CreatedAtUtc = _now.AddMinutes(1), ExpiresAtUtc = _now.AddHours(2) }))));

    [Fact] public async Task Already_expired_on_create_refused() =>
        Assert.Equal(ReservationRules.AlreadyExpired, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row() with { CreatedAtUtc = _now.AddHours(-2), ExpiresAtUtc = _now }))));

    [Fact] public async Task Expiry_must_follow_creation() =>
        Assert.Equal(ReservationRules.ShapeCheck, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row() with { ExpiresAtUtc = _now }))));

    [Fact] public async Task Thirty_day_maximum_boundary()
    {
        Assert.True(await Insert(Row(ttl: TimeSpan.FromDays(30))));
        Assert.Equal(ReservationRules.MaxThirtyDays, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row(ttl: TimeSpan.FromDays(30) + TimeSpan.FromSeconds(1))))));
    }

    [Fact] public async Task Only_active_goods_items()
    {
        _s.SetItem(_item, new ItemFacts(true, false, false, false));
        Assert.Equal(ReservationRules.OnlyActiveGoods, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row()))));
        var other = Row() with { ItemId = Guid.NewGuid() };   // unknown item
        Assert.Equal(ReservationRules.OnlyActiveGoods, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(other))));
    }

    [Fact] public async Task Tracked_items_refused()
    {
        _s.SetItem(_item, new ItemFacts(true, true, true, false));
        Assert.Equal(ReservationRules.TrackedNotReservable, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row()))));
    }

    [Fact] public async Task Inactive_or_unknown_warehouse_refused()
    {
        _s.SetWarehouse(_wh, false);
        Assert.Equal(ReservationRules.WarehouseNotActive, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row()))));
        Assert.Equal(ReservationRules.WarehouseNotActive, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row() with { WarehouseId = Guid.NewGuid() }))));
    }

    [Theory]
    [InlineData("")] [InlineData(" x")] [InlineData("x ")]
    public async Task Reason_must_be_trimmed_non_empty(string reason) =>
        Assert.Equal(ReservationRules.ShapeCheck, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row(reason: reason)))));

    [Fact] public async Task Key_requires_fingerprint_and_length_bound()
    {
        Assert.Equal(ReservationRules.KeyNeedsFingerprint, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row(key: "k") with { RequestFingerprint = null }))));
        Assert.Equal(ReservationRules.KeyNeedsFingerprint, RuleOf(await Assert.ThrowsAsync<ReservationRuleViolationException>(() => Insert(Row(key: new string('k', 129))))));
        Assert.True(await Insert(Row(key: new string('k', 128))));
    }

    // ---- idempotency is per creator
    [Fact] public async Task Same_key_same_creator_returns_false_other_creator_allowed_null_keys_never_collide()
    {
        Assert.True(await Insert(Row(key: "k")));
        Assert.False(await Insert(Row(key: "k")));
        Assert.True(await Insert(Row(key: "k", by: Guid.NewGuid())));
        Assert.True(await Insert(Row())); Assert.True(await Insert(Row()));
        var found = await _s.WithPositionLockAsync(_item, _wh, p => p.FindByKeyAsync(_user, "k", default), default);
        Assert.NotNull(found);
        Assert.Null(await _s.WithPositionLockAsync(_item, _wh, p => p.FindByKeyAsync(Guid.NewGuid(), "k", default), default));
    }

    [Fact] public async Task Work_that_throws_rolls_back_rows_and_audit()
    {
        var r = Row();
        await Assert.ThrowsAsync<InvalidOperationException>(() => _s.WithPositionLockAsync<int>(_item, _wh, async p => { await p.InsertAsync(r, new ReservationAuditEntry(1, _user, r.Id, "x"), default); throw new InvalidOperationException("boom"); }, default));
        Assert.Equal(0, _s.RowCount); Assert.Empty(_s.AuditLog);
    }

    // ---- R79_02 status machine and expiry
    [Fact] public async Task Release_is_compare_and_set_and_advances_revision_by_one()
    {
        var r = Row(); await Insert(r);
        _now = T0.AddMinutes(5);
        var rel = await _s.ReleaseIfActiveAsync(r.Id, _user, "done", new ReservationAuditEntry(ReservationAuditEvents.Released, _user, r.Id, "x"), default);
        Assert.Equal(ReservationStatus.Released, rel!.Status); Assert.Equal(2, rel.Revision); Assert.Equal(_now, rel.ReleasedAtUtc);
        Assert.Null(await _s.ReleaseIfActiveAsync(r.Id, _user, "again", new ReservationAuditEntry(1, _user, r.Id, "x"), default));   // final state: second release is a no-op
        Assert.Equal(2, (await _s.GetAsync(r.Id, default))!.Revision);
    }

    [Fact] public async Task Release_of_unknown_is_null() => Assert.Null(await _s.ReleaseIfActiveAsync(Guid.NewGuid(), _user, "x", new ReservationAuditEntry(1, _user, Guid.Empty, "x"), default));

    [Fact] public async Task Expired_only_at_or_after_expiry_boundary_equality()
    {
        var r = Row(ttl: TimeSpan.FromHours(1)); await Insert(r);
        _now = T0.AddHours(1).AddTicks(-1);
        Assert.Null(await _s.MarkExpiredIfDueAsync(r.Id, default));
        Assert.True((await _s.GetAsync(r.Id, default))!.Holds(_now));
        _now = T0.AddHours(1);   // boundary equality = expired
        Assert.False((await _s.GetAsync(r.Id, default))!.Holds(_now));
        var e = await _s.MarkExpiredIfDueAsync(r.Id, default);
        Assert.Equal(ReservationStatus.Expired, e!.Status); Assert.Equal(2, e.Revision);
        Assert.Null(await _s.MarkExpiredIfDueAsync(r.Id, default));   // final
        Assert.Null(await _s.ReleaseIfActiveAsync(r.Id, _user, "x", new ReservationAuditEntry(1, _user, r.Id, "x"), default));
    }

    [Fact] public void Update_guard_refuses_immutable_columns_wrong_revision_final_state_early_expiry_and_consumed()
    {
        var old = Row(); var ok = old with { Status = ReservationStatus.Released, Revision = 2, ReleasedBy = _user, ReleasedAtUtc = _now, ReleaseReason = "x" };
        InMemoryReservationStore.GuardUpdate(old, ok, _now);   // valid
        string Rule(Action a) => Assert.Throws<ReservationRuleViolationException>(a).Rule;
        Assert.Equal(ReservationRules.ImmutableColumns, Rule(() => InMemoryReservationStore.GuardUpdate(old, ok with { Quantity = 3 }, _now)));
        Assert.Equal(ReservationRules.ImmutableColumns, Rule(() => InMemoryReservationStore.GuardUpdate(old, ok with { ExpiresAtUtc = old.ExpiresAtUtc.AddHours(1) }, _now)));
        Assert.Equal(ReservationRules.ImmutableColumns, Rule(() => InMemoryReservationStore.GuardUpdate(old, ok with { Reason = "other" }, _now)));
        Assert.Equal(ReservationRules.RevisionAdvancesByOne, Rule(() => InMemoryReservationStore.GuardUpdate(old, ok with { Revision = 3 }, _now)));
        Assert.Equal(ReservationRules.FinalState, Rule(() => InMemoryReservationStore.GuardUpdate(old with { Status = ReservationStatus.Released }, ok, _now)));
        Assert.Equal(ReservationRules.ExpiredBeforeDue, Rule(() => InMemoryReservationStore.GuardUpdate(old, old with { Status = ReservationStatus.Expired, Revision = 2, ReleasedAtUtc = _now }, _now)));
        Assert.Equal(ReservationRules.OnlyReleaseOrExpire, Rule(() => InMemoryReservationStore.GuardUpdate(old, ok with { Status = ReservationStatus.Consumed }, _now)));
        Assert.Equal(ReservationRules.ReleaseTimeInvalid, Rule(() => InMemoryReservationStore.GuardUpdate(old, ok with { ReleasedAtUtc = _now.AddMinutes(1) }, _now)));
        Assert.Equal(ReservationRules.ReleaseTimeInvalid, Rule(() => InMemoryReservationStore.GuardUpdate(old, ok with { ReleasedAtUtc = old.CreatedAtUtc.AddMinutes(-1) }, _now)));
        Assert.Equal(ReservationRules.ShapeCheck, Rule(() => InMemoryReservationStore.GuardUpdate(old, ok with { ReleaseReason = null }, _now)));
    }

    // ---- R79_03 delete refusal and the read model
    [Fact] public async Task Delete_is_refused_and_row_survives()
    {
        var r = Row(); await Insert(r);
        Assert.Equal(ReservationRules.NeverDeleted, Assert.Throws<ReservationRuleViolationException>(() => _s.Delete(r.Id)).Rule);
        Assert.NotNull(await _s.GetAsync(r.Id, default));
    }

    [Fact] public async Task Available_is_onhand_minus_active_and_ignores_expired_and_released()
    {
        var a = Row(3, TimeSpan.FromHours(1)); var b = Row(4); await Insert(a); await Insert(b);
        Assert.Equal(3m, (await _s.ReadAvailableAsync(_item, _wh, default)).Available);
        await _s.ReleaseIfActiveAsync(b.Id, _user, "x", new ReservationAuditEntry(1, _user, b.Id, "x"), default);
        Assert.Equal(7m, (await _s.ReadAvailableAsync(_item, _wh, default)).Available);
        _now = T0.AddHours(1);   // a expires without a job
        var v = await _s.ReadAvailableAsync(_item, _wh, default);
        Assert.Equal(0m, v.Reserved); Assert.Equal(10m, v.Available);
    }

    [Fact] public async Task List_applies_visibility_before_total_and_paging()
    {
        var other = Guid.NewGuid(); _s.SetWarehouse(other, true);
        for (var i = 0; i < 3; i++) await Insert(Row());
        await Insert(Row() with { WarehouseId = other });
        var page = await _s.ListAsync([_wh], null, null, false, 0, 2, default);
        Assert.Equal(3, page.Total); Assert.Equal(2, page.Items.Count);
        Assert.Empty((await _s.ListAsync([], null, null, false, 0, 10, default)).Items);
    }

    // ---- works under the real service, with the position lock
    [Fact] public async Task Service_creates_through_the_fake_and_refuses_oversubscription()
    {
        var access = new FakeAccess(_wh);
        var svc = new ReservationService(_s, access, new ConstantReservationPolicy(), new ReservationGate(true));
        var ok = await svc.CreateAsync(_user, Guid.NewGuid(), new ReservationRequest(_item, _wh, 6, null, "need", null, "k1"));
        Assert.True(ok.IsOk);
        Assert.Equal(ReservationCodes.InsufficientAvailable, (await svc.CreateAsync(_user, Guid.NewGuid(), new ReservationRequest(_item, _wh, 5, null, "need", null, null))).Code);
        var replay = await svc.CreateAsync(_user, Guid.NewGuid(), new ReservationRequest(_item, _wh, 6, null, "need", null, "k1"));
        Assert.Equal(ok.Value!.Id, replay.Value!.Id);
        Assert.Equal(ReservationCodes.IdempotencyKeyReused, (await svc.CreateAsync(_user, Guid.NewGuid(), new ReservationRequest(_item, _wh, 1, null, "need", null, "k1"))).Code);
    }

    [Fact] public async Task Parallel_creates_cannot_oversubscribe()
    {
        var svc = new ReservationService(_s, new FakeAccess(_wh), new ConstantReservationPolicy(), new ReservationGate(true));
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => svc.CreateAsync(_user, Guid.NewGuid(), new ReservationRequest(_item, _wh, 3, null, "need", null, null)))));
        Assert.Equal(3, results.Count(r => r.IsOk));   // 10 on hand, 3 each
        Assert.Equal(9m, (await _s.ReadAvailableAsync(_item, _wh, default)).Reserved);
    }

    private sealed class FakeAccess(Guid wh) : IReservationAccess
    {
        public Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string code, CancellationToken ct) => Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid> { wh });
    }
}
