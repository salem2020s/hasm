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

        // CQ-6 (S3a): a lot or serial whose expiry date is not after the receipt date is refused, nothing is written (the whole posting transaction rolls back)
        var receiptDate = TrackingExpiry.OperativeDate(effective, now);
        foreach (var d in details.Where(x => x.Row.Expiry is not null).OrderBy(x => x.LineIndex).ThenBy(x => x.RowIndex))
        {
            // S3b (D-483): a row that names an EXISTING lot and states its register date or its effective date is judged by the EFFECTIVE date (a corrected lot is not refused for its stale original date); any other date is judged as stated
            var judged = d.Row.Expiry;
            if (d.Row.Lot is not null && await ExistingLotDatesAsync(work, d.ItemId, d.Row.Lot, ct) is { } known && (d.Row.Expiry == known.Registered || d.Row.Expiry == known.Effective)) judged = known.Effective;
            if (TrackingExpiry.IsExpired(judged, receiptDate))
                throw new StockDocumentService.Abort(ConfigStatus.Conflict, "receipt_expired", [new FieldError($"lines[{d.LineIndex}].tracking[{d.RowIndex}].expiryDate", "receipt_expired")]);
        }

        // 1. lots: ensure each (item, code) in deterministic order; an existing lot must carry the same dates (CQ-17; the expiry date may be stated as the register date or as the EFFECTIVE (corrected) date, never as any other, S3b D-483)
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
            await using var sel = new NpgsqlCommand($"SELECT l.{LOT.Id}, l.{LOT.ManufacturedOn}, {ExpiryCorrections.LotEffective("l")}, l.{LOT.ExpiresOn} FROM {LOT.Table} l WHERE l.{LOT.ItemId} = @i AND l.{LOT.LotCode} = @c", work.Connection, work.Transaction);
            sel.Parameters.AddWithValue("i", d.ItemId); sel.Parameters.AddWithValue("c", d.Row.Lot!);
            await using var r = await sel.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            var existingMf = r.IsDBNull(1) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(1);
            var existingEx = r.IsDBNull(2) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(2);
            var registeredEx = r.IsDBNull(3) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(3);
            if (existingMf != d.Row.Manufactured || (existingEx != d.Row.Expiry && registeredEx != d.Row.Expiry))
                throw new StockDocumentService.Abort(ConfigStatus.Conflict, "lot_attribute_mismatch", [new FieldError($"lines[{d.LineIndex}].tracking[{d.RowIndex}]", "lot_attribute_mismatch")]);
            lotIds[key] = r.GetGuid(0);
        }

        // 2. serials: register each new serial (unique per item for all time, CQ-1) and its IN entry; the unique index decides a concurrent duplicate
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
        // 3. the lot entries and balances (the position lock of each item and warehouse is already held)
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

        // 4. T1 with a clean refusal (see CheckPositionsAsync)
        await CheckPositionsAsync(work, details.Select(x => x.ItemId), warehouseId, ct);
        return new TrackingWriteResult(lotsCreated, serialsRegistered, entries);
    }

    /// <summary>T1 with a clean refusal: the tracked quantity of each item in the warehouse equals the cost position (the deferred triggers of migration 0057 enforce the same at commit for every writer). A tracked item that already holds stock without tracking
    /// (a legacy item, plan CQ-15) cannot be moved until that stock is brought under tracking; the posting is refused, nothing is written.</summary>
    private static async Task CheckPositionsAsync(CompanyAuditedWork work, IEnumerable<Guid> itemIds, Guid warehouseId, CancellationToken ct)
    {
        foreach (var item in itemIds.Distinct().OrderBy(x => x.ToString("N"), StringComparer.Ordinal))
        {
            await using var q = new NpgsqlCommand(
                $"SELECT coalesce((SELECT p.{CP.Quantity} FROM {CP.Table} p WHERE p.{CP.ItemId} = @i AND p.{CP.WarehouseId} = @w), 0) = " +
                $"coalesce((SELECT sum(b.{TB.Quantity}) FROM {TB.Table} b WHERE b.{TB.ItemId} = @i AND b.{TB.WarehouseId} = @w), 0) + (SELECT count(*) FROM {SER.Table} s WHERE s.{SER.ItemId} = @i AND s.{SER.State} = 1 AND s.{SER.WarehouseId} = @w)", work.Connection, work.Transaction);
            q.Parameters.AddWithValue("i", item); q.Parameters.AddWithValue("w", warehouseId);
            if (await q.ExecuteScalarAsync(ct) is not true) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "tracking_position_mismatch");
        }
    }

    /// <summary>
    /// Phase 3.8C S2d (design 5.2 and 7.1 to 7.3, CQ-7): the tracking of an ISSUE (<paramref name="targetWarehouseId"/> null) or of a TRANSFER (one outflow in the source warehouse and one inflow of the SAME lot or serial identity in the target warehouse; no new lot or serial is
    /// ever created). The rows NAME existing lots and serials; the server never picks. Runs after the costing engine took the position locks (position lock first) and after the posting lines exist. Lock order beyond the position lock: lot balances in (item, lot code)
    /// order (a guarded UPDATE that refuses an overdraft), then serial rows in (item, serial) order (FOR UPDATE), then the entries. Refusals: <c>lot_not_found</c>, <c>lot_quantity_insufficient</c>, <c>serial_not_found</c>, <c>serial_not_in_warehouse</c>.
    /// Tracking never changes cost (T5): nothing here reads or writes a cost figure; the cost effect of a transfer is the engine's (D-018). Expired stock is refused (S3a, CQ-3, CQ-5: no override): <c>lot_expired</c>, <c>serial_expired</c>.
    /// </summary>
    internal static async Task<TrackingWriteResult> WriteOutflowAsync(CompanyAuditedWork work, StockDocumentView doc, Guid postingId, Func<int, int> postingLineOf, Guid sourceWarehouseId, Guid? targetWarehouseId, DateOnly effective, DateTime now, CancellationToken ct)
    {
        var details = new List<Detail>();
        for (var i = 0; i < doc.Lines.Count; i++)
        {
            var rows = StockDocumentService.TrackingOf(doc.Lines[i]);
            if (rows is null) continue;
            for (var m = 0; m < rows.Count; m++) details.Add(new Detail(i, m, doc.Lines[i].LineNo, doc.Lines[i].ItemId, rows[m]));
        }
        if (details.Count == 0) return new TrackingWriteResult(0, 0, 0);
        int entries = 0;
        var operative = TrackingExpiry.OperativeDate(effective, now);                                             // CQ-3 (S3a): the LATER of the effective date and the posting date
        string Field(Detail d, string? sub = null) => $"lines[{d.LineIndex}].tracking[{d.RowIndex}]" + sub;

        // 1. lots: the quantity of each (item, lot) named by the document (several rows may name one lot) leaves the source balance by ONE guarded UPDATE that refuses an overdraft
        foreach (var g in details.Where(x => x.Row.Lot is not null).GroupBy(x => (x.ItemId, Lot: x.Row.Lot!)).OrderBy(x => x.Key.ItemId.ToString("N"), StringComparer.Ordinal).ThenBy(x => x.Key.Lot, StringComparer.Ordinal))
        {
            var first = g.OrderBy(x => x.LineIndex).ThenBy(x => x.RowIndex).First();
            Guid? lotId = null; DateOnly? lotExpiry = null;
            await using (var sel = new NpgsqlCommand($"SELECT l.{LOT.Id}, {ExpiryCorrections.LotEffective("l")} FROM {LOT.Table} l WHERE l.{LOT.ItemId} = @i AND l.{LOT.LotCode} = @c", work.Connection, work.Transaction))
            {
                sel.Parameters.AddWithValue("i", g.Key.ItemId); sel.Parameters.AddWithValue("c", g.Key.Lot);
                await using var lr = await sel.ExecuteReaderAsync(ct);
                if (await lr.ReadAsync(ct)) { lotId = lr.GetGuid(0); lotExpiry = lr.IsDBNull(1) ? null : lr.GetFieldValue<DateOnly>(1); }
            }
            if (lotId is null) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "lot_not_found", [new FieldError(Field(first, ".lotCode"), "lot_not_found")]);
            if (TrackingExpiry.IsExpired(lotExpiry, operative)) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "lot_expired", [new FieldError(Field(first, ".lotCode"), "lot_expired")]);
            var quantity = g.Sum(x => x.Row.Quantity);
            await using (var dec = new NpgsqlCommand(
                $"UPDATE {TB.Table} SET {TB.Quantity} = {TB.Quantity} - @q, {TB.UpdatedAtUtc} = @now WHERE {TB.ItemId} = @i AND {TB.WarehouseId} = @w AND {TB.LotId} = @l AND {TB.Quantity} >= @q", work.Connection, work.Transaction))
            {
                dec.Parameters.AddWithValue("q", quantity); dec.Parameters.AddWithValue("now", now); dec.Parameters.AddWithValue("i", g.Key.ItemId); dec.Parameters.AddWithValue("w", sourceWarehouseId); dec.Parameters.AddWithValue("l", lotId.Value);
                if (await dec.ExecuteNonQueryAsync(ct) != 1) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "lot_quantity_insufficient", [new FieldError(Field(first, ".baseQuantity"), "lot_quantity_insufficient")]);
            }
            if (targetWarehouseId is { } target)
            {
                await using var inc = new NpgsqlCommand(
                    $"INSERT INTO {TB.Table} ({TB.ItemId}, {TB.WarehouseId}, {TB.LotId}, {TB.Quantity}, {TB.UpdatedAtUtc}) VALUES (@i, @w, @l, @q, @now) " +
                    $"ON CONFLICT ({TB.ItemId}, {TB.WarehouseId}, {TB.LotId}) DO UPDATE SET {TB.Quantity} = {TB.Table}.{TB.Quantity} + EXCLUDED.{TB.Quantity}, {TB.UpdatedAtUtc} = EXCLUDED.{TB.UpdatedAtUtc}", work.Connection, work.Transaction);
                inc.Parameters.AddWithValue("i", g.Key.ItemId); inc.Parameters.AddWithValue("w", target); inc.Parameters.AddWithValue("l", lotId.Value); inc.Parameters.AddWithValue("q", quantity); inc.Parameters.AddWithValue("now", now);
                await inc.ExecuteNonQueryAsync(ct);
            }
            foreach (var d in g.OrderBy(x => x.LineIndex).ThenBy(x => x.RowIndex))
            {
                await InsertMovementEntryAsync(work, postingId, postingLineOf(d.LineNo), d, sourceWarehouseId, lotId, null, 2, effective, now, ct); entries++;
                if (targetWarehouseId is { } t) { await InsertMovementEntryAsync(work, postingId, postingLineOf(d.LineNo), d, t, lotId, null, 1, effective, now, ct); entries++; }
            }
        }
        // 2. serials: each must exist and be in stock in the source warehouse (the row is locked FOR UPDATE); an issue marks it out, a transfer takes it out and puts it in the target warehouse (one unit, one place)
        foreach (var d in details.Where(x => x.Row.Serial is not null).OrderBy(x => x.ItemId.ToString("N"), StringComparer.Ordinal).ThenBy(x => x.Row.Serial, StringComparer.Ordinal))
        {
            Guid serialId; short state; Guid? at; DateOnly? serialExpiry;
            await using (var sel = new NpgsqlCommand($"SELECT s.{SER.Id}, s.{SER.State}, s.{SER.WarehouseId}, {ExpiryCorrections.SerialEffective("s")} FROM {SER.Table} s WHERE s.{SER.ItemId} = @i AND s.{SER.SerialNo} = @s FOR UPDATE OF s", work.Connection, work.Transaction))
            {
                sel.Parameters.AddWithValue("i", d.ItemId); sel.Parameters.AddWithValue("s", d.Row.Serial!);
                await using var r = await sel.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct)) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "serial_not_found", [new FieldError(Field(d, ".serial"), "serial_not_found")]);
                serialId = r.GetGuid(0); state = r.GetInt16(1); at = r.IsDBNull(2) ? null : r.GetGuid(2); serialExpiry = r.IsDBNull(3) ? null : r.GetFieldValue<DateOnly>(3);
            }
            if (state != 1 || at != sourceWarehouseId) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "serial_not_in_warehouse", [new FieldError(Field(d, ".serial"), "serial_not_in_warehouse")]);
            if (TrackingExpiry.IsExpired(serialExpiry, operative)) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "serial_expired", [new FieldError(Field(d, ".serial"), "serial_expired")]);
            await InsertMovementEntryAsync(work, postingId, postingLineOf(d.LineNo), d, sourceWarehouseId, null, serialId, 2, effective, now, ct); entries++;
            if (targetWarehouseId is { } t) { await InsertMovementEntryAsync(work, postingId, postingLineOf(d.LineNo), d, t, null, serialId, 1, effective, now, ct); entries++; }
            await using var upd = new NpgsqlCommand($"UPDATE {SER.Table} SET {SER.State} = @st, {SER.WarehouseId} = @w WHERE {SER.Id} = @id", work.Connection, work.Transaction);
            upd.Parameters.AddWithValue("st", (short)(targetWarehouseId is null ? 2 : 1)); upd.Parameters.AddWithValue("w", (object?)targetWarehouseId ?? DBNull.Value); upd.Parameters.AddWithValue("id", serialId);
            await upd.ExecuteNonQueryAsync(ct);
        }
        // 3. T1 with a clean refusal in every warehouse the posting touched
        var items = details.Select(x => x.ItemId).ToList();
        await CheckPositionsAsync(work, items, sourceWarehouseId, ct);
        if (targetWarehouseId is { } tw) await CheckPositionsAsync(work, items, tw, ct);
        return new TrackingWriteResult(0, 0, entries);
    }

    private static async Task<(DateOnly? Registered, DateOnly? Effective)?> ExistingLotDatesAsync(CompanyAuditedWork work, Guid itemId, string lotCode, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT l.{LOT.ExpiresOn}, {ExpiryCorrections.LotEffective("l")} FROM {LOT.Table} l WHERE l.{LOT.ItemId} = @i AND l.{LOT.LotCode} = @c", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("i", itemId); q.Parameters.AddWithValue("c", lotCode);
        await using var r = await q.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return (r.IsDBNull(0) ? null : r.GetFieldValue<DateOnly>(0), r.IsDBNull(1) ? null : r.GetFieldValue<DateOnly>(1));
    }

    /// <summary>The items of the posting that have tracking entries on it (S2e): a currently tracked item of the posting without entries on it fails closed.</summary>
    internal static async Task<HashSet<Guid>> ItemsWithEntriesAsync(CompanyAuditedWork work, Guid postingId, CancellationToken ct)
    {
        var set = new HashSet<Guid>();
        await using var q = new NpgsqlCommand($"SELECT DISTINCT {TE.ItemId} FROM {TE.Table} WHERE {TE.PostingId} = @p", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("p", postingId);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) set.Add(r.GetGuid(0));
        return set;
    }

    private sealed record Original(long Id, int LineNo, Guid ItemId, Guid WarehouseId, Guid? LotId, Guid? SerialId, short Direction, decimal Quantity);

    /// <summary>
    /// Phase 3.8C S2e (design 5.2, CT7, CT31, T4, D-480): the tracking of the REVERSAL of a posting. Every entry of the posting is negated by an entry of the opposite direction in the SAME warehouse on the SAME posting line (append-only, nothing is
    /// edited; the reversal date is the effective date). Runs after the costing engine reversed the cost side (it holds the position locks and applied its own cost rule first). The lot balances move by ONE guarded UPDATE per (item, warehouse, lot) in
    /// key order: an inflow is taken out again only while the lot still holds the quantity (<c>tracking_lot_consumed</c>); an outflow is put back unconditionally. Serial rows are locked FOR UPDATE in (item, serial) order and a serial is negated only
    /// while it is still where the posting left it (in that warehouse after an inflow, out after an outflow; <c>tracking_serial_moved</c>); the serial row then follows its new latest entry (the guard function and the deferred triggers of 0056 and 0057 recheck this at commit). Tracking never changes cost (T5).
    /// </summary>
    internal static async Task<TrackingWriteResult> ReversePostingAsync(CompanyAuditedWork work, Guid postingId, DateOnly effective, DateTime now, CancellationToken ct)
    {
        var originals = new List<Original>();
        await using (var q = new NpgsqlCommand($"SELECT {TE.Id}, {TE.PostingLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.LotId}, {TE.SerialId}, {TE.Direction}, {TE.BaseQuantity} FROM {TE.Table} WHERE {TE.PostingId} = @p ORDER BY {TE.Id} DESC", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("p", postingId);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) originals.Add(new Original(r.GetInt64(0), r.GetInt32(1), r.GetGuid(2), r.GetGuid(3), r.IsDBNull(4) ? null : r.GetGuid(4), r.IsDBNull(5) ? null : r.GetGuid(5), r.GetInt16(6), r.GetDecimal(7)));
        }
        if (originals.Count == 0) return new TrackingWriteResult(0, 0, 0);
        var entries = 0;

        // 1. lots: the net change per (item, warehouse, lot) in key order; a net decrease is a guarded UPDATE
        foreach (var g in originals.Where(x => x.LotId is not null).GroupBy(x => (x.ItemId, x.WarehouseId, Lot: x.LotId!.Value))
                     .OrderBy(x => x.Key.ItemId.ToString("N"), StringComparer.Ordinal).ThenBy(x => x.Key.WarehouseId.ToString("N"), StringComparer.Ordinal).ThenBy(x => x.Key.Lot.ToString("N"), StringComparer.Ordinal))
        {
            var delta = g.Sum(x => x.Direction == 1 ? -x.Quantity : x.Quantity);
            if (delta < 0)
            {
                await using var dec = new NpgsqlCommand(
                    $"UPDATE {TB.Table} SET {TB.Quantity} = {TB.Quantity} + @d, {TB.UpdatedAtUtc} = @now WHERE {TB.ItemId} = @i AND {TB.WarehouseId} = @w AND {TB.LotId} = @l AND {TB.Quantity} + @d >= 0", work.Connection, work.Transaction);
                dec.Parameters.AddWithValue("d", delta); dec.Parameters.AddWithValue("now", now); dec.Parameters.AddWithValue("i", g.Key.ItemId); dec.Parameters.AddWithValue("w", g.Key.WarehouseId); dec.Parameters.AddWithValue("l", g.Key.Lot);
                if (await dec.ExecuteNonQueryAsync(ct) != 1) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "tracking_lot_consumed");
            }
            else if (delta > 0)
            {
                await using var inc = new NpgsqlCommand(
                    $"INSERT INTO {TB.Table} ({TB.ItemId}, {TB.WarehouseId}, {TB.LotId}, {TB.Quantity}, {TB.UpdatedAtUtc}) VALUES (@i, @w, @l, @d, @now) " +
                    $"ON CONFLICT ({TB.ItemId}, {TB.WarehouseId}, {TB.LotId}) DO UPDATE SET {TB.Quantity} = {TB.Table}.{TB.Quantity} + EXCLUDED.{TB.Quantity}, {TB.UpdatedAtUtc} = EXCLUDED.{TB.UpdatedAtUtc}", work.Connection, work.Transaction);
                inc.Parameters.AddWithValue("d", delta); inc.Parameters.AddWithValue("now", now); inc.Parameters.AddWithValue("i", g.Key.ItemId); inc.Parameters.AddWithValue("w", g.Key.WarehouseId); inc.Parameters.AddWithValue("l", g.Key.Lot);
                await inc.ExecuteNonQueryAsync(ct);
            }
            foreach (var o in g) { await InsertNegationAsync(work, postingId, o, effective, now, ct); entries++; }
        }
        // 2. serials: lock, check that the serial is still where the posting's newest entry left it, negate newest first, then set the row from the last negating entry
        foreach (var g in originals.Where(x => x.SerialId is not null).GroupBy(x => (x.ItemId, Serial: x.SerialId!.Value)).OrderBy(x => x.Key.ItemId.ToString("N"), StringComparer.Ordinal).ThenBy(x => x.Key.Serial.ToString("N"), StringComparer.Ordinal))
        {
            short state; Guid? at;
            await using (var lk = new NpgsqlCommand($"SELECT {SER.State}, {SER.WarehouseId} FROM {SER.Table} WHERE {SER.Id} = @s FOR UPDATE", work.Connection, work.Transaction))
            {
                lk.Parameters.AddWithValue("s", g.Key.Serial);
                await using var r = await lk.ExecuteReaderAsync(ct);
                await r.ReadAsync(ct);
                state = r.GetInt16(0); at = r.IsDBNull(1) ? null : r.GetGuid(1);
            }
            var ordered = g.OrderByDescending(x => x.Id).ToList();
            var newest = ordered[0];
            // the serial must be exactly where the posting left it (an inflow: in stock in that warehouse; an outflow: out); anything else moved it since
            if (newest.Direction == 1 ? state != 1 || at != newest.WarehouseId : state != 2) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "tracking_serial_moved");
            Original? last = null;
            foreach (var o in ordered) { await InsertNegationAsync(work, postingId, o, effective, now, ct); entries++; last = o; }
            var inStock = last!.Direction == 2;                                                                   // the last negating entry puts the unit back (an outflow was negated) or takes it out
            await using var upd = new NpgsqlCommand($"UPDATE {SER.Table} SET {SER.State} = @st, {SER.WarehouseId} = @w WHERE {SER.Id} = @id", work.Connection, work.Transaction);
            upd.Parameters.AddWithValue("st", (short)(inStock ? 1 : 2)); upd.Parameters.AddWithValue("w", inStock ? last.WarehouseId : DBNull.Value); upd.Parameters.AddWithValue("id", g.Key.Serial);
            await upd.ExecuteNonQueryAsync(ct);
        }
        // 3. T1 with a clean refusal in every item and warehouse the posting touched
        foreach (var wh in originals.Select(x => x.WarehouseId).Distinct().OrderBy(x => x.ToString("N"), StringComparer.Ordinal))
            await CheckPositionsAsync(work, originals.Where(x => x.WarehouseId == wh).Select(x => x.ItemId), wh, ct);
        return new TrackingWriteResult(0, 0, entries);
    }

    private static async Task InsertNegationAsync(CompanyAuditedWork work, Guid postingId, Original o, DateOnly effective, DateTime now, CancellationToken ct)
    {
        await using var e = new NpgsqlCommand(
            $"INSERT INTO {TE.Table} ({TE.PostingId}, {TE.PostingLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.LotId}, {TE.SerialId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) VALUES (@p, @n, @i, @w, @l, @s, @dir, @q, @d, @now)", work.Connection, work.Transaction);
        e.Parameters.AddWithValue("p", postingId); e.Parameters.AddWithValue("n", o.LineNo); e.Parameters.AddWithValue("i", o.ItemId); e.Parameters.AddWithValue("w", o.WarehouseId);
        e.Parameters.AddWithValue("l", (object?)o.LotId ?? DBNull.Value); e.Parameters.AddWithValue("s", (object?)o.SerialId ?? DBNull.Value); e.Parameters.AddWithValue("dir", (short)(o.Direction == 1 ? 2 : 1));
        e.Parameters.AddWithValue("q", o.Quantity); e.Parameters.AddWithValue("d", effective); e.Parameters.AddWithValue("now", now);
        await e.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertMovementEntryAsync(CompanyAuditedWork work, Guid postingId, int postingLineNo, Detail d, Guid warehouseId, Guid? lotId, Guid? serialId, short direction, DateOnly effective, DateTime now, CancellationToken ct)
    {
        await using var e = new NpgsqlCommand(
            $"INSERT INTO {TE.Table} ({TE.PostingId}, {TE.PostingLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.LotId}, {TE.SerialId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) VALUES (@p, @n, @i, @w, @l, @s, @dir, @q, @d, @now)", work.Connection, work.Transaction);
        e.Parameters.AddWithValue("p", postingId); e.Parameters.AddWithValue("n", postingLineNo); e.Parameters.AddWithValue("i", d.ItemId); e.Parameters.AddWithValue("w", warehouseId);
        e.Parameters.AddWithValue("l", (object?)lotId ?? DBNull.Value); e.Parameters.AddWithValue("s", (object?)serialId ?? DBNull.Value); e.Parameters.AddWithValue("dir", direction);
        e.Parameters.AddWithValue("q", d.Row.Quantity); e.Parameters.AddWithValue("d", effective); e.Parameters.AddWithValue("now", now);
        await e.ExecuteNonQueryAsync(ct);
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
