using System.Globalization;

namespace Hasm.Infrastructure.Inventory;

/// <summary>
/// Phase 3.8C S2c (design 5.2, plan S2c; pure, no database): the rules of the tracking detail rows of a RECEIPT line of a tracked item against the item flags and the line's base quantity. Every refusal is a stable field code
/// (<c>docs/COORDINATION.md</c> section (i)): <c>tracking_required</c>, <c>tracking_incomplete</c> (the rows do not add up to the base quantity EXACTLY), <c>tracking_kind_mismatch</c> (a lot row for a serial item or the reverse),
/// <c>tracking_duplicate</c>, <c>serial_duplicate</c>, <c>serial_quantity_not_whole</c>, <c>expiry_date_required</c>, <c>tracking_not_allowed</c> (a date the item flags do not allow), <c>lot_attribute_mismatch</c> (one lot code with two sets of dates, CQ-17).
/// An item with ONLY the expiry flag is tracked by date batches whose lot code is the expiry date (CQ-8).
/// </summary>
internal static class StockTrackingRules
{
    internal static string BatchCode(DateOnly expiry) => expiry.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Validates and returns the normalised rows (a date batch gets its lot code).</summary>
    internal static IReadOnlyList<StockDocumentValidation.TrackingRow> CheckLine(StockDocumentService.ItemRow item, IReadOnlyList<StockDocumentValidation.TrackingRow>? rows, decimal baseQuantity, string line, int baseDecimals, bool outflow = false)
    {
        var field = line + ".tracking";
        if (rows is null || rows.Count == 0) throw StockDocumentService.Invalid(field, "tracking_required");
        var dateBatch = item.HasExpiry && !item.IsLot && !item.IsSerial;
        var result = new List<StockDocumentValidation.TrackingRow>(rows.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        decimal sum = 0;
        if (item.IsSerial && baseQuantity != decimal.Truncate(baseQuantity)) throw StockDocumentService.Invalid(line + ".quantity", "serial_quantity_not_whole");
        for (var m = 0; m < rows.Count; m++)
        {
            var r = rows[m];
            var f = $"{field}[{m}]";
            if (item.IsSerial != (r.Serial is not null)) throw StockDocumentService.Invalid(f, "tracking_kind_mismatch");
            // Phase 3.8C S2d (CQ-7): an ISSUE or TRANSFER row only NAMES an existing lot (code) or serial; the dates belong to the register and are never restated (a date batch of an expiry-only item is named by its expiry date, which is its code, CQ-8)
            if (outflow)
            {
                if (r.Manufactured is not null || (r.Expiry is not null && !dateBatch)) throw StockDocumentService.Invalid(f + (r.Manufactured is not null ? ".manufacturingDate" : ".expiryDate"), "tracking_not_allowed");
                if (dateBatch && r.Expiry is null) throw StockDocumentService.Invalid(f + ".expiryDate", "expiry_date_required");
            }
            else if (item.HasExpiry && r.Expiry is null) throw StockDocumentService.Invalid(f + ".expiryDate", "expiry_date_required");
            if (!outflow && !item.HasExpiry && r.Expiry is not null) throw StockDocumentService.Invalid(f + ".expiryDate", "tracking_not_allowed");
            if (!outflow && item.IsSerial && r.Manufactured is not null) throw StockDocumentService.Invalid(f + ".manufacturingDate", "tracking_not_allowed");
            var lot = r.Lot;
            if (dateBatch)
            {
                if (lot is not null && lot != BatchCode(r.Expiry!.Value)) throw StockDocumentService.Invalid(f + ".lotCode", "lot_attribute_mismatch");
                lot = BatchCode(r.Expiry!.Value);
            }
            else if (!item.IsSerial && lot is null) throw StockDocumentService.Invalid(f + ".lotCode", "required");
            if (!seen.Add(item.IsSerial ? "S" + r.Serial : "L" + lot)) throw StockDocumentService.Invalid(f + (item.IsSerial ? ".serial" : ".lotCode"), item.IsSerial ? "serial_duplicate" : "tracking_duplicate");
            if (!StockDocumentValidation.FitsDecimals(r.Quantity, baseDecimals)) throw StockDocumentService.Invalid(f + ".baseQuantity", "base_quantity_precision_exceeded");   // never rounded: a row carries the base unit's decimals at most
            sum += r.Quantity;
            result.Add(r with { Lot = lot });
        }
        if (sum != baseQuantity) throw StockDocumentService.Invalid(field, "tracking_incomplete");
        return result;
    }

    /// <summary>Across the lines of one document: a serial number appears once; one lot code of an item carries one set of dates.</summary>
    internal static void CheckAcrossLines(IReadOnlyList<StockDocumentService.Resolved> lines)
    {
        var serials = new HashSet<(Guid, string)>();
        var lots = new Dictionary<(Guid, string), (DateOnly?, DateOnly?)>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Tracking is not { } rows) continue;
            for (var m = 0; m < rows.Count; m++)
            {
                var r = rows[m];
                var f = $"lines[{i}].tracking[{m}]";
                if (r.Serial is not null)
                {
                    if (!serials.Add((lines[i].ItemId, r.Serial))) throw StockDocumentService.Invalid(f + ".serial", "serial_duplicate");
                }
                else
                {
                    var dates = (r.Expiry, r.Manufactured);
                    if (lots.TryGetValue((lines[i].ItemId, r.Lot!), out var first) && first != dates) throw StockDocumentService.Invalid(f, "lot_attribute_mismatch");
                    lots[(lines[i].ItemId, r.Lot!)] = dates;
                }
            }
        }
    }
}
