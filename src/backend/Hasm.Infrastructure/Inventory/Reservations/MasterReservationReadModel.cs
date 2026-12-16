using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>Availability of one (item, warehouse) with the consistency verdict. <see cref="Available"/> is never negative; <see cref="R1Violated"/> says the holding sum exceeds physical on-hand (reported, never hidden).</summary>
public sealed record ReservationAvailabilityReport(Guid ItemId, Guid WarehouseId, decimal OnHand, decimal Reserved, decimal Available, bool R1Violated, bool TotalsInconsistent);

/// <summary>The company's minimum-stock figure for a position (D-300: low stock is judged on PHYSICAL on-hand). Null = no minimum is set. The production adapter is the existing minimum-stock service; none is wired here.</summary>
public interface IReservationMinimumSource
{
    Task<decimal?> MinimumAsync(Guid itemId, Guid warehouseId, CancellationToken ct);
}

/// <summary>
/// M-RES-05: the service READ path for availability and the position summary. Each pair is read ONCE through <see cref="IReservationStore.ReadAvailableAsync"/> (one store instant: on-hand, reserved and available come from the same read) and
/// is then checked, not trusted: a store whose available figure differs from on-hand minus reserved, or whose reserved sum exceeds on-hand (invariant R1), is REPORTED (<see cref="ReservationAvailabilityReport.TotalsInconsistent"/>,
/// <see cref="ReservationAvailabilityReport.R1Violated"/>), the displayed available is clamped at zero, and the on-hand figure is never altered. The low-stock flag stays on physical on-hand (Q-R6) via the B2
/// <see cref="ReservationSummaryProjection"/>. Warehouses the caller may not view are dropped BEFORE any read, so they are indistinguishable from pairs that were not asked for. Nothing is posted or written.
/// </summary>
public sealed class MasterReservationReadModel(IReservationStore store, IReservationAccess access, IReservationMinimumSource minimums, ReservationGate gate)
{
    public const int MaxPairs = 200;
    public const string TooManyPairs = "reservation_summary_too_many_pairs";

    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");

    public static ReservationAvailabilityReport Check(AvailableStockView v)
    {
        var raw = v.OnHand - v.Reserved;
        return new ReservationAvailabilityReport(v.ItemId, v.WarehouseId, v.OnHand, v.Reserved, raw < 0m ? 0m : raw, v.Reserved > v.OnHand, v.Available != raw || v.Reserved < 0m);
    }

    public async Task<ConfigResult<ReservationAvailabilityReport>> AvailabilityAsync(Guid user, Guid company, Guid itemId, Guid warehouseId, CancellationToken ct = default)
    {
        if (!gate.Enabled) return ConfigResult<ReservationAvailabilityReport>.Fail(ConfigStatus.Conflict, ReservationCodes.NotEnabled);
        if (!(await access.WarehousesAsync(user, company, ReservationPermissions.View, ct)).Contains(warehouseId)) return Denied<ReservationAvailabilityReport>();
        return ConfigResult<ReservationAvailabilityReport>.Ok(Check(await store.ReadAvailableAsync(itemId, warehouseId, ct)));
    }

    /// <summary>Summary rows for the requested pairs the caller may view, ordered (item, warehouse). A pair outside the caller's warehouses is simply absent.</summary>
    public async Task<ConfigResult<IReadOnlyList<ReservationSummaryReportRow>>> SummaryAsync(Guid user, Guid company, IReadOnlyCollection<(Guid ItemId, Guid WarehouseId)> pairs, CancellationToken ct = default)
    {
        if (!gate.Enabled) return ConfigResult<IReadOnlyList<ReservationSummaryReportRow>>.Fail(ConfigStatus.Conflict, ReservationCodes.NotEnabled);
        ArgumentNullException.ThrowIfNull(pairs);
        if (pairs.Count > MaxPairs) return ConfigResult<IReadOnlyList<ReservationSummaryReportRow>>.Invalid([new FieldError("pairs", TooManyPairs)]);
        var visible = await access.WarehousesAsync(user, company, ReservationPermissions.View, ct);
        if (visible.Count == 0) return Denied<IReadOnlyList<ReservationSummaryReportRow>>();
        var views = new List<AvailableStockView>(); var reports = new Dictionary<(Guid, Guid), ReservationAvailabilityReport>();
        foreach (var (item, wh) in pairs.Distinct().Where(p => visible.Contains(p.WarehouseId)).OrderBy(p => p.ItemId).ThenBy(p => p.WarehouseId))
        {
            var v = await store.ReadAvailableAsync(item, wh, ct);
            views.Add(v); reports[(item, wh)] = Check(v);
        }
        var minimums_ = new Dictionary<(Guid, Guid), decimal?>();
        foreach (var v in views) minimums_[(v.ItemId, v.WarehouseId)] = await minimums.MinimumAsync(v.ItemId, v.WarehouseId, ct);
        var rows = ReservationSummaryProjection.Project(views, (i, w) => minimums_[(i, w)])
            .Select(r => new ReservationSummaryReportRow(r.ItemId, r.WarehouseId, r.OnHand, r.Reserved, reports[(r.ItemId, r.WarehouseId)].Available, r.LowStock, reports[(r.ItemId, r.WarehouseId)].R1Violated, reports[(r.ItemId, r.WarehouseId)].TotalsInconsistent))
            .ToList();
        return ConfigResult<IReadOnlyList<ReservationSummaryReportRow>>.Ok(rows);
    }
}

public sealed record ReservationSummaryReportRow(Guid ItemId, Guid WarehouseId, decimal OnHand, decimal Reserved, decimal Available, bool? LowStock, bool R1Violated, bool TotalsInconsistent);
