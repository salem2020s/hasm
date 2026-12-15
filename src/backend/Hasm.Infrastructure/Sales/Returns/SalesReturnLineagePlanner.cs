namespace Hasm.Infrastructure.Sales.Returns;

/// <summary>Refusal codes of the tracked sales return lineage (N6-T1, D-634/D-640). The eligibility codes of <see cref="SalesReturnRefusal"/> and the row-shape codes of <see cref="SalesTrackedRefusal"/> are reused unchanged.</summary>
public static class SalesReturnLineageRefusal
{
    public const string RowNotDelivered = "return_tracking_not_in_original";
    public const string ExceedsDelivered = "return_tracking_exceeds_delivered";
    public const string SerialAlreadyInStock = "return_serial_already_in_stock";
    public const string RowsOnUntrackedOriginal = "return_tracking_rows_on_untracked_original";
}

/// <summary>What the original sale delivered for one lot or serial of the line, and what earlier returns already took back (read from the tracking entries of the original posting and of earlier returns).</summary>
public sealed record SalesDeliveredIdentity(string? Lot, string? Serial, decimal Delivered, decimal AlreadyReturned);

/// <summary>
/// PURE, INERT planner of the tracking side of a tracked sales RETURN. The existing eligibility check (<see cref="SalesReturnEligibilityCheck"/>) refuses every tracked original; this planner completes it: it runs the SAME eligibility rules (original, finality, party,
/// currency, period, returnable quantity) on the original taken as quantity-only, then requires lineage. A return names the exact lots and serials it takes back: each must be one the ORIGINAL delivered, the quantity per lot may not exceed what that lot delivered minus what
/// earlier returns took back, a serial is one unit that must currently be OUT of stock (a returned serial returns to the register, it is never created), and the rows add up to the returned quantity. No lot or serial is ever created or chosen by the server (3.8C: only a
/// receipt creates identities). The result is a list of inflow movements (the warehouse is the posting's, chosen by the later wiring); it prices nothing (no cost, tax or revenue figure: those are an open mapping decision) and posts nothing.
/// Not decided here (recorded in the REQUEST, not invented): whether stock past its expiry date may re-enter by a return.
/// </summary>
public static class SalesReturnLineagePlanner
{
    public static SalesTrackedPlanResult Plan(SalesReturnOriginal? original, SalesReturnRequest request, Guid itemId, IReadOnlyList<SalesDeliveredIdentity> delivered, IReadOnlyList<SalesTrackingRow> rows, IReadOnlyList<SalesSerialFact> serials)
    {
        ArgumentNullException.ThrowIfNull(request);
        var elig = SalesReturnEligibilityCheck.Check(original is null ? null : original with { IsTracked = false }, request);
        if (!elig.Eligible) return SalesTrackedPlanResult.Refuse(elig.RefusalCode!);
        if (!original!.IsTracked) return rows.Count > 0 ? SalesTrackedPlanResult.Refuse(SalesReturnLineageRefusal.RowsOnUntrackedOriginal) : new(new SalesTrackedPlan([]), null, null);
        if (rows.Count == 0) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.TrackingRowsRequired);
        foreach (var r in rows)
        {
            var hasLot = !string.IsNullOrEmpty(r.Lot); var hasSerial = !string.IsNullOrEmpty(r.Serial);
            if (hasLot == hasSerial || r.Lot is { Length: 0 } || r.Serial is { Length: 0 } || r.Quantity <= 0m) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.RowShapeInvalid);
            if (hasSerial && r.Quantity != 1m) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.SerialQuantityNotOne);
        }
        if (rows.Sum(r => r.Quantity) != request.Quantity) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.QuantityMismatch);

        foreach (var g in rows.Where(r => r.Lot is not null).GroupBy(r => r.Lot!).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var d = delivered.FirstOrDefault(x => string.Equals(x.Lot, g.Key, StringComparison.Ordinal));
            if (d is null) return SalesTrackedPlanResult.Refuse(SalesReturnLineageRefusal.RowNotDelivered);
            if (g.Sum(r => r.Quantity) > d.Delivered - d.AlreadyReturned) return SalesTrackedPlanResult.Refuse(SalesReturnLineageRefusal.ExceedsDelivered);
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in rows.Where(r => r.Serial is not null).OrderBy(r => r.Serial, StringComparer.Ordinal))
        {
            if (!seen.Add(r.Serial!)) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.DuplicateSerial);
            var d = delivered.FirstOrDefault(x => string.Equals(x.Serial, r.Serial, StringComparison.Ordinal));
            if (d is null) return SalesTrackedPlanResult.Refuse(SalesReturnLineageRefusal.RowNotDelivered);
            if (d.Delivered - d.AlreadyReturned < 1m) return SalesTrackedPlanResult.Refuse(SalesReturnLineageRefusal.ExceedsDelivered);
            var fact = serials.FirstOrDefault(x => x.ItemId == itemId && string.Equals(x.Serial, r.Serial, StringComparison.Ordinal));
            if (fact is null) return SalesTrackedPlanResult.Refuse(SalesTrackedRefusal.SerialNotFound);
            if (fact.InStock) return SalesTrackedPlanResult.Refuse(SalesReturnLineageRefusal.SerialAlreadyInStock);
        }
        return new(new SalesTrackedPlan([.. rows.Select(r => new SalesTrackingMovement(original.LineNo, itemId, r.Lot, r.Serial, r.Quantity, 1))]), null, null);
    }
}
