using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using ISR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using NF = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NegativeStockItemFlag;
using SA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockAdjustment;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;
using SDL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocumentLine;
using ST = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Stocktake;
using SAL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockAdjustmentLine;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockAdjustmentPosting;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using STL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StocktakeLine;

namespace Hasm.Infrastructure.Inventory;

/// <summary>Stable codes of the tracking flag rules (Phase 3.8C slice S1a; data, AR/EN texts in the frontend catalogs).</summary>
public static class TrackingFlagCodes
{
    public const string SerialNeedsWholeUnit = "serial_item_needs_whole_unit";
    public const string ChangeItemHasStock = "tracking_change_item_has_stock";
    public const string ChangeItemInUse = "tracking_change_item_in_use";
    public const string ChangeNegativeEligible = "tracking_change_item_negative_eligible";
    /// <summary>Phase 3.8C slice S2b (company migration 0057, T10): switching a tracking flag OFF is refused while the item has a tracking balance (a lot balance other than zero or a serial number in stock).</summary>
    public const string ChangeItemHasTrackingBalance = "tracking_change_item_has_tracking_balance";
}

/// <summary>A refusal of a tracking flag rule: the status and code the item writers relay, and the field the code belongs to (null for a conflict of the whole record).</summary>
public sealed record TrackingFlagRefusal(ConfigStatus Status, string Code, string? Field);

/// <summary>
/// Phase 3.8C slice S1a (design `docs/PHASE-3.8C-DESIGN.md` 5.1, invariants T6 and T10, owner decisions D-219 and D-256; no migration, nothing activated): the ONE shared rule of the three tracking flags
/// (lot, serial, expiry) of an item, used by every item writer through <c>CompanyInventoryService</c> (create, update, and the items import, which creates through the same function). (1) A serial item needs a base unit
/// without decimals. (2) Switching a flag ON is refused while the item holds a non-zero cost position in any warehouse, or sits on an open stock document, stocktake or adjustment (an approved stocktake that can still produce an adjustment line for it counts as open), or has the negative-stock eligibility flag set (latest row of the flag history). Switching a flag OFF is refused while the item is on an open obligation and, since slice S2b (company migration 0057), while it has a tracking balance (the database trigger of 0057 enforces the same for every writer). The rule is a SERVICE rule: raw SQL is not stopped before the database trigger of slice S1b. The refusal
/// <c>tracked_item_not_supported_yet</c> of the costing, stock document and stocktake services is untouched: a tracked item still cannot be moved, counted or costed.
/// </summary>
public static class TrackingFlagRules
{
    /// <summary>Pure part: the whole-unit rule of serial items.</summary>
    public static TrackingFlagRefusal? CheckSerialUnit(bool isSerial, int baseUnitDecimals)
        => isSerial && baseUnitDecimals > 0 ? new TrackingFlagRefusal(ConfigStatus.Invalid, TrackingFlagCodes.SerialNeedsWholeUnit, "isSerial") : null;

    /// <summary>Pure part: which flags go from on to off.</summary>
    public static bool SwitchesAnyFlagOff(bool lot, bool serial, bool expiry, bool wasLot, bool wasSerial, bool wasExpiry) => (!lot && wasLot) || (!serial && wasSerial) || (!expiry && wasExpiry);

    /// <summary>Pure part: which flags go from off to on.</summary>
    public static bool SwitchesAnyFlagOn(bool lot, bool serial, bool expiry, bool wasLot, bool wasSerial, bool wasExpiry) => (lot && !wasLot) || (serial && !wasSerial) || (expiry && !wasExpiry);

    /// <summary>
    /// Database part, inside the writer's transaction with the item row already locked by the caller (update) or new (create: nothing can exist for a new item, so only the pure unit rule applies there).
    /// Returns the first refusal or null.
    /// </summary>
    public static async Task<TrackingFlagRefusal?> CheckSwitchOnAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid itemId, CancellationToken ct)
    {
        await using (var q = new NpgsqlCommand($"SELECT coalesce((SELECT {NF.Eligible} FROM {NF.Table} WHERE {NF.ItemId} = @i ORDER BY {NF.Id} DESC LIMIT 1), false)", conn, tx))
        {
            q.Parameters.AddWithValue("i", itemId);
            if ((bool)(await q.ExecuteScalarAsync(ct))!) return new TrackingFlagRefusal(ConfigStatus.Conflict, TrackingFlagCodes.ChangeNegativeEligible, null);
        }
        await using (var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {CP.Table} WHERE {CP.ItemId} = @i AND {CP.Quantity} <> 0)", conn, tx))
        {
            q.Parameters.AddWithValue("i", itemId);
            if ((bool)(await q.ExecuteScalarAsync(ct))!) return new TrackingFlagRefusal(ConfigStatus.Conflict, TrackingFlagCodes.ChangeItemHasStock, null);
        }
        return await CheckOpenAsync(conn, tx, itemId, ct);
    }

    /// <summary>
    /// Switching a flag OFF (design T10): refused while the item is on an open obligation (the same definition as for switching ON) and, since slice S2b (company migration 0057), while it has a tracking balance (a lot balance other than zero or
    /// a serial number in stock; the database trigger of 0057 enforces the same rule for every other writer). The service answers first with the stable code.
    /// </summary>
    public static async Task<TrackingFlagRefusal?> CheckSwitchOffAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid itemId, CancellationToken ct)
    {
        if (await CheckOpenAsync(conn, tx, itemId, ct) is { } open) return open;
        await using var q = new NpgsqlCommand(
            $"SELECT EXISTS (SELECT 1 FROM {TB.Table} WHERE {TB.ItemId} = @i AND {TB.Quantity} <> 0) OR EXISTS (SELECT 1 FROM {ISR.Table} WHERE {ISR.ItemId} = @i AND {ISR.State} = 1)", conn, tx);
        q.Parameters.AddWithValue("i", itemId);
        return (bool)(await q.ExecuteScalarAsync(ct))! ? new TrackingFlagRefusal(ConfigStatus.Conflict, TrackingFlagCodes.ChangeItemHasTrackingBalance, null) : null;
    }

    /// <summary>Open obligations (the definition shared by switching on and off).</summary>
    private static async Task<TrackingFlagRefusal?> CheckOpenAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid itemId, CancellationToken ct)
    {
        // open obligations (design 5.1 and CQ-9 "nothing open"): a Draft, Submitted or Approved-but-not-executed stock document (no stock posting yet) naming the item; a Draft or Submitted stocktake naming it;
        // a generated stock adjustment of the item that is not posted yet. An APPROVED stocktake is open for the item only while it can still produce an adjustment line for it: no adjustment generated yet AND a non-zero variance
        // between the counted base quantity and the CURRENT book quantity at the count date (the rule the adjustment generation applies), so a count that matches the book never blocks the item for ever.
        await using (var q = new NpgsqlCommand(
            $"SELECT EXISTS (SELECT 1 FROM {SDL.Table} l JOIN {SD.Table} d ON d.{SD.Id} = l.{SDL.DocumentId} WHERE l.{SDL.ItemId} = @i AND (d.{SD.Status} IN (1, 2) OR (d.{SD.Status} = 3 AND NOT EXISTS (SELECT 1 FROM {SP.Table} p WHERE p.{SP.DocumentId} = d.{SD.Id})))) " +
            $"OR EXISTS (SELECT 1 FROM {STL.Table} l JOIN {ST.Table} s ON s.{ST.Id} = l.{STL.StocktakeId} WHERE l.{STL.ItemId} = @i AND s.{ST.Status} IN (1, 2)) " +
            $"OR EXISTS (SELECT 1 FROM {SAL.Table} l JOIN {SA.Table} a ON a.{SA.Id} = l.{SAL.AdjustmentId} WHERE l.{SAL.ItemId} = @i AND NOT EXISTS (SELECT 1 FROM {AP.Table} p WHERE p.{AP.AdjustmentId} = a.{SA.Id}))", conn, tx))
        {
            q.Parameters.AddWithValue("i", itemId);
            if ((bool)(await q.ExecuteScalarAsync(ct))!) return new TrackingFlagRefusal(ConfigStatus.Conflict, TrackingFlagCodes.ChangeItemInUse, null);
        }
        var approved = new List<(Guid Warehouse, DateOnly Date, decimal Counted)>();
        await using (var q = new NpgsqlCommand(
            $"SELECT s.{ST.WarehouseId}, s.{ST.CountDate}, l.{STL.CountedBaseQuantity} FROM {STL.Table} l JOIN {ST.Table} s ON s.{ST.Id} = l.{STL.StocktakeId} WHERE l.{STL.ItemId} = @i AND s.{ST.Status} = 3 AND l.{STL.CountedBaseQuantity} IS NOT NULL " +
            $"AND NOT EXISTS (SELECT 1 FROM {SA.Table} a WHERE a.{SA.StocktakeId} = s.{ST.Id})", conn, tx))
        {
            q.Parameters.AddWithValue("i", itemId);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) approved.Add((r.GetGuid(0), r.GetFieldValue<DateOnly>(1), r.GetDecimal(2)));
        }
        foreach (var (warehouse, date, counted) in approved)
        {
            var book = await StocktakeService.BookAsync(conn, tx!, warehouse, date, [itemId], ct);
            if (counted != book.GetValueOrDefault(itemId)) return new TrackingFlagRefusal(ConfigStatus.Conflict, TrackingFlagCodes.ChangeItemInUse, null);
        }
        return null;
    }
}
