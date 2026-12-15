using System.Collections.Concurrent;

namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>
/// In-memory reservation store mirroring the 0078 candidate (docs/strategy/mig/final/company/0078_company_stock_reservations.sql.candidate) for tests and local composition. INERT: nothing registers it.
/// Every write goes through the same guard the 0078 trigger applies (<see cref="ReservationRuleViolationException"/> stands for the database exception), the unit of work is all-or-nothing
/// (what the unit wrote is undone when the work throws, never other positions' commits), one position is serialized by a lock, rows are never deleted, and the clock is the store's own (the transaction instant), never a caller value.
/// </summary>
public sealed class InMemoryReservationStore : IReservationStore, IReservationHousekeeping
{
    public const int MaxReason = 500, MaxPurpose = 200, MaxKey = 128, MaxFingerprint = 1500;
    public static readonly TimeSpan MaxSpan = TimeSpan.FromDays(30);

    private readonly object _gate = new();
    private readonly ConcurrentDictionary<(Guid, Guid), SemaphoreSlim> _locks = new();
    private readonly Dictionary<Guid, StockReservation> _rows = new();
    private readonly List<ReservationAuditEntry> _audit = [];
    private readonly Dictionary<Guid, ItemFacts> _items = new();
    private readonly Dictionary<Guid, bool> _warehouses = new();
    private readonly Dictionary<(Guid Item, Guid Wh), decimal> _onHand = new();
    private Func<DateTimeOffset> _clock;

    public InMemoryReservationStore(Func<DateTimeOffset>? clock = null) => _clock = clock ?? (() => DateTimeOffset.UtcNow);

    public void SetClock(Func<DateTimeOffset> clock) => _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    public void SetItem(Guid item, ItemFacts facts) { lock (_gate) _items[item] = facts; }
    public void SetWarehouse(Guid warehouse, bool active) { lock (_gate) _warehouses[warehouse] = active; }
    public void SetOnHand(Guid item, Guid warehouse, decimal qty) { lock (_gate) _onHand[(item, warehouse)] = qty; }
    public IReadOnlyList<ReservationAuditEntry> AuditLog { get { lock (_gate) return [.. _audit]; } }
    public int RowCount { get { lock (_gate) return _rows.Count; } }

    /// <summary>Mirrors the 0078 delete trigger: reservations are never deleted (release them).</summary>
    public void Delete(Guid id) => throw new ReservationRuleViolationException(ReservationRules.NeverDeleted);

    public async Task<T> WithPositionLockAsync<T>(Guid itemId, Guid warehouseId, Func<IReservationPosition, Task<T>> work, CancellationToken ct)
    {
        var sem = _locks.GetOrAdd((warehouseId, itemId), _ => new SemaphoreSlim(1, 1));
        await sem.WaitAsync(ct);
        try
        {
            var now = _clock();   // the one transaction instant
            var position = new Position(this, itemId, warehouseId, now);
            try { return await work(position); }
            catch
            {
                // roll back ONLY what this unit wrote; other positions' commits and releases stay
                lock (_gate)
                {
                    foreach (var id in position.InsertedIds) _rows.Remove(id);
                    _audit.RemoveAll(a => position.InsertedAudit.Contains(a, ReferenceEqualityComparer.Instance));
                }
                throw;
            }
        }
        finally { sem.Release(); }
    }

    public Task<StockReservation?> GetAsync(Guid id, CancellationToken ct) { lock (_gate) return Task.FromResult(_rows.GetValueOrDefault(id)); }

    public Task<AvailableStockView> ReadAvailableAsync(Guid itemId, Guid warehouseId, CancellationToken ct)
    {
        lock (_gate)
        {
            var now = _clock();
            var reserved = _rows.Values.Where(r => r.ItemId == itemId && r.WarehouseId == warehouseId && r.Holds(now)).Sum(r => r.Quantity);
            var onHand = _onHand.GetValueOrDefault((itemId, warehouseId));
            return Task.FromResult(new AvailableStockView(itemId, warehouseId, onHand, reserved, onHand - reserved));
        }
    }

    public Task<ReservationPage> ListAsync(IReadOnlyCollection<Guid> visibleWarehouses, Guid? itemId, Guid? warehouseId, bool activeOnly, int offset, int limit, CancellationToken ct)
    {
        lock (_gate)
        {
            var now = _clock();
            // visibility is applied before the total and the paging
            var q = _rows.Values.Where(r => visibleWarehouses.Contains(r.WarehouseId) && (itemId is null || r.ItemId == itemId) && (warehouseId is null || r.WarehouseId == warehouseId) && (!activeOnly || r.Holds(now)))
                .OrderBy(r => r.CreatedAtUtc).ThenBy(r => r.Id).ToList();
            return Task.FromResult(new ReservationPage(q.Skip(Math.Max(0, offset)).Take(Math.Max(0, limit)).ToList(), q.Count));
        }
    }

    public Task<StockReservation?> ReleaseIfActiveAsync(Guid id, Guid actor, string reason, ReservationAuditEntry audit, CancellationToken ct)
    {
        lock (_gate)
        {
            if (!_rows.TryGetValue(id, out var cur) || cur.Status != ReservationStatus.Active) return Task.FromResult<StockReservation?>(null);
            var next = cur with { Status = ReservationStatus.Released, Revision = cur.Revision + 1, ReleasedBy = actor, ReleasedAtUtc = _clock(), ReleaseReason = reason };
            GuardUpdate(cur, next, _clock());
            _rows[id] = next; _audit.Add(audit);
            return Task.FromResult<StockReservation?>(next);
        }
    }

    public Task<StockReservation?> MarkExpiredIfDueAsync(Guid id, CancellationToken ct)
    {
        lock (_gate)
        {
            var now = _clock();
            if (!_rows.TryGetValue(id, out var cur) || cur.Status != ReservationStatus.Active || now < cur.ExpiresAtUtc) return Task.FromResult<StockReservation?>(null);
            var next = cur with { Status = ReservationStatus.Expired, Revision = cur.Revision + 1, ReleasedAtUtc = now };
            GuardUpdate(cur, next, now);
            _rows[id] = next;
            return Task.FromResult<StockReservation?>(next);
        }
    }

    /// <summary>The 0078 reservation UPDATE guard (columns and state machine of f_6c8b90cd, UPDATE branch).</summary>
    public static void GuardUpdate(StockReservation old, StockReservation next, DateTimeOffset now)
    {
        if (next.Id != old.Id || next.ItemId != old.ItemId || next.WarehouseId != old.WarehouseId || next.Quantity != old.Quantity || next.PurposeRef != old.PurposeRef || next.Reason != old.Reason
            || next.IdempotencyKey != old.IdempotencyKey || next.RequestFingerprint != old.RequestFingerprint || next.CreatedBy != old.CreatedBy || next.CreatedAtUtc != old.CreatedAtUtc || next.ExpiresAtUtc != old.ExpiresAtUtc)
            throw new ReservationRuleViolationException(ReservationRules.ImmutableColumns);
        if (next.Revision != old.Revision + 1) throw new ReservationRuleViolationException(ReservationRules.RevisionAdvancesByOne);
        if (old.Status != ReservationStatus.Active) throw new ReservationRuleViolationException(ReservationRules.FinalState);
        if (next.Status == ReservationStatus.Expired && now < old.ExpiresAtUtc) throw new ReservationRuleViolationException(ReservationRules.ExpiredBeforeDue);
        if (next.ReleasedAtUtc is { } t && (t > now || t < old.CreatedAtUtc)) throw new ReservationRuleViolationException(ReservationRules.ReleaseTimeInvalid);
        if (next.Status is not (ReservationStatus.Released or ReservationStatus.Expired)) throw new ReservationRuleViolationException(ReservationRules.OnlyReleaseOrExpire);
        // row shape (k_0a40168f): released has actor, time and reason; expired has a time only
        if (next.Status == ReservationStatus.Released && (next.ReleasedBy is null || next.ReleasedAtUtc is null || string.IsNullOrWhiteSpace(next.ReleaseReason))) throw new ReservationRuleViolationException(ReservationRules.ShapeCheck);
        if (next.Status == ReservationStatus.Expired && (next.ReleasedBy is not null || next.ReleasedAtUtc is null || next.ReleaseReason is not null)) throw new ReservationRuleViolationException(ReservationRules.ShapeCheck);
    }

    private static bool Trimmed(string? s, int max) => s is not null && s == s.Trim() && s.Length >= 1 && s.Length <= max;

    private sealed class Position(InMemoryReservationStore s, Guid item, Guid wh, DateTimeOffset now) : IReservationPosition
    {
        public DateTimeOffset NowUtc => now;
        public List<Guid> InsertedIds { get; } = [];
        public List<ReservationAuditEntry> InsertedAudit { get; } = [];
        public Task<ItemFacts> GetItemFactsAsync(CancellationToken ct) { lock (s._gate) return Task.FromResult(s._items.GetValueOrDefault(item) ?? new ItemFacts(false, false, false, false)); }
        public Task<bool> WarehouseIsActiveAsync(CancellationToken ct) { lock (s._gate) return Task.FromResult(s._warehouses.GetValueOrDefault(wh)); }
        public Task<decimal> OnHandAsync(CancellationToken ct) { lock (s._gate) return Task.FromResult(s._onHand.GetValueOrDefault((item, wh))); }
        public Task<decimal> ActiveSumAsync(CancellationToken ct) { lock (s._gate) return Task.FromResult(s._rows.Values.Where(r => r.ItemId == item && r.WarehouseId == wh && r.Holds(now)).Sum(r => r.Quantity)); }
        public Task<StockReservation?> FindByKeyAsync(Guid actor, string key, CancellationToken ct) { lock (s._gate) return Task.FromResult(s._rows.Values.FirstOrDefault(r => r.CreatedBy == actor && r.IdempotencyKey == key)); }

        public Task<bool> InsertAsync(StockReservation row, ReservationAuditEntry audit, CancellationToken ct)
        {
            lock (s._gate)
            {
                // unique (created_by, idempotency_key); NULL keys never collide
                if (row.IdempotencyKey is not null && s._rows.Values.Any(r => r.CreatedBy == row.CreatedBy && r.IdempotencyKey == row.IdempotencyKey)) return Task.FromResult(false);
                if (s._rows.ContainsKey(row.Id)) throw new ReservationRuleViolationException(ReservationRules.ShapeCheck);
                // k_1248ae41 CHECK
                if (row.Quantity <= 0 || row.Revision < 1 || row.ExpiresAtUtc <= row.CreatedAtUtc || !Trimmed(row.Reason, MaxReason)) throw new ReservationRuleViolationException(ReservationRules.ShapeCheck);
                if (row.ExpiresAtUtc > row.CreatedAtUtc + MaxSpan) throw new ReservationRuleViolationException(ReservationRules.MaxThirtyDays);
                if (row.PurposeRef is not null && !Trimmed(row.PurposeRef, MaxPurpose)) throw new ReservationRuleViolationException(ReservationRules.ShapeCheck);
                if (row.IdempotencyKey is not null && (!Trimmed(row.IdempotencyKey, MaxKey) || row.RequestFingerprint is null)) throw new ReservationRuleViolationException(ReservationRules.KeyNeedsFingerprint);
                if (row.RequestFingerprint is not null && (row.RequestFingerprint.Length < 1 || row.RequestFingerprint.Length > MaxFingerprint)) throw new ReservationRuleViolationException(ReservationRules.ShapeCheck);
                // INSERT trigger branch
                if (row.Status != ReservationStatus.Active || row.Revision != 1) throw new ReservationRuleViolationException(ReservationRules.StartsActiveRevisionOne);
                if (row.CreatedAtUtc > now) throw new ReservationRuleViolationException(ReservationRules.CreationNotInFuture);
                if (row.ExpiresAtUtc <= now) throw new ReservationRuleViolationException(ReservationRules.AlreadyExpired);
                var f = s._items.GetValueOrDefault(row.ItemId);
                if (f is null || !f.Exists || !f.IsActiveGoods) throw new ReservationRuleViolationException(ReservationRules.OnlyActiveGoods);
                if (f.IsTracked) throw new ReservationRuleViolationException(ReservationRules.TrackedNotReservable);
                if (!s._warehouses.GetValueOrDefault(row.WarehouseId)) throw new ReservationRuleViolationException(ReservationRules.WarehouseNotActive);
                s._rows[row.Id] = row; s._audit.Add(audit); InsertedIds.Add(row.Id); InsertedAudit.Add(audit);
                return Task.FromResult(true);
            }
        }
    }
}
