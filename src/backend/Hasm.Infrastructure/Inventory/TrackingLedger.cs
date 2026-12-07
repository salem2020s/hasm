using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;

namespace Hasm.Infrastructure.Inventory;

/// <summary>What a tracking write registered (carried into the posting's audit detail).</summary>
internal sealed record TrackingWriteResult(int LotsCreated, int SerialsRegistered, int Entries);

/// <summary>
/// Phase 3.8C S2c (design 5.2, plan S2c): writes the lot and serial register rows, the tracking ledger entries and the balances of a RECEIPT posting, in the stock posting transaction, AFTER the costing engine took the position locks (position lock first) and
/// after the posting lines exist (the entry's parent). Lock order beyond the position lock (design 5.2, review L1): the lot and serial rows are taken in a deterministic order (item, then lot code or serial ascending, ordinal; all lots of the document before all
/// its serials), and a duplicate is decided by the unique index (INSERT ... ON CONFLICT DO NOTHING waits for a concurrent inserter, so exactly one of N parallel receipts of the same new serial or lot code creates the row and neither a duplicate nor a deadlock can result).
/// Tracking never changes cost: nothing here reads or writes a cost figure (T5). The deferred constraint triggers of migrations 0056 and 0057 recheck the balances, serial states and the tracked quantity against the cost position at commit.
/// </summary>
internal static class TrackingLedger
{
    private sealed record Detail(int LineIndex, int RowIndex, int LineNo, Guid ItemId, StockDocumentValidation.TrackingRow Row);

    /// <summary>True when the line's item (by flags read from the database) is tracked: the caller uses it to set the engine opt-in and to refuse the obligation-settling variant.</summary>
    internal static async Task<HashSet<Guid>> TrackedItemsAsync(CompanyAuditedWork work, IEnumerable<Guid> itemIds, CancellationToken ct)
    {
        var set = new HashSet<Guid>();
        await using var q = new NpgsqlCommand($"SELECT {CompanySchema.Item.Id} FROM {CompanySchema.Item.Table} WHERE {CompanySchema.Item.Id} = ANY(@ids) AND ({CompanySchema.Item.IsLot} OR {CompanySchema.Item.IsSerial} OR {CompanySchema.Item.HasExpiry})", work.Connection, work.Transaction);
        q.Parameters.Add(new NpgsqlParameter("ids", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid) { Value = itemIds.Distinct().ToArray() });
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) set.Add(r.GetGuid(0));
        return set;
    }

    internal static async Task<TrackingWriteResult> WriteReceiptAsync(CompanyAuditedWork work, StockDocumentView doc, Guid postingId, Guid warehouseId, DateOnly effective, DateTime now, CancellationToken ct)
    {
        var details = new List<Detail>();
        for (var i = 0; i < doc.Lines.Count; i++)
        {
            var rows = StockDocumentService.TrackingOf(doc.Lines[i]);
            if (rows is null) continue;
            for (var m = 0; m < rows.Count; m++) details.Add(new Detail(i, m, doc.Lines[i].LineNo, doc.Lines[i].ItemId, rows[m]));
        }
        if (details.Count == 0) return new TrackingWriteResult(0, 0, 0);
        int lotsCreated = 0, serialsRegistered = 0, entries = 0;

        // 1. lots: ensure each (item, code) in deterministic order; an existing lot must carry the same dates (CQ-17)
        var lotIds = new Dictionary<(Guid, string), Guid>();
        foreach (var d in details.Where(x => x.Row.Lot is not null).OrderBy(x => x.ItemId.ToString("N"), StringComparer.Ordinal).ThenBy(x => x.Row.Lot, StringComparer.Ordinal).ThenBy(x => x.LineIndex).ThenBy(x => x.RowIndex))
        {
            var key = (d.ItemId, d.Row.Lot!);
            if (lotIds.ContainsKey(key)) continue;
            var id = Guid.NewGuid();
            await using (var ins = new NpgsqlCommand(
                $"INSERT INTO {LOT.Table} ({LOT.Id}, {LOT.ItemId}, {LOT.LotCode}, {LOT.ManufacturedOn}, {LOT.ExpiresOn}, {LOT.FirstDocumentId}, {LOT.CreatedAtUtc}) VALUES (@id, @i, @c, @mf, @ex, @doc, @now) " +
                $"ON CONFLICT ({LOT.ItemId}, {LOT.LotCode}) DO NOTHING RETURNING {LOT.Id}", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("i", d.ItemId); ins.Parameters.AddWithValue("c", d.Row.Lot!);
                ins.Parameters.AddWithValue("mf", (object?)d.Row.Manufactured ?? DBNull.Value); ins.Parameters.AddWithValue("ex", (object?)d.Row.Expiry ?? DBNull.Value);
                ins.Parameters.AddWithValue("doc", doc.Id); ins.Parameters.AddWithValue("now", now);
                if (await ins.ExecuteScalarAsync(ct) is Guid created) { lotIds[key] = created; lotsCreated++; continue; }
            }
            await using var sel = new NpgsqlCommand($"SELECT {LOT.Id}, {LOT.ManufacturedOn}, {LOT.ExpiresOn} FROM {LOT.Table} WHERE {LOT.ItemId} = @i AND {LOT.LotCode} = @c", work.Connection, work.Transaction);
            sel.Parameters.AddWithValue("i", d.ItemId); sel.Parameters.AddWithValue("c", d.Row.Lot!);
            await using var r = await sel.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            var existingMf = r.IsDBNull(1) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(1);
            var existingEx = r.IsDBNull(2) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(2);
            if (existingMf != d.Row.Manufactured || existingEx != d.Row.Expiry)
                throw new StockDocumentService.Abort(ConfigStatus.Conflict, "lot_attribute_mismatch", [new FieldError($"lines[{d.LineIndex}].tracking[{d.RowIndex}]", "lot_attribute_mismatch")]);
            lotIds[key] = r.GetGuid(0);
        }

        // 2. the lot entries and balances (the position lock of each item and warehouse is already held)
        foreach (var d in details.Where(x => x.Row.Lot is not null).OrderBy(x => x.ItemId.ToString("N"), StringComparer.Ordinal).ThenBy(x => x.Row.Lot, StringComparer.Ordinal).ThenBy(x => x.LineIndex).ThenBy(x => x.RowIndex))
        {
            var lot = lotIds[(d.ItemId, d.Row.Lot!)];
            await InsertEntryAsync(work, postingId, d, warehouseId, lot, null, effective, now, ct);
            entries++;
            await using var bal = new NpgsqlCommand(
                $"INSERT INTO {TB.Table} ({TB.ItemId}, {TB.WarehouseId}, {TB.LotId}, {TB.Quantity}, {TB.UpdatedAtUtc}) VALUES (@i, @w, @l, @q, @now) " +
                $"ON CONFLICT ({TB.ItemId}, {TB.WarehouseId}, {TB.LotId}) DO UPDATE SET {TB.Quantity} = {TB.Table}.{TB.Quantity} + EXCLUDED.{TB.Quantity}, {TB.UpdatedAtUtc} = EXCLUDED.{TB.UpdatedAtUtc}", work.Connection, work.Transaction);
            bal.Parameters.AddWithValue("i", d.ItemId); bal.Parameters.AddWithValue("w", warehouseId); bal.Parameters.AddWithValue("l", lot); bal.Parameters.AddWithValue("q", d.Row.Quantity); bal.Parameters.AddWithValue("now", now);
            await bal.ExecuteNonQueryAsync(ct);
        }

        // 3. serials: register each new serial (unique per item for all time, CQ-1) and its IN entry; the unique index decides a concurrent duplicate
        foreach (var d in details.Where(x => x.Row.Serial is not null).OrderBy(x => x.ItemId.ToString("N"), StringComparer.Ordinal).ThenBy(x => x.Row.Serial, StringComparer.Ordinal))
        {
            var id = Guid.NewGuid();
            await using (var ins = new NpgsqlCommand(
                $"INSERT INTO {SER.Table} ({SER.Id}, {SER.ItemId}, {SER.SerialNo}, {SER.LotId}, {SER.ExpiresOn}, {SER.FirstDocumentId}, {SER.State}, {SER.WarehouseId}, {SER.CreatedAtUtc}) VALUES (@id, @i, @s, NULL, @ex, @doc, 1, @w, @now) " +
                $"ON CONFLICT ({SER.ItemId}, {SER.SerialNo}) DO NOTHING RETURNING {SER.Id}", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("i", d.ItemId); ins.Parameters.AddWithValue("s", d.Row.Serial!);
                ins.Parameters.AddWithValue("ex", (object?)d.Row.Expiry ?? DBNull.Value); ins.Parameters.AddWithValue("doc", doc.Id); ins.Parameters.AddWithValue("w", warehouseId); ins.Parameters.AddWithValue("now", now);
                if (await ins.ExecuteScalarAsync(ct) is not Guid) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "serial_duplicate", [new FieldError($"lines[{d.LineIndex}].tracking[{d.RowIndex}].serial", "serial_duplicate")]);
            }
            await InsertEntryAsync(work, postingId, d, warehouseId, null, id, effective, now, ct);
            serialsRegistered++; entries++;
        }
        // 4. T1 with a clean refusal: the tracked quantity of each item in the warehouse equals the cost position (the deferred triggers of migration 0057 enforce the same at commit for every writer). A tracked item that already holds stock without tracking
        // (a legacy item, plan CQ-15) cannot be received into until that stock is brought under tracking; the receipt is refused, nothing is written.
        foreach (var item in details.Select(x => x.ItemId).Distinct().OrderBy(x => x.ToString("N"), StringComparer.Ordinal))
        {
            await using var q = new NpgsqlCommand(
                $"SELECT coalesce((SELECT p.{CP.Quantity} FROM {CP.Table} p WHERE p.{CP.ItemId} = @i AND p.{CP.WarehouseId} = @w), 0) = " +
                $"coalesce((SELECT sum(b.{TB.Quantity}) FROM {TB.Table} b WHERE b.{TB.ItemId} = @i AND b.{TB.WarehouseId} = @w), 0) + (SELECT count(*) FROM {SER.Table} s WHERE s.{SER.ItemId} = @i AND s.{SER.State} = 1 AND s.{SER.WarehouseId} = @w)", work.Connection, work.Transaction);
            q.Parameters.AddWithValue("i", item); q.Parameters.AddWithValue("w", warehouseId);
            if (await q.ExecuteScalarAsync(ct) is not true) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "tracking_position_mismatch");
        }
        return new TrackingWriteResult(lotsCreated, serialsRegistered, entries);
    }

    private static async Task InsertEntryAsync(CompanyAuditedWork work, Guid postingId, Detail d, Guid warehouseId, Guid? lotId, Guid? serialId, DateOnly effective, DateTime now, CancellationToken ct)
    {
        await using var e = new NpgsqlCommand(
            $"INSERT INTO {TE.Table} ({TE.PostingId}, {TE.PostingLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.LotId}, {TE.SerialId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) VALUES (@p, @n, @i, @w, @l, @s, 1, @q, @d, @now)", work.Connection, work.Transaction);
        e.Parameters.AddWithValue("p", postingId); e.Parameters.AddWithValue("n", d.LineNo); e.Parameters.AddWithValue("i", d.ItemId); e.Parameters.AddWithValue("w", warehouseId);
        e.Parameters.AddWithValue("l", (object?)lotId ?? DBNull.Value); e.Parameters.AddWithValue("s", (object?)serialId ?? DBNull.Value);
        e.Parameters.AddWithValue("q", d.Row.Quantity); e.Parameters.AddWithValue("d", effective); e.Parameters.AddWithValue("now", now);
        await e.ExecuteNonQueryAsync(ct);
    }
}
