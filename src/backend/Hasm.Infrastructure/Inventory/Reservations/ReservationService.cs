using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>
/// Reservation create, release, list and available quantity (contract sections 4-7). Authorization is by warehouse-scoped permission through <see cref="IReservationAccess"/>; every decision on stock is taken INSIDE the position lock.
/// Fail closed: disabled gate, unknown item, tracked item (Q-R3), open negative obligation, inactive warehouse, missing or over-long reason, missing/over-max expiry all refuse with a stable code.
/// </summary>
public sealed class ReservationService(IReservationStore store, IReservationAccess access, IReservationPolicy policy, ReservationGate gate)
{
    public const int MaxReason = 500, MaxPurpose = 100, MaxKey = 100;

    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private static ConfigResult<T> Bad<T>(string field, string code) => ConfigResult<T>.Invalid([new FieldError(field, code)]);
    private static ConfigResult<T> NotEnabled<T>() => ConfigResult<T>.Fail(ConfigStatus.Conflict, ReservationCodes.NotEnabled);

    public async Task<ConfigResult<StockReservation>> CreateAsync(Guid user, Guid company, ReservationRequest? req, CancellationToken ct = default)
    {
        if (!gate.Enabled) return NotEnabled<StockReservation>();
        if (req is null) return Bad<StockReservation>("body", "required");
        if (!(await access.WarehousesAsync(user, company, ReservationPermissions.Create, ct)).Contains(req.WarehouseId)) return Denied<StockReservation>();
        if (req.Quantity <= 0 || decimal.Round(req.Quantity, 10) != req.Quantity || req.Quantity >= 1e18m) return Bad<StockReservation>("quantity", "invalid");
        var reason = req.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return Bad<StockReservation>("reason", "required");
        if (reason.Length > MaxReason) return Bad<StockReservation>("reason", "too_long");
        if (req.PurposeRef is { } p && p.Trim().Length > MaxPurpose) return Bad<StockReservation>("purposeRef", "too_long");
        if (req.IdempotencyKey is { } k && k.Length > MaxKey) return Bad<StockReservation>("idempotencyKey", "too_long");
        var hours = req.Hours ?? policy.DefaultHours;
        if (hours <= 0 || hours > policy.MaxHours || Math.Abs(hours * 60m - decimal.Round(hours * 60m)) > 0.0001m) return Bad<StockReservation>("hours", "expiry_invalid");   // Q-R2: expiry mandatory, bounded
        var fingerprint = req.Fingerprint(user, reason);
        var key = string.IsNullOrWhiteSpace(req.IdempotencyKey) ? null : req.IdempotencyKey.Trim();

        return await store.WithPositionLockAsync(req.ItemId, req.WarehouseId, async pos =>
        {
            if (key is not null && await pos.FindByKeyAsync(user, key, ct) is { } prior) return Replay(prior, fingerprint);
            var facts = await pos.GetItemFactsAsync(ct);
            if (!facts.Exists || !facts.IsActiveGoods) return ConfigResult<StockReservation>.Fail(ConfigStatus.Conflict, ReservationCodes.ItemNotReservable);
            if (facts.IsTracked) return ConfigResult<StockReservation>.Fail(ConfigStatus.Conflict, ReservationCodes.TrackingNotSupported);
            if (facts.HasOpenNegativeObligation) return ConfigResult<StockReservation>.Fail(ConfigStatus.Conflict, ReservationCodes.NegativeObligationOpen);
            if (!await pos.WarehouseIsActiveAsync(ct)) return ConfigResult<StockReservation>.Fail(ConfigStatus.Conflict, ReservationCodes.WarehouseNotActive);

            // read AFTER the lock: onhand and the active sum evaluated at the one transaction instant
            var available = await pos.OnHandAsync(ct) - await pos.ActiveSumAsync(ct);
            if (available < req.Quantity) return ConfigResult<StockReservation>.Fail(ConfigStatus.Conflict, ReservationCodes.InsufficientAvailable);

            var now = pos.NowUtc;
            var row = new StockReservation(Guid.NewGuid(), req.ItemId, req.WarehouseId, req.Quantity, ReservationStatus.Active, string.IsNullOrWhiteSpace(req.PurposeRef) ? null : req.PurposeRef.Trim(), reason,
                user, now, now + TimeSpan.FromMinutes((double)decimal.Round(hours * 60m)), null, null, null, key, fingerprint, 1);
            var audit = new ReservationAuditEntry(ReservationAuditEvents.Created, user, row.Id,
                $"reservation item {req.ItemId} warehouse {req.WarehouseId} qty {req.Quantity:0.##########} expires {row.ExpiresAtUtc:O} (warehouse {req.WarehouseId})");
            if (!await pos.InsertAsync(row, audit, ct))
                return key is not null && await pos.FindByKeyAsync(user, key, ct) is { } raced ? Replay(raced, fingerprint) : ConfigResult<StockReservation>.Fail(ConfigStatus.Conflict, ReservationCodes.IdempotencyKeyReused);
            return ConfigResult<StockReservation>.Ok(row);
        }, ct);
    }

    private static ConfigResult<StockReservation> Replay(StockReservation prior, string fingerprint) =>
        prior.RequestFingerprint == fingerprint ? ConfigResult<StockReservation>.Ok(prior) : ConfigResult<StockReservation>.Fail(ConfigStatus.Conflict, ReservationCodes.IdempotencyKeyReused);

    /// <summary>
    /// Release carries no If-Match revision check by design: it is monotone (only lowers the active sum) and idempotent via the atomic Active-to-Released compare-and-set (review L-3).
    /// Release is explicit with a reason, audited and idempotent. The creator may release their own reservation (needs the create or release code on the warehouse); anyone else needs the release code on that warehouse (Q-R1).
    /// Releasing a reservation that is not Active returns its stored state (Released, Expired or Consumed), never an error. A row in a warehouse the caller cannot see is reported as not found (no disclosure).
    /// </summary>
    public async Task<ConfigResult<StockReservation>> ReleaseAsync(Guid user, Guid company, Guid id, string? reason, CancellationToken ct = default)
    {
        if (!gate.Enabled) return NotEnabled<StockReservation>();
        var why = reason?.Trim();
        if (string.IsNullOrEmpty(why)) return Bad<StockReservation>("reason", "required");
        if (why.Length > MaxReason) return Bad<StockReservation>("reason", "too_long");
        var row = await store.GetAsync(id, ct);
        var viewable = await access.WarehousesAsync(user, company, ReservationPermissions.View, ct);
        if (row is null || !viewable.Contains(row.WarehouseId)) return ConfigResult<StockReservation>.Fail(ConfigStatus.NotFound, ReservationCodes.NotFound);
        var mayRelease = (await access.WarehousesAsync(user, company, ReservationPermissions.Release, ct)).Contains(row.WarehouseId)
            || (row.CreatedBy == user && (await access.WarehousesAsync(user, company, ReservationPermissions.Create, ct)).Contains(row.WarehouseId));
        if (!mayRelease) return Denied<StockReservation>();
        if (row.Status != ReservationStatus.Active) return ConfigResult<StockReservation>.Ok(row);
        var audit = new ReservationAuditEntry(ReservationAuditEvents.Released, user, id, $"reservation {id} released: {why} (warehouse {row.WarehouseId})");
        var released = await store.ReleaseIfActiveAsync(id, user, why, audit, ct);
        return ConfigResult<StockReservation>.Ok(released ?? await store.GetAsync(id, ct) ?? row);
    }

    public async Task<ConfigResult<ReservationPage>> ListAsync(Guid user, Guid company, Guid? itemId, Guid? warehouseId, bool activeOnly, int offset, int limit, CancellationToken ct = default)
    {
        if (!gate.Enabled) return NotEnabled<ReservationPage>();
        var visible = await access.WarehousesAsync(user, company, ReservationPermissions.View, ct);
        if (visible.Count == 0) return Denied<ReservationPage>();
        return ConfigResult<ReservationPage>.Ok(await store.ListAsync(visible, itemId, warehouseId, activeOnly, offset, limit, ct));
    }

    public async Task<ConfigResult<AvailableStockView>> AvailableAsync(Guid user, Guid company, Guid itemId, Guid warehouseId, CancellationToken ct = default)
    {
        if (!gate.Enabled) return NotEnabled<AvailableStockView>();
        if (!(await access.WarehousesAsync(user, company, ReservationPermissions.View, ct)).Contains(warehouseId)) return Denied<AvailableStockView>();
        return ConfigResult<AvailableStockView>.Ok(await store.ReadAvailableAsync(itemId, warehouseId, ct));
    }
}
