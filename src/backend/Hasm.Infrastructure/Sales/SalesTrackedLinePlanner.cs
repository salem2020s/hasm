using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Sales;

/// <summary>
/// Stable refusal codes of the tracked-line sales planning (N6-T1; tracked-item sales are in Release 1, D-634/D-640, while posting stays closed, D-214). The ledger codes are the SAME strings the existing 3.8C tracking ledger raises (TrackingLedger.WriteOutflowAsync),
/// so a later wiring maps one to one: <c>lot_not_found</c>, <c>lot_expired</c>, <c>lot_quantity_insufficient</c>, <c>serial_not_found</c>, <c>serial_not_in_warehouse</c>, <c>serial_expired</c>.
/// </summary>
public static class SalesTrackedRefusal
{
    public const string TrackingRowsRequired = "sales_tracking_rows_required";
    public const string UntrackedItemWithRows = "sales_untracked_item_with_tracking_rows";
    public const string RowShapeInvalid = "sales_tracking_row_needs_exactly_one_of_lot_or_serial";
    public const string QuantityMismatch = "sales_tracking_quantity_differs_from_line";
    public const string SerialQuantityNotOne = "sales_serial_quantity_must_be_one";
    public const string DuplicateSerial = "sales_serial_named_twice";
    public const string LotNotFound = "lot_not_found";
    public const string LotExpired = "lot_expired";
    public const string LotQuantityInsufficient = "lot_quantity_insufficient";
    public const string SerialNotFound = "serial_not_found";
    public const string SerialNotInWarehouse = "serial_not_in_warehouse";
    public const string SerialExpired = "serial_expired";
}

/// <summary>One lot or serial the document NAMES (the server never picks, 3.8C S2d). Exactly one of <see cref="Lot"/> and <see cref="Serial"/>; a serial is one unit.</summary>
public sealed record SalesTrackingRow(string? Lot, string? Serial, decimal Quantity);

/// <summary>A sold line as far as tracking is concerned. <see cref="BaseQuantity"/> is in the item base unit.</summary>
public sealed record SalesTrackedLine(int LineNo, Guid ItemId, bool IsTracked, decimal BaseQuantity, IReadOnlyList<SalesTrackingRow> Rows);

/// <summary>Read-only facts of a lot in the SOURCE warehouse (balance read). <see cref="ExpiresOn"/> is the effective (corrected) expiry date.</summary>
public sealed record SalesLotFact(Guid ItemId, string LotCode, DateOnly? ExpiresOn, decimal OnHand);

/// <summary>Read-only facts of a serial register row: in stock in a warehouse, or out.</summary>
public sealed record SalesSerialFact(Guid ItemId, string Serial, bool InStock, Guid? WarehouseId, DateOnly? ExpiresOn);

/// <summary>One planned tracking movement. Direction numbering is the ledger's: 1 in, 2 out. It carries NO cost figure (tracking never changes cost, T5) and nothing here posts.</summary>
public sealed record SalesTrackingMovement(int LineNo, Guid ItemId, string? Lot, string? Serial, decimal Quantity, short Direction);

public sealed record SalesTrackedPlan(IReadOnlyList<SalesTrackingMovement> Movements);

public sealed record SalesTrackedPlanResult(SalesTrackedPlan? Plan, string? RefusalCode, int? LineNo)
{
    public bool Accepted => Plan is not null;
    public static SalesTrackedPlanResult Refuse(string code, int? lineNo = null) => new(null, code, lineNo);
}

/// <summary>
/// PURE, INERT planner of the tracking side of a sales DELIVERY (an outflow from the source warehouse). It validates the rows a document names against read-only facts and returns the movements the stock posting would register; it reads and writes nothing,
/// posts nothing and carries no cost (T5). Rules are those of the existing ledger (<c>TrackingLedger.WriteOutflowAsync</c>, 3.8C S2d/S3a): the rows name existing lots and serials; a lot's quantity (summed over all rows of the document naming it) may not exceed
/// the balance; a serial must be in stock in the source warehouse and appear once; stock whose effective expiry date is on or before the operative date (the later of the effective date and the posting date) is refused, no override. An untracked item takes no
/// rows; a tracked item needs rows that add up to the line quantity. The first refusal in line order (then lots, then serials, each in ordinal order) is returned.
/// </summary>
public static class SalesTrackedLinePlanner
{
    public static SalesTrackedPlanResult PlanDelivery(IReadOnlyList<SalesTrackedLine> lines, Guid sourceWarehouseId, IReadOnlyList<SalesLotFact> lots, IReadOnlyList<SalesSerialFact> serials, DateOnly operativeDate)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var ordered = lines.OrderBy(l => l.LineNo).ToList();
        foreach (var l in ordered)
        {
            if (!l.IsTracked) { if (l.Rows.Count > 0) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.UntrackedItemWithRows, l.LineNo); continue; }
            if (l.Rows.Count == 0) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.TrackingRowsRequired, l.LineNo);
            foreach (var r in l.Rows)
            {
                var hasLot = !string.IsNullOrEmpty(r.Lot); var hasSerial = !string.IsNullOrEmpty(r.Serial);
                if (hasLot == hasSerial || r.Lot is { Length: 0 } || r.Serial is { Length: 0 } || r.Quantity <= 0m) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.RowShapeInvalid, l.LineNo);
                if (hasSerial && r.Quantity != 1m) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.SerialQuantityNotOne, l.LineNo);
            }
            if (l.Rows.Sum(r => r.Quantity) != l.BaseQuantity) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.QuantityMismatch, l.LineNo);
        }

        var tracked = ordered.Where(l => l.IsTracked).ToList();
        var details = tracked.SelectMany(l => l.Rows.Select((r, i) => (Line: l, Row: r, Index: i))).ToList();

        foreach (var g in details.Where(d => d.Row.Lot is not null).GroupBy(d => (d.Line.ItemId, Lot: d.Row.Lot!)).OrderBy(g => g.Key.ItemId.ToString("N"), StringComparer.Ordinal).ThenBy(g => g.Key.Lot, StringComparer.Ordinal))
        {
            var first = g.First();
            var fact = lots.FirstOrDefault(f => f.ItemId == g.Key.ItemId && string.Equals(f.LotCode, g.Key.Lot, StringComparison.Ordinal));
            if (fact is null) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.LotNotFound, first.Line.LineNo);
            if (TrackingExpiry.IsExpired(fact.ExpiresOn, operativeDate)) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.LotExpired, first.Line.LineNo);
            if (g.Sum(d => d.Row.Quantity) > fact.OnHand) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.LotQuantityInsufficient, first.Line.LineNo);
        }

        var seen = new HashSet<(Guid, string)>();
        foreach (var d in details.Where(d => d.Row.Serial is not null).OrderBy(d => d.Line.ItemId.ToString("N"), StringComparer.Ordinal).ThenBy(d => d.Row.Serial, StringComparer.Ordinal))
        {
            if (!seen.Add((d.Line.ItemId, d.Row.Serial!))) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.DuplicateSerial, d.Line.LineNo);
            var fact = serials.FirstOrDefault(f => f.ItemId == d.Line.ItemId && string.Equals(f.Serial, d.Row.Serial, StringComparison.Ordinal));
            if (fact is null) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.SerialNotFound, d.Line.LineNo);
            if (!fact.InStock || fact.WarehouseId != sourceWarehouseId) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.SerialNotInWarehouse, d.Line.LineNo);
            if (TrackingExpiry.IsExpired(fact.ExpiresOn, operativeDate)) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.SerialExpired, d.Line.LineNo);
        }

        return new(new SalesTrackedPlan([.. details.Select(d => new SalesTrackingMovement(d.Line.LineNo, d.Line.ItemId, d.Row.Lot, d.Row.Serial, d.Row.Quantity, 2))]), null, null);
    }
}
