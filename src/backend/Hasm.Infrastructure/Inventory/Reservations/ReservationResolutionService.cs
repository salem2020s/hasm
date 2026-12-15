using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>
/// Request and approve (two separate units of work) of a reservation-conflict resolution for a mandatory reversal. Maker-checker: the approver differs from the requester and from the reversal's author.
/// Fail closed: disabled gate, no permission, unknown or hidden reversal/resolution/reservation (one identical error each, never an existence oracle), stale selection. Approval releases all selected reservations or none.
/// This service does not post the reversal; the posting path (a separate wiring item) consumes the approved resolution.
/// </summary>
public sealed class ReservationResolutionService
{
    private readonly IReservationResolutionStore _store;
    private readonly IReservationResolutionAccess _access;
    private readonly IReservationResolutionPolicy _policy;
    private readonly ReservationResolutionGate _gate;

    public ReservationResolutionService(IReservationResolutionStore store, IReservationResolutionAccess access, IReservationResolutionPolicy policy, ReservationResolutionGate gate)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _access = access ?? throw new ArgumentNullException(nameof(access));
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
    }

    private sealed class Abort(string code) : Exception { public string Code { get; } = code; }

    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private static ConfigResult<T> Conflict<T>(string code) => ConfigResult<T>.Fail(ConfigStatus.Conflict, code);
    private static ConfigResult<T> NotFound<T>(string code) => ConfigResult<T>.Fail(ConfigStatus.NotFound, code);
    private static ConfigResult<T> Bad<T>(string field, string code) => ConfigResult<T>.Invalid([new FieldError(field, code)]);

    public async Task<ConfigResult<ReservationResolution>> RequestAsync(Guid user, Guid company, ResolutionRequest? req, CancellationToken ct = default)
    {
        if (!_gate.Enabled) return Conflict<ReservationResolution>(ReservationResolutionCodes.NotEnabled);
        if (req is null) return Bad<ReservationResolution>("body", "required");
        var allowed = await _access.WarehousesAsync(user, company, ReservationResolutionPermissions.Request, ct);
        if (allowed is null || allowed.Count == 0) return Denied<ReservationResolution>();
        var reason = req.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return Bad<ReservationResolution>("reason", "required");
        if (reason.Length > _policy.MaxReasonLength) return Bad<ReservationResolution>("reason", "too_long");
        if (req.ReservationIds is null || req.ReservationIds.Count == 0) return Bad<ReservationResolution>("reservationIds", "required");
        if (req.ReservationIds.Count > _policy.MaxSelection || req.ReservationIds.Distinct().Count() != req.ReservationIds.Count || req.ReservationIds.Contains(Guid.Empty))
            return Bad<ReservationResolution>("reservationIds", "invalid");

        var rev = await _store.FindReversalAsync(req.ReversalRef, ct);
        if (rev is null || !allowed.Contains(rev.WarehouseId)) return NotFound<ReservationResolution>(ReservationResolutionCodes.ReversalNotFound);
        var ids = req.ReservationIds.OrderBy(i => i).ToList();

        try
        {
            return await _store.WithPositionLockAsync(rev.ItemId, rev.WarehouseId, async unit =>
            {
                var fresh = await unit.GetReversalAsync(req.ReversalRef, ct);
                if (fresh is null || fresh.ItemId != rev.ItemId || fresh.WarehouseId != rev.WarehouseId) return NotFound<ReservationResolution>(ReservationResolutionCodes.ReversalNotFound);
                var shortfall = await unit.ShortfallAsync(req.ReversalRef, ct);
                if (shortfall <= 0) return Conflict<ReservationResolution>(ReservationResolutionCodes.NoConflict);
                var rows = await unit.LockReservationsAsync(ids, ct);
                var now = unit.NowUtc;
                // every id must be a holding reservation of THIS position; unknown, other-position, released and expired all give the same error
                if (rows.Count != ids.Count || rows.Any(r => r.ItemId != rev.ItemId || r.WarehouseId != rev.WarehouseId || !r.Holds(now)) || ids.Except(rows.Select(r => r.Id)).Any())
                    return NotFound<ReservationResolution>(ReservationResolutionCodes.ReservationNotFound);
                if (rows.Sum(r => r.Quantity) < shortfall) return Conflict<ReservationResolution>(ReservationResolutionCodes.SelectionInsufficient);

                var rec = new ReservationResolution(Guid.NewGuid(), req.ReversalRef, rev.ItemId, rev.WarehouseId,
                    rows.OrderBy(r => r.Id).Select(r => new SelectedReservation(r.Id, r.Revision, r.Quantity)).ToList(), shortfall, reason, user, now, ResolutionStatus.Pending, null, null);
                var audit = new ReservationAuditEntry(ReservationResolutionAuditEvents.Requested, user, rec.Id,
                    $"resolution request for reversal {req.ReversalRef} reservations {string.Join(',', ids)} shortfall {shortfall:0.##########}: {reason} (warehouse {rev.WarehouseId})");
                return await unit.InsertRequestAsync(rec, audit, ct) ? ConfigResult<ReservationResolution>.Ok(rec) : Conflict<ReservationResolution>(ReservationResolutionCodes.AlreadyPending);
            }, ct);
        }
        catch (Abort a) { return Conflict<ReservationResolution>(a.Code); }
    }

    public async Task<ConfigResult<ReservationResolution>> ApproveAsync(Guid user, Guid company, Guid resolutionId, CancellationToken ct = default)
    {
        if (!_gate.Enabled) return Conflict<ReservationResolution>(ReservationResolutionCodes.NotEnabled);
        var allowed = await _access.WarehousesAsync(user, company, ReservationResolutionPermissions.Approve, ct);
        if (allowed is null || allowed.Count == 0) return Denied<ReservationResolution>();
        var found = await _store.FindResolutionAsync(resolutionId, ct);
        if (found is null || !allowed.Contains(found.WarehouseId)) return NotFound<ReservationResolution>(ReservationResolutionCodes.NotFound);

        try
        {
            // a NEW unit of work, never the one that stored the request
            return await _store.WithPositionLockAsync(found.ItemId, found.WarehouseId, async unit =>
            {
                var res = await unit.GetResolutionAsync(resolutionId, ct);
                if (res is null || res.ItemId != found.ItemId || res.WarehouseId != found.WarehouseId) return NotFound<ReservationResolution>(ReservationResolutionCodes.NotFound);
                if (res.Status != ResolutionStatus.Pending) return Conflict<ReservationResolution>(ReservationResolutionCodes.NotPending);
                if (res.RequestedBy == user) return Conflict<ReservationResolution>(ReservationResolutionCodes.SameUser);
                var rev = await unit.GetReversalAsync(res.ReversalRef, ct);
                if (rev is null) return NotFound<ReservationResolution>(ReservationResolutionCodes.ReversalNotFound);
                if (rev.AuthorUserId == user) return Conflict<ReservationResolution>(ReservationResolutionCodes.ReversalAuthor);

                var ids = res.Selected.Select(s => s.ReservationId).OrderBy(i => i).ToList();
                var rows = await unit.LockReservationsAsync(ids, ct);
                var now = unit.NowUtc;
                var byId = rows.ToDictionary(r => r.Id);
                foreach (var s in res.Selected)
                    if (!byId.TryGetValue(s.ReservationId, out var r) || r.Revision != s.Revision || !r.Holds(now) || r.ItemId != res.ItemId || r.WarehouseId != res.WarehouseId)
                        return Conflict<ReservationResolution>(ReservationResolutionCodes.Stale);
                var shortfall = await unit.ShortfallAsync(res.ReversalRef, ct);
                if (shortfall <= 0 || res.Selected.Sum(s => s.Quantity) < shortfall) return Conflict<ReservationResolution>(ReservationResolutionCodes.Stale);

                // all-or-nothing: any false/exception aborts the unit of work, which rolls back every release already done
                foreach (var s in res.Selected.OrderBy(x => x.ReservationId))
                {
                    var a = new ReservationAuditEntry(ReservationAuditEvents.Released, user, s.ReservationId, $"reservation {s.ReservationId} released by resolution {res.Id}: {res.Reason} (warehouse {res.WarehouseId})");
                    if (!await unit.ReleaseForResolutionAsync(s.ReservationId, s.Revision, res.Id, user, res.Reason, a, ct)) throw new Abort(ReservationResolutionCodes.Stale);
                }
                var audit = new ReservationAuditEntry(ReservationResolutionAuditEvents.Approved, user, res.Id,
                    $"resolution {res.Id} approved for reversal {res.ReversalRef}, requested by {res.RequestedBy}, {res.Selected.Count} reservations released (warehouse {res.WarehouseId})");
                if (!await unit.RecordApprovalAsync(res.Id, user, audit, ct)) throw new Abort(ReservationResolutionCodes.NotPending);
                return ConfigResult<ReservationResolution>.Ok(res with { Status = ResolutionStatus.Approved, ApprovedBy = user, ApprovedAtUtc = now });
            }, ct);
        }
        catch (Abort a) { return Conflict<ReservationResolution>(a.Code); }
    }
}
