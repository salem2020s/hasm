using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using D = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using L = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocumentLine;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using RA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingReassignment;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPostingReversal;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using PAR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntryParent;
using TL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingLine;
using W = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;

namespace Hasm.Infrastructure.Inventory;

/// <summary>
/// One movement of a lot or serial (Phase 3.8C S5, T8, CT19). <see cref="SourceKind"/> is <c>stock_document</c> (a posted receipt, issue or transfer; <see cref="DocType"/> 1 to 3) or <c>reassignment</c>.
/// <see cref="Direction"/> is <c>in</c> or <c>out</c> of <see cref="WarehouseCode"/>. A reversal of a posting appears as its own opposite movement with <see cref="IsReversal"/> true; <see cref="SourceReversed"/> is true for every
/// movement of a posting that has been reversed (original and reversal alike). Read-only: the trace never changes anything.
/// </summary>
public sealed record TrackingMovementRow(long EntryId, string SourceKind, Guid SourceId, string? SourceNumber, int? DocType, int? LineNo, Guid WarehouseId, string WarehouseCode, string Direction,
    decimal Quantity, DateOnly EffectiveDate, DateTimeOffset RecordedAtUtc, bool IsReversal, bool SourceReversed);

/// <summary>The lot (or the serial) a trace answers for, with its current register state.</summary>
public sealed record TrackingTraceSubject(string Kind, Guid Id, Guid ItemId, string ItemCode, string? LotCode, string? Serial, DateOnly? ManufacturedOn, DateOnly? ExpiresOn, DateOnly? RegisteredExpiresOn, bool ExpiryCorrected,
    bool? InStock, Guid? WarehouseId, string? WarehouseCode);

public sealed record TrackingTracePage(TrackingTraceSubject Subject, IReadOnlyList<TrackingMovementRow> Items, long Total);

/// <summary>One tracking detail row of a document line, resolved to the register (<see cref="Registered"/> is false while the document has not posted the lot or serial).</summary>
public sealed record TrackingLineTraceRow(string? LotCode, string? Serial, decimal Quantity, DateOnly? ExpiresOn, DateOnly? ManufacturedOn, bool Registered);

public sealed record TrackingLineTrace(Guid DocumentId, string? Number, int DocType, int Status, int LineNo, Guid ItemId, string ItemCode, decimal BaseQuantity, bool Posted, bool Reversed, IReadOnlyList<TrackingLineTraceRow> Items, long Total);

/// <summary>Reads for the trace views (Phase 3.8C S5, T8, CT19): from a lot or serial to every movement and its source document, and from a document line to its lots and serials. Read-only, company-scoped by the connection.</summary>
public sealed class TrackingTraceService(CompanyDatabaseResolver resolver)
{
    public const int MaxTake = 200;

    private static List<FieldError> PageErrors(int skip, int take)
    {
        var e = new List<FieldError>();
        if (skip < 0) e.Add(new("skip", "out_of_range"));
        if (take < 1 || take > MaxTake) e.Add(new("take", "out_of_range"));
        return e;
    }

    // a movement is a reversal when its posting was reversed and an EARLIER entry of the same posting line, warehouse and lot or serial has the opposite direction (the reversal negates in the SAME warehouse, S2e)
    private static readonly string MovementSql =
        $"SELECT e.{TE.Id}, e.{TE.PostingId}, p.{SP.DocumentId}, d.{D.Number}, d.{D.DocType}, e.{PAR.ReassignmentId}, r.{RA.Number}, e.{TE.PostingLineNo}, e.{PAR.ReassignmentLineNo}, e.{TE.WarehouseId}, w.{W.Code}, e.{TE.Direction}, e.{TE.BaseQuantity}, " +
        $"e.{TE.EffectiveDate}, e.{TE.CreatedAtUtc}, (rv.{RV.Id} IS NOT NULL) reversed, " +
        $"(rv.{RV.Id} IS NOT NULL AND EXISTS (SELECT 1 FROM {TE.Table} x WHERE x.{TE.PostingId} = e.{TE.PostingId} AND x.{TE.PostingLineNo} = e.{TE.PostingLineNo} AND x.{TE.WarehouseId} = e.{TE.WarehouseId} " +
        $"AND x.{TE.LotId} IS NOT DISTINCT FROM e.{TE.LotId} AND x.{TE.SerialId} IS NOT DISTINCT FROM e.{TE.SerialId} AND x.{TE.Direction} <> e.{TE.Direction} AND x.{TE.Id} < e.{TE.Id})) is_reversal " +
        $"FROM {TE.Table} e JOIN {W.Table} w ON w.{W.Id} = e.{TE.WarehouseId} LEFT JOIN {SP.Table} p ON p.{SP.Id} = e.{TE.PostingId} LEFT JOIN {D.Table} d ON d.{D.Id} = p.{SP.DocumentId} " +
        $"LEFT JOIN {RA.Table} r ON r.{RA.Id} = e.{PAR.ReassignmentId} LEFT JOIN {RV.Table} rv ON rv.{RV.PostingId} = e.{TE.PostingId} ";

    private static TrackingMovementRow Movement(NpgsqlDataReader r)
    {
        var fromDoc = !r.IsDBNull(2);
        return new TrackingMovementRow(r.GetInt64(0), fromDoc ? "stock_document" : "reassignment", fromDoc ? r.GetGuid(2) : r.GetGuid(5), fromDoc ? (r.IsDBNull(3) ? null : r.GetString(3)) : (r.IsDBNull(6) ? null : r.GetString(6)),
            fromDoc ? r.GetInt16(4) : null, fromDoc ? (r.IsDBNull(7) ? null : r.GetInt32(7)) : (r.IsDBNull(8) ? null : r.GetInt32(8)), r.GetGuid(9), r.GetString(10), r.GetInt16(11) == 1 ? "in" : "out", r.GetDecimal(12),
            r.GetFieldValue<DateOnly>(13), new DateTimeOffset(DateTime.SpecifyKind(r.GetDateTime(14), DateTimeKind.Utc)), r.GetBoolean(16), r.GetBoolean(15));
    }

    private static async Task<(long total, List<TrackingMovementRow> rows)> MovementsAsync(NpgsqlConnection conn, string column, Guid id, int skip, int take, CancellationToken ct)
    {
        long total;
        await using (var c = new NpgsqlCommand($"SELECT count(*) FROM {TE.Table} WHERE {column} = @id", conn)) { c.Parameters.AddWithValue("id", id); total = (long)(await c.ExecuteScalarAsync(ct))!; }
        var rows = new List<TrackingMovementRow>();
        await using var q = new NpgsqlCommand(MovementSql + $"WHERE e.{column} = @id ORDER BY e.{TE.Id} OFFSET @skip LIMIT @take", conn);
        q.Parameters.AddWithValue("id", id); q.Parameters.AddWithValue("skip", skip); q.Parameters.AddWithValue("take", take);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) rows.Add(Movement(r));
        return (total, rows);
    }

    /// <summary>Every movement of the lot (item and lot code) in the order it was recorded; 404 <c>lot_not_found</c> when the company has no such lot.</summary>
    public async Task<ConfigResult<TrackingTracePage>> TraceLotAsync(Guid companyId, Guid? itemId, string? lotCode, int skip = 0, int take = 50, CancellationToken ct = default)
    {
        var errors = PageErrors(skip, take);
        if (itemId is null || itemId == Guid.Empty) errors.Add(new("itemId", "required"));
        if (string.IsNullOrWhiteSpace(lotCode)) errors.Add(new("lotCode", "required"));
        if (errors.Count > 0) return ConfigResult<TrackingTracePage>.Invalid(errors);
        await using var conn = await resolver.OpenAsync(companyId, ct);
        TrackingTraceSubject? subject = null;
        await using (var q = new NpgsqlCommand(
            $"SELECT l.{LOT.Id}, i.{I.Code}, l.{LOT.LotCode}, l.{LOT.ManufacturedOn}, l.{LOT.ExpiresOn}, {ExpiryCorrections.LotEffective("l")} FROM {LOT.Table} l JOIN {I.Table} i ON i.{I.Id} = l.{LOT.ItemId} WHERE l.{LOT.ItemId} = @i AND l.{LOT.LotCode} = @c", conn))
        {
            q.Parameters.AddWithValue("i", itemId!.Value); q.Parameters.AddWithValue("c", lotCode!.Trim());
            await using var r = await q.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                var reg = r.IsDBNull(4) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(4);
                var eff = r.IsDBNull(5) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(5);
                subject = new TrackingTraceSubject("lot", r.GetGuid(0), itemId.Value, r.GetString(1), r.GetString(2), null, r.IsDBNull(3) ? null : r.GetFieldValue<DateOnly>(3), eff, reg, reg != eff, null, null, null);
            }
        }
        if (subject is null) return ConfigResult<TrackingTracePage>.Fail(ConfigStatus.NotFound, "lot_not_found");
        var (total, rows) = await MovementsAsync(conn, TE.LotId, subject.Id, skip, take, ct);
        return ConfigResult<TrackingTracePage>.Ok(new TrackingTracePage(subject, rows, total));
    }

    /// <summary>Every movement of the serial (item and serial number) in the order it was recorded; 404 <c>serial_not_found</c> when the company has no such serial.</summary>
    public async Task<ConfigResult<TrackingTracePage>> TraceSerialAsync(Guid companyId, Guid? itemId, string? serial, int skip = 0, int take = 50, CancellationToken ct = default)
    {
        var errors = PageErrors(skip, take);
        if (itemId is null || itemId == Guid.Empty) errors.Add(new("itemId", "required"));
        if (string.IsNullOrWhiteSpace(serial)) errors.Add(new("serial", "required"));
        if (errors.Count > 0) return ConfigResult<TrackingTracePage>.Invalid(errors);
        await using var conn = await resolver.OpenAsync(companyId, ct);
        TrackingTraceSubject? subject = null;
        await using (var q = new NpgsqlCommand(
            $"SELECT s.{SER.Id}, i.{I.Code}, l.{LOT.LotCode}, l.{LOT.ManufacturedOn}, s.{SER.ExpiresOn}, {ExpiryCorrections.SerialEffective("s")}, s.{SER.State}, s.{SER.WarehouseId}, w.{W.Code} " +
            $"FROM {SER.Table} s JOIN {I.Table} i ON i.{I.Id} = s.{SER.ItemId} LEFT JOIN {LOT.Table} l ON l.{LOT.Id} = s.{SER.LotId} LEFT JOIN {W.Table} w ON w.{W.Id} = s.{SER.WarehouseId} WHERE s.{SER.ItemId} = @i AND s.{SER.SerialNo} = @c", conn))
        {
            q.Parameters.AddWithValue("i", itemId!.Value); q.Parameters.AddWithValue("c", serial!.Trim());
            await using var r = await q.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                var reg = r.IsDBNull(4) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(4);
                var eff = r.IsDBNull(5) ? (DateOnly?)null : r.GetFieldValue<DateOnly>(5);
                var inStock = r.GetInt16(6) == 1;
                subject = new TrackingTraceSubject("serial", r.GetGuid(0), itemId.Value, r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), serial.Trim(), r.IsDBNull(3) ? null : r.GetFieldValue<DateOnly>(3), eff, reg, reg != eff,
                    inStock, inStock && !r.IsDBNull(7) ? r.GetGuid(7) : null, inStock && !r.IsDBNull(8) ? r.GetString(8) : null);
            }
        }
        if (subject is null) return ConfigResult<TrackingTracePage>.Fail(ConfigStatus.NotFound, "serial_not_found");
        var (total, rows) = await MovementsAsync(conn, TE.SerialId, subject.Id, skip, take, ct);
        return ConfigResult<TrackingTracePage>.Ok(new TrackingTracePage(subject, rows, total));
    }

    /// <summary>The lots and serials named by one document line (the CURRENT revision of its tracking details); 404 <c>line_not_found</c> when the document or line does not exist.</summary>
    public async Task<ConfigResult<TrackingLineTrace>> TraceLineAsync(Guid companyId, Guid? documentId, int? lineNo, int skip = 0, int take = 50, CancellationToken ct = default)
    {
        var errors = PageErrors(skip, take);
        if (documentId is null || documentId == Guid.Empty) errors.Add(new("documentId", "required"));
        if (lineNo is null || lineNo < 1) errors.Add(new("lineNo", lineNo is null ? "required" : "out_of_range"));
        if (errors.Count > 0) return ConfigResult<TrackingLineTrace>.Invalid(errors);
        await using var conn = await resolver.OpenAsync(companyId, ct);
        Guid itemId = default; string itemCode = ""; string? number = null; int docType = 0, status = 0; decimal baseQty = 0; bool posted, reversed;
        await using (var q = new NpgsqlCommand(
            $"SELECT d.{D.Number}, d.{D.DocType}, d.{D.Status}, l.{L.ItemId}, i.{I.Code}, l.{L.BaseQuantity}, (SELECT count(*) FROM {SP.Table} p WHERE p.{SP.DocumentId} = d.{D.Id}), " +
            $"(SELECT count(*) FROM {RV.Table} rv JOIN {SP.Table} p ON p.{SP.Id} = rv.{RV.PostingId} WHERE p.{SP.DocumentId} = d.{D.Id}) " +
            $"FROM {D.Table} d JOIN {L.Table} l ON l.{L.DocumentId} = d.{D.Id} AND l.{L.LineNo} = @n JOIN {I.Table} i ON i.{I.Id} = l.{L.ItemId} WHERE d.{D.Id} = @d", conn))
        {
            q.Parameters.AddWithValue("d", documentId!.Value); q.Parameters.AddWithValue("n", lineNo!.Value);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return ConfigResult<TrackingLineTrace>.Fail(ConfigStatus.NotFound, "line_not_found");
            number = r.IsDBNull(0) ? null : r.GetString(0); docType = r.GetInt16(1); status = r.GetInt16(2); itemId = r.GetGuid(3); itemCode = r.GetString(4); baseQty = r.GetDecimal(5);
            posted = r.GetInt64(6) > 0; reversed = r.GetInt64(7) > 0;
        }
        const string Latest = "(SELECT max(m.{0}) FROM {1} m WHERE m.{2} = @d)";
        // the same validity rule as the document read (StockDocumentService, PR 604 M1): a row counts only for a line that still carries its item and while that item is tracked
        var from = $"{TL.Table} t JOIN {L.Table} dl ON dl.{L.DocumentId} = t.{TL.DocumentId} AND dl.{L.LineNo} = t.{TL.LineNo} AND dl.{L.ItemId} = t.{TL.ItemId} JOIN {I.Table} ti ON ti.{I.Id} = t.{TL.ItemId} AND (ti.{I.IsLot} OR ti.{I.IsSerial} OR ti.{I.HasExpiry})";
        var where = $"WHERE t.{TL.DocumentId} = @d AND t.{TL.LineNo} = @n AND t.{TL.DocumentRevision} = " + string.Format(Latest, TL.DocumentRevision, TL.Table, TL.DocumentId);
        long total;
        await using (var c = new NpgsqlCommand($"SELECT count(*) FROM {from} {where}", conn)) { c.Parameters.AddWithValue("d", documentId.Value); c.Parameters.AddWithValue("n", lineNo.Value); total = (long)(await c.ExecuteScalarAsync(ct))!; }
        var items = new List<TrackingLineTraceRow>();
        await using (var q = new NpgsqlCommand(
            $"SELECT t.{TL.LotCode}, t.{TL.SerialNo}, t.{TL.BaseQuantity}, t.{TL.ExpiresOn}, t.{TL.ManufacturedOn}, " +
            $"(CASE WHEN t.{TL.SerialNo} IS NOT NULL THEN EXISTS (SELECT 1 FROM {SER.Table} s WHERE s.{SER.ItemId} = t.{TL.ItemId} AND s.{SER.SerialNo} = t.{TL.SerialNo}) " +
            $"ELSE EXISTS (SELECT 1 FROM {LOT.Table} l WHERE l.{LOT.ItemId} = t.{TL.ItemId} AND l.{LOT.LotCode} = t.{TL.LotCode}) END) registered " +
            $"FROM {from} {where} ORDER BY t.{TL.SerialNo} NULLS FIRST, t.{TL.LotCode} OFFSET @skip LIMIT @take", conn))
        {
            q.Parameters.AddWithValue("d", documentId.Value); q.Parameters.AddWithValue("n", lineNo.Value); q.Parameters.AddWithValue("skip", skip); q.Parameters.AddWithValue("take", take);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                items.Add(new TrackingLineTraceRow(r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.GetDecimal(2), r.IsDBNull(3) ? null : r.GetFieldValue<DateOnly>(3), r.IsDBNull(4) ? null : r.GetFieldValue<DateOnly>(4), r.GetBoolean(5)));
        }
        return ConfigResult<TrackingLineTrace>.Ok(new TrackingLineTrace(documentId.Value, number, docType, status, lineNo.Value, itemId, itemCode, baseQty, posted, reversed, items, total));
    }
}

/// <summary>Authorization in front of the trace reads: the company-wide <c>company.stocktracking.view</c> (privileged, in no preset role).</summary>
public sealed class TrackingTraceManagementService(AccessService access, TrackingTraceService trace)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private Task<bool> Allowed(Guid user, Guid company, CancellationToken ct) => access.IsAllowedAsync(user, company, PermissionCatalog.Codes.StockTrackingView, ScopeTarget.Company, ct);

    public async Task<ConfigResult<TrackingTracePage>> TraceLotAsync(Guid user, Guid company, Guid? itemId, string? lotCode, int skip, int take, CancellationToken ct = default) =>
        await Allowed(user, company, ct) ? await trace.TraceLotAsync(company, itemId, lotCode, skip, take, ct) : Denied<TrackingTracePage>();

    public async Task<ConfigResult<TrackingTracePage>> TraceSerialAsync(Guid user, Guid company, Guid? itemId, string? serial, int skip, int take, CancellationToken ct = default) =>
        await Allowed(user, company, ct) ? await trace.TraceSerialAsync(company, itemId, serial, skip, take, ct) : Denied<TrackingTracePage>();

    public async Task<ConfigResult<TrackingLineTrace>> TraceLineAsync(Guid user, Guid company, Guid? documentId, int? lineNo, int skip, int take, CancellationToken ct = default) =>
        await Allowed(user, company, ct) ? await trace.TraceLineAsync(company, documentId, lineNo, skip, take, ct) : Denied<TrackingLineTrace>();
}
