using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>Outcome of one housekeeping call: the rows the store marked expired, how many due rows remain beyond the batch, and whether the bounded scan was cut short.</summary>
public sealed record ReservationExpiryResult(IReadOnlyList<Guid> Expired, int Remainder, bool ScanTruncated);

/// <summary>
/// Reservation create, release, list and available quantity (contract sections 4-7). Authorization is by warehouse-scoped permission through <see cref="IReservationAccess"/>; every decision on stock is taken INSIDE the position lock.
/// Fail closed: disabled gate, unknown item, tracked item (Q-R3), open negative obligation, inactive warehouse, missing or over-long reason, missing/over-max expiry all refuse with a stable code.
/// </summary>
public sealed class ReservationService(IReservationStore store, IReservationAccess access, IReservationPolicy policy, ReservationGate gate, IReservationHousekeeping? housekeeping = null, TimeProvider? clock = null)
{
    /// <summary>M-RES-03: expiry housekeeping is OFF unless a housekeeping port is supplied (the runtime grant for the status write is Cloud's; expiry itself is derived and needs no job).</summary>
    public const string ExpiryNotEnabled = "reservation_expiry_not_enabled";
    public const int ExpiryScanPageSize = 200, ExpiryScanPages = 10;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public const int MaxReason = 500, MaxPurpose = 100, MaxKey = 100;

    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private static ConfigResult<T> Bad<T>(string field, string code) => ConfigResult<T>.Invalid([new FieldError(field, code)]);
    private static ConfigResult<T> NotEnabled<T>() => ConfigResult<T>.Fail(ConfigStatus.Conflict, ReservationCodes.NotEnabled);

    /// <summary>M-RES-07: the deterministic B2 detail text plus the warehouse scope suffix every inventory audit event of this module already carries ("(warehouse id)"), so event number, subject and scope semantics are unchanged.</summary>
    private static string WithScope(string detail, Guid warehouseId) => $"{detail} (warehouse {warehouseId})";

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
            var audit = new ReservationAuditEntry(ReservationAuditEvents.Created, user, row.Id, WithScope(ReservationAuditDetails.Created(req.ItemId, req.WarehouseId, req.Quantity, row.ExpiresAtUtc), req.WarehouseId));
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
        var audit = new ReservationAuditEntry(ReservationAuditEvents.Released, user, id, WithScope(ReservationAuditDetails.Released(id, row.WarehouseId, why), row.WarehouseId));
        var released = await store.ReleaseIfActiveAsync(id, user, why, audit, ct);
        return ConfigResult<StockReservation>.Ok(released ?? await store.GetAsync(id, ct) ?? row);
    }

    public async Task<ConfigResult<ReservationPage>> ListAsync(Guid user, Guid company, Guid? itemId, Guid? warehouseId, bool activeOnly, int offset, int limit, CancellationToken ct = default)
    {
        if (!gate.Enabled) return NotEnabled<ReservationPage>();
        var visible = await access.WarehousesAsync(user, company, ReservationPermissions.View, ct);
        if (visible.Count == 0) return Denied<ReservationPage>();
        // M-RES-04: the B2 spec decides scope and paging bounds. A warehouse outside the caller's set yields the SAME empty page as a permitted warehouse with no rows (no existence oracle);
        // the store receives only the effective set, so the restriction is applied inside the query before the total and the paging.
        ReservationQuery q;
        try { q = ReservationQuerySpec.Build(visible as IReadOnlySet<Guid> ?? new HashSet<Guid>(visible), warehouseId, itemId, activeOnly, offset, limit); }
        catch (ArgumentOutOfRangeException) { return Bad<ReservationPage>(offset < 0 ? "offset" : "limit", ReservationQuerySpec.InvalidPaging); }
        if (q.IsEmpty) return ConfigResult<ReservationPage>.Ok(new ReservationPage([], 0));
        return ConfigResult<ReservationPage>.Ok(await store.ListAsync(q.EffectiveWarehouses, q.ItemId, null, q.ActiveOnly, q.Offset, q.Limit, ct));
    }

    /// <summary>
    /// M-RES-03: optional, caller-driven expiry housekeeping (no background worker is created here). Needs the release permission; only rows in warehouses the caller may release in are touched. The B2
    /// <see cref="ReservationExpiryPlanner"/> selects candidates (boundary equality is expired); the STORE then decides authoritatively on its own transaction clock (a row that is not yet due, not Active or unknown stays untouched).
    /// The scan is bounded (<see cref="ExpiryScanPages"/> pages) and says so when it was cut short. Expiry is derived state: no audit event number exists for it (1134-1137 are unchanged), so none is written.
    /// </summary>
    public async Task<ConfigResult<ReservationExpiryResult>> ExpireDueAsync(Guid user, Guid company, int batchSize, CancellationToken ct = default)
    {
        if (!gate.Enabled) return NotEnabled<ReservationExpiryResult>();
        if (housekeeping is null) return ConfigResult<ReservationExpiryResult>.Fail(ConfigStatus.Conflict, ExpiryNotEnabled);
        if (batchSize < 1 || batchSize > ReservationExpiryPlanner.MaxBatch) return Bad<ReservationExpiryResult>("batchSize", ReservationExpiryPlanner.InvalidBatch);
        var releasable = await access.WarehousesAsync(user, company, ReservationPermissions.Release, ct);
        if (releasable.Count == 0) return Denied<ReservationExpiryResult>();
        var rows = new List<StockReservation>(); var truncated = false;
        for (var page = 0; page < ExpiryScanPages; page++)
        {
            var p = await store.ListAsync(releasable, null, null, false, page * ExpiryScanPageSize, ExpiryScanPageSize, ct);
            rows.AddRange(p.Items);
            if ((page + 1) * ExpiryScanPageSize >= p.Total) break;
            if (page == ExpiryScanPages - 1) truncated = true;
        }
        var plan = ReservationExpiryPlanner.Plan(rows, _clock.GetUtcNow(), batchSize);
        var expired = new List<Guid>();
        foreach (var id in plan.ReservationIds)   // ascending id: the planner's lock order
        {
            ct.ThrowIfCancellationRequested();
            if (await housekeeping.MarkExpiredIfDueAsync(id, ct) is { Status: ReservationStatus.Expired }) expired.Add(id);
        }
        return ConfigResult<ReservationExpiryResult>.Ok(new ReservationExpiryResult(expired, plan.Remainder, truncated));
    }

    public async Task<ConfigResult<AvailableStockView>> AvailableAsync(Guid user, Guid company, Guid itemId, Guid warehouseId, CancellationToken ct = default)
    {
        if (!gate.Enabled) return NotEnabled<AvailableStockView>();
        if (!(await access.WarehousesAsync(user, company, ReservationPermissions.View, ct)).Contains(warehouseId)) return Denied<AvailableStockView>();
        return ConfigResult<AvailableStockView>.Ok(await store.ReadAvailableAsync(itemId, warehouseId, ct));
    }
}
