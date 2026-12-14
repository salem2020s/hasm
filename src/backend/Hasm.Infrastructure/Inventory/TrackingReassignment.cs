using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Microsoft.Extensions.Logging;
using Npgsql;
using B = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using FY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalYear;
using H = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingReassignment;
using HL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingReassignmentLine;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using PAR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntryParent;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using U = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Unit;
using W = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;

namespace Hasm.Infrastructure.Inventory;

/// <summary>Business audit events of the tracking reassignment document (Phase 3.8C S4b, D-485). 1194 to 1199 (1190 and 1191 are the activation gate, 1192 the expiry correction, 1193 the tracking settings).</summary>
public static class TrackingReassignmentAuditEvents
{
    public const short Created = 1194;
    public const short Updated = 1195;
    public const short Submitted = 1196;
    /// <summary>Approved AND posted by the independent approver (one act): the quantities moved between the lots.</summary>
    public const short Posted = 1197;
    public const short Rejected = 1198;
    public const short Cancelled = 1199;
}

/// <summary>Life cycle of a tracking reassignment (the numbers are persisted and pinned by the database check).</summary>
public enum TrackingReassignmentStatus : short { Draft = 1, Submitted = 2, Posted = 3, Rejected = 4, Cancelled = 5 }

/// <summary>One line the caller supplies: the item, the lot the quantity leaves (by lot code), the lot it goes into and the base quantity.</summary>
public sealed record TrackingReassignmentLineInput(Guid? ItemId, string? FromLot, string? ToLot, decimal? Quantity);

/// <summary>The document the caller supplies: the warehouse, the date, an optional reference, the MANDATORY reason, and the lines.</summary>
public sealed record TrackingReassignmentInput(Guid? WarehouseId, DateOnly? DocumentDate, string? Reference, string? Reason, IReadOnlyList<TrackingReassignmentLineInput>? Lines);

public sealed record TrackingReassignmentLineView(int LineNo, Guid ItemId, string ItemCode, string FromLot, string ToLot, decimal Quantity);

public sealed record TrackingReassignmentView(Guid Id, int Status, string? Number, Guid WarehouseId, DateOnly DocumentDate, string? Reference, string Reason, long Revision, Guid CreatedBy, Guid LastEditedBy, Guid? SubmittedBy, Guid? DecidedBy,
    DateTime? DecidedAtUtc, string? DecisionNote, string? CancelReason, IReadOnlyList<TrackingReassignmentLineView> Lines);

/// <summary>
/// The tracking reassignment document (Phase 3.8C slice S4b, CQ-14 (a); owner decision D-485 = OQ-7 option (a)): a QUANTITY-ONLY document that moves quantity between two lots of one item in one warehouse. It posts NO cost entry, NO journal and changes NO cost position (D-256: no invented cost
/// entries for relabeling); every line is one OUT entry of the source lot and one IN entry of the target lot, both in the ONE tracking entry table (second parent: the reassignment line; migration 0061), so the balances, the serial states and the T1 reconciliation of migrations 0056 and 0057 keep reading
/// a single ledger and the tracked quantity per item and warehouse is unchanged. LOTS ONLY: a serial number is not moved by this document (the line guard refuses an item with the serial flag; <c>reassignment_item_serial_not_supported</c>); the target lot must already exist (registered by a receipt; a reassignment never invents a lot or an expiry date).
/// Approval and posting are ONE act: the approver must differ from creator, last editor and submitter (service <c>self_approval_not_allowed</c>; the database repeats the rule as a row check), the date must lie in an OPEN fiscal period (Soft Closed, Final Closed and no period are refused, also by the database), the document is numbered
/// (<c>tracking_reassignment</c>, prefix TR) in the same transaction, and a reassignment OUT of a lot that is EXPIRED by its EFFECTIVE expiry (S3b) is refused (<c>lot_expired</c>; finding N1 of PR 197: it must never be a way around the dispatch refusal; no override). INERT unless the per-company tracking gate is ON
/// (default OFF, switched only by the S2f activation, which stays refused until the OQ-3 decision is implemented): then create, edit, submit and approve refuse with <c>reassignment_tracking_not_active</c> (cancel and reject deliberately do not check the gate: they move nothing and let a pending document be cleaned up after the gate was switched off). The HTTP routes are in Hasm.Api <c>TrackingReassignmentEndpoints</c> (contract docs/api-contracts/tracking-reassignment.md); the screen is not built yet.
/// Other refusals (stable codes): <c>reassignment_not_found</c>, <c>revision_conflict</c>, <c>invalid_status</c>, <c>precondition_required</c>, <c>self_approval_not_allowed</c>, <c>warehouse_not_found</c>, <c>warehouse_inactive</c>, <c>branch_inactive</c>, <c>item_not_found</c>, <c>reassignment_item_not_lot_tracked</c>,
/// <c>reassignment_item_serial_not_supported</c>, <c>lot_not_found</c>, <c>reassignment_same_lot</c>, <c>lot_quantity_insufficient</c>, <c>lot_expired</c> and the fiscal period reasons; body validation: <c>required</c>, <c>too_long</c>, <c>invalid_characters</c>, <c>invalid_quantity</c>, <c>too_many_lines</c>.
/// </summary>
public sealed class TrackingReassignmentService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock, ILogger? logger = null)
{
    private const int MaxLines = 100;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private static StockDocumentService.Abort Abort(ConfigStatus s, string code, IReadOnlyList<FieldError>? f = null) => new(s, code, f);

    private sealed record Head(Guid Id, int Status, string? Number, Guid WarehouseId, DateOnly Date, string? Reference, string Reason, long Revision, Guid CreatedBy, DateTime CreatedAtUtc, Guid LastEditedBy, Guid? SubmittedBy, DateTime? SubmittedAtUtc,
        Guid? DecidedBy, DateTime? DecidedAtUtc, string? DecisionNote, string? CancelReason);

    private sealed record Line(int LineNo, Guid ItemId, string ItemCode, Guid FromLotId, string FromLot, Guid ToLotId, string ToLot, decimal Quantity);

    private async Task<ConfigResult<T>> Run<T>(Guid companyId, Func<CompanyAuditedWork, Task<T>> body, CancellationToken ct)
    {
        try
        {
            return ConfigResult<T>.Ok(await transactions.ExecuteAsync(companyId, async work =>
            {
                await StockDocumentService.LockBranchChangesAsync(work, ct);
                return await body(work);
            }, ct));
        }
        catch (StockDocumentService.Abort a) { return a.To<T>(); }
        catch (PostgresException p) when (p.MessageText is "lot_expired") { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "lot_expired"); }
    }

    // ---------------------------------------------------------------------------------------------------------------- reads

    private static string HeadSql(string suffix) =>
        $"SELECT h.{H.Id}, h.{H.Status}, h.{H.Number}, h.{H.WarehouseId}, h.{H.DocumentDate}, h.{H.Reference}, h.{H.Reason}, h.{H.Revision}, h.{H.CreatedBy}, h.{H.CreatedAtUtc}, h.{H.LastEditedBy}, h.{H.SubmittedBy}, h.{H.SubmittedAtUtc}, " +
        $"h.{H.DecidedBy}, h.{H.DecidedAtUtc}, h.{H.DecisionNote}, h.{H.CancelReason} FROM {H.Table} h WHERE h.{H.Id} = @id{suffix}";

    private static async Task<Head?> LoadHeadAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, bool forUpdate, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(HeadSql(forUpdate ? " FOR UPDATE" : ""), conn, tx);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        Guid? G(int i) => r.IsDBNull(i) ? null : r.GetGuid(i);
        DateTime? D(int i) => r.IsDBNull(i) ? null : r.GetDateTime(i);
        return new Head(r.GetGuid(0), r.GetInt16(1), S(2), r.GetGuid(3), r.GetFieldValue<DateOnly>(4), S(5), r.GetString(6), r.GetInt64(7), r.GetGuid(8), r.GetDateTime(9), r.GetGuid(10), G(11), D(12), G(13), D(14), S(15), S(16));
    }

    private static async Task<List<Line>> LoadLinesAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(
            $"SELECT l.{HL.LineNo}, l.{HL.ItemId}, i.{I.Code}, l.{HL.FromLotId}, f.{LOT.LotCode}, l.{HL.ToLotId}, t.{LOT.LotCode}, l.{HL.BaseQuantity} FROM {HL.Table} l JOIN {I.Table} i ON i.{I.Id} = l.{HL.ItemId} " +
            $"JOIN {LOT.Table} f ON f.{LOT.Id} = l.{HL.FromLotId} JOIN {LOT.Table} t ON t.{LOT.Id} = l.{HL.ToLotId} WHERE l.{HL.ReassignmentId} = @id ORDER BY l.{HL.LineNo}", conn, tx);
        q.Parameters.AddWithValue("id", id);
        var list = new List<Line>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new Line(r.GetInt32(0), r.GetGuid(1), r.GetString(2), r.GetGuid(3), r.GetString(4), r.GetGuid(5), r.GetString(6), r.GetDecimal(7)));
        return list;
    }

    private static TrackingReassignmentView ViewOf(Head h, IReadOnlyList<Line> lines) =>
        new(h.Id, h.Status, h.Number, h.WarehouseId, h.Date, h.Reference, h.Reason, h.Revision, h.CreatedBy, h.LastEditedBy, h.SubmittedBy, h.DecidedBy, h.DecidedAtUtc, h.DecisionNote, h.CancelReason,
            [.. lines.Select(l => new TrackingReassignmentLineView(l.LineNo, l.ItemId, l.ItemCode, l.FromLot, l.ToLot, l.Quantity))]);

    private static async Task<TrackingReassignmentView> ReloadAsync(CompanyAuditedWork work, Guid id, CancellationToken ct) =>
        ViewOf((await LoadHeadAsync(work.Connection, work.Transaction, id, false, ct))!, await LoadLinesAsync(work.Connection, work.Transaction, id, ct));

    public async Task<TrackingReassignmentView?> GetAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var h = await LoadHeadAsync(conn, null, id, false, ct);
        return h is null ? null : ViewOf(h, await LoadLinesAsync(conn, null, id, ct));
    }

    /// <summary>The documents of the company, newest first (optionally one status); at most <paramref name="take"/> (1 to 200).</summary>
    public async Task<IReadOnlyList<TrackingReassignmentView>> ListAsync(Guid companyId, int? status = null, int skip = 0, int take = 50, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var ids = new List<Guid>();
        await using (var q = new NpgsqlCommand($"SELECT h.{H.Id} FROM {H.Table} h WHERE (@s::int IS NULL OR h.{H.Status} = @s) ORDER BY h.{H.CreatedAtUtc} DESC, h.{H.Id} OFFSET @o LIMIT @l", conn))
        {
            q.Parameters.Add(new NpgsqlParameter("s", NpgsqlTypes.NpgsqlDbType.Integer) { Value = (object?)status ?? DBNull.Value });
            q.Parameters.AddWithValue("o", Math.Max(0, skip)); q.Parameters.AddWithValue("l", Math.Clamp(take, 1, 200));
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) ids.Add(r.GetGuid(0));
        }
        var list = new List<TrackingReassignmentView>();
        foreach (var id in ids) if (await GetAsync(companyId, id, ct) is { } v) list.Add(v);
        return list;
    }

    // ---------------------------------------------------------------------------------------------------------------- validation

    private static string? NormalizeText(string? v, int max, string field, List<FieldError> errors, bool required)
    {
        var t = v?.Trim();
        if (string.IsNullOrEmpty(t)) { if (required) errors.Add(new(field, "required")); return null; }
        if (t.Length > max) { errors.Add(new(field, "too_long")); return null; }
        if (t.Any(char.IsControl)) { errors.Add(new(field, "invalid_characters")); return null; }
        return t;
    }

    private sealed record ResolvedLine(Guid ItemId, string ItemCode, Guid FromLotId, Guid ToLotId, decimal Quantity);

    private async Task<(Guid WarehouseId, DateOnly Date, string? Reference, string Reason, List<ResolvedLine> Lines)> ValidateAsync(CompanyAuditedWork work, TrackingReassignmentInput? input, CancellationToken ct)
    {
        var errors = new List<FieldError>();
        if (input?.WarehouseId is null) errors.Add(new("warehouseId", "required"));
        if (input?.DocumentDate is null) errors.Add(new("documentDate", "required"));
        var reference = NormalizeText(input?.Reference, 100, "reference", errors, false);
        var reason = NormalizeText(input?.Reason, 500, "reason", errors, true);
        var lines = input?.Lines ?? [];
        if (lines.Count == 0) errors.Add(new("lines", "required"));
        else if (lines.Count > MaxLines) errors.Add(new("lines", "too_many_lines"));
        var norm = new List<(Guid Item, string From, string To, decimal Qty)>();
        for (var i = 0; i < lines.Count && lines.Count <= MaxLines; i++)
        {
            var l = lines[i];
            if (l.ItemId is null) errors.Add(new($"lines[{i}].itemId", "required"));
            var from = string.IsNullOrWhiteSpace(l.FromLot) ? null : l.FromLot.Trim().ToUpperInvariant();
            var to = string.IsNullOrWhiteSpace(l.ToLot) ? null : l.ToLot.Trim().ToUpperInvariant();
            if (from is null) errors.Add(new($"lines[{i}].fromLot", "required"));
            if (to is null) errors.Add(new($"lines[{i}].toLot", "required"));
            if (l.Quantity is not { } q || q <= 0 || decimal.Round(q, 10) != q) errors.Add(new($"lines[{i}].quantity", "invalid_quantity"));
            if (l.ItemId is { } it && from is not null && to is not null && l.Quantity is { } qq) norm.Add((it, from, to, qq));
        }
        if (errors.Count > 0) throw Abort(ConfigStatus.Invalid, "validation_failed", errors);

        var warehouseId = input!.WarehouseId!.Value;
        await using (var wq = new NpgsqlCommand($"SELECT w.{W.IsActive}, b.{B.IsActive} FROM {W.Table} w JOIN {B.Table} b ON b.{B.Id} = w.{W.BranchId} WHERE w.{W.Id} = @w FOR SHARE OF w", work.Connection, work.Transaction))
        {
            wq.Parameters.AddWithValue("w", warehouseId);
            await using var r = await wq.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) throw StockDocumentService.Invalid("warehouseId", "warehouse_not_found");
            if (!r.GetBoolean(0)) throw Abort(ConfigStatus.Conflict, "warehouse_inactive");
            if (!r.GetBoolean(1)) throw Abort(ConfigStatus.Conflict, "branch_inactive");
        }
        var resolved = new List<ResolvedLine>();
        var items = new Dictionary<Guid, (string Code, int Decimals)>();
        for (var i = 0; i < norm.Count; i++)
        {
            var (item, from, to, qty) = norm[i];
            if (!items.TryGetValue(item, out var info))
            {
                await using var iq = new NpgsqlCommand($"SELECT i.{I.Code}, i.{I.IsLot}, i.{I.HasExpiry}, i.{I.IsSerial}, u.{U.Decimals} FROM {I.Table} i JOIN {U.Table} u ON u.{U.Id} = i.{I.BaseUnitId} WHERE i.{I.Id} = @i FOR SHARE OF i", work.Connection, work.Transaction);
                iq.Parameters.AddWithValue("i", item);
                await using var r = await iq.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct)) throw StockDocumentService.Invalid($"lines[{i}].itemId", "item_not_found");
                if (r.GetBoolean(3)) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "reassignment_item_serial_not_supported", [new FieldError($"lines[{i}].itemId", "reassignment_item_serial_not_supported")]);
                if (!r.GetBoolean(1) && !r.GetBoolean(2)) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "reassignment_item_not_lot_tracked", [new FieldError($"lines[{i}].itemId", "reassignment_item_not_lot_tracked")]);
                items[item] = info = (r.GetString(0), r.GetInt16(4));
            }
            if (from == to) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "reassignment_same_lot", [new FieldError($"lines[{i}].toLot", "reassignment_same_lot")]);
            if (decimal.Round(qty, info.Decimals) != qty) throw StockDocumentService.Invalid($"lines[{i}].quantity", "invalid_quantity");
            Guid Lot(string code, string field)
            {
                using var lq = new NpgsqlCommand($"SELECT {LOT.Id} FROM {LOT.Table} WHERE {LOT.ItemId} = @i AND {LOT.LotCode} = @c", work.Connection, work.Transaction);
                lq.Parameters.AddWithValue("i", item); lq.Parameters.AddWithValue("c", code);
                return lq.ExecuteScalar() is Guid g ? g : throw new StockDocumentService.Abort(ConfigStatus.Conflict, "lot_not_found", [new FieldError($"lines[{i}].{field}", "lot_not_found")]);
            }
            resolved.Add(new ResolvedLine(item, info.Code, Lot(from, "fromLot"), Lot(to, "toLot"), qty));
        }
        return (warehouseId, input.DocumentDate!.Value, reference, reason!, resolved);
    }

    private static async Task RequireGateAsync(CompanyAuditedWork work, CancellationToken ct)
    {
        if (!await StockDocumentService.TrackingGateOnAsync(work.Connection, work.Transaction, ct)) throw Abort(ConfigStatus.Conflict, "reassignment_tracking_not_active");
    }

    private static async Task<Head> RequireAsync(CompanyAuditedWork work, Guid id, long? expectedRevision, TrackingReassignmentStatus? mustBe, CancellationToken ct)
    {
        if (expectedRevision is null) throw Abort(ConfigStatus.PreconditionRequired, "precondition_required");
        var cur = await LoadHeadAsync(work.Connection, work.Transaction, id, true, ct) ?? throw Abort(ConfigStatus.NotFound, "reassignment_not_found");
        if (cur.Revision != expectedRevision) throw new StockDocumentService.Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
        if (mustBe is { } m && cur.Status != (int)m) throw Abort(ConfigStatus.Conflict, "invalid_status");
        return cur;
    }

    private static async Task AuditAsync(CompanyAuditedWork work, short type, Guid actor, Guid id, string detail, CancellationToken ct)
    {
        if (detail.Length > AuditEventData.MaxDetailLength) detail = detail[..AuditEventData.MaxDetailLength];
        await work.AppendAuditAsync(new AuditEventData(type, ActorUserId: actor, SubjectId: id, Detail: detail), ct);
    }

    // ---------------------------------------------------------------------------------------------------------------- draft

    public Task<ConfigResult<TrackingReassignmentView>> CreateAsync(Guid actor, Guid companyId, TrackingReassignmentInput? input, CancellationToken ct = default) =>
        Run(companyId, async work =>
        {
            await RequireGateAsync(work, ct);
            var (warehouse, date, reference, reason, lines) = await ValidateAsync(work, input, ct);
            var period = await FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, date, false, ct);   // Open only (the database repeats it at the header insert)
            if (!period.Allowed) throw Abort(ConfigStatus.Conflict, period.Reason!);
            var id = Guid.NewGuid(); var now = Now;
            await using (var ins = new NpgsqlCommand(
                $"INSERT INTO {H.Table} ({H.Id}, {H.Status}, {H.WarehouseId}, {H.DocumentDate}, {H.Reference}, {H.Reason}, {H.Revision}, {H.CreatedBy}, {H.CreatedAtUtc}, {H.LastEditedBy}, {H.LastEditedAtUtc}) VALUES (@id, 1, @w, @d, @ref, @reason, 1, @by, @now, @by, @now)", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("w", warehouse); ins.Parameters.AddWithValue("d", date);
                ins.Parameters.Add(new NpgsqlParameter("ref", NpgsqlTypes.NpgsqlDbType.Varchar) { Value = (object?)reference ?? DBNull.Value });
                ins.Parameters.AddWithValue("reason", reason); ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", now);
                await ins.ExecuteNonQueryAsync(ct);
            }
            var no = 0;
            foreach (var l in lines)
            {
                await using var li = new NpgsqlCommand($"INSERT INTO {HL.Table} ({HL.ReassignmentId}, {HL.LineNo}, {HL.ItemId}, {HL.FromLotId}, {HL.ToLotId}, {HL.BaseQuantity}, {HL.CreatedAtUtc}) VALUES (@id, @n, @i, @f, @t, @q, @now)", work.Connection, work.Transaction);
                li.Parameters.AddWithValue("id", id); li.Parameters.AddWithValue("n", ++no); li.Parameters.AddWithValue("i", l.ItemId); li.Parameters.AddWithValue("f", l.FromLotId); li.Parameters.AddWithValue("t", l.ToLotId);
                li.Parameters.AddWithValue("q", l.Quantity); li.Parameters.AddWithValue("now", now);
                await li.ExecuteNonQueryAsync(ct);
            }
            await AuditAsync(work, TrackingReassignmentAuditEvents.Created, actor, id, $"tracking reassignment created warehouse={warehouse}; date={date:yyyy-MM-dd}; lines={no}; reason={reason}", ct);
            return await ReloadAsync(work, id, ct);
        }, ct);

    /// <summary>Edits the reference and the reason of a DRAFT (counted revision, last editor recorded). The lines and the warehouse and date are never edited: cancel the draft and create a new one.</summary>
    public Task<ConfigResult<TrackingReassignmentView>> UpdateAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, string? reference, string? reason, CancellationToken ct = default) =>
        Run(companyId, async work =>
        {
            await RequireGateAsync(work, ct);
            var cur = await RequireAsync(work, id, expectedRevision, TrackingReassignmentStatus.Draft, ct);
            var errors = new List<FieldError>();
            var r = NormalizeText(reason, 500, "reason", errors, true); var rf = NormalizeText(reference, 100, "reference", errors, false);
            if (errors.Count > 0) throw Abort(ConfigStatus.Invalid, "validation_failed", errors);
            await using (var upd = new NpgsqlCommand($"UPDATE {H.Table} SET {H.Reference} = @ref, {H.Reason} = @reason, {H.Revision} = {H.Revision} + 1, {H.LastEditedBy} = @by, {H.LastEditedAtUtc} = @now WHERE {H.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.Add(new NpgsqlParameter("ref", NpgsqlTypes.NpgsqlDbType.Varchar) { Value = (object?)rf ?? DBNull.Value });
                upd.Parameters.AddWithValue("reason", r!); upd.Parameters.AddWithValue("by", actor); upd.Parameters.AddWithValue("now", Now); upd.Parameters.AddWithValue("id", id);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await AuditAsync(work, TrackingReassignmentAuditEvents.Updated, actor, id, $"tracking reassignment edited r{cur.Revision + 1}; reason={r}", ct);
            return await ReloadAsync(work, id, ct);
        }, ct);

    public Task<ConfigResult<TrackingReassignmentView>> SubmitAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default) =>
        Run(companyId, async work =>
        {
            await RequireGateAsync(work, ct);
            await RequireAsync(work, id, expectedRevision, TrackingReassignmentStatus.Draft, ct);
            await using (var upd = new NpgsqlCommand($"UPDATE {H.Table} SET {H.Status} = 2, {H.SubmittedBy} = @by, {H.SubmittedAtUtc} = @now WHERE {H.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("by", actor); upd.Parameters.AddWithValue("now", Now); upd.Parameters.AddWithValue("id", id);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await AuditAsync(work, TrackingReassignmentAuditEvents.Submitted, actor, id, "tracking reassignment submitted for approval", ct);
            return await ReloadAsync(work, id, ct);
        }, ct);

    public Task<ConfigResult<TrackingReassignmentView>> CancelAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, string? reason, CancellationToken ct = default) =>
        Run(companyId, async work =>
        {
            var errors = new List<FieldError>();
            var why = NormalizeText(reason, 500, "reason", errors, true);
            if (errors.Count > 0) throw Abort(ConfigStatus.Invalid, "validation_failed", errors);
            var cur = await RequireAsync(work, id, expectedRevision, null, ct);
            if (cur.Status is not (1 or 2)) throw Abort(ConfigStatus.Conflict, "invalid_status");
            await using (var upd = new NpgsqlCommand($"UPDATE {H.Table} SET {H.Status} = 5, {H.CancelledBy} = @by, {H.CancelledAtUtc} = @now, {H.CancelReason} = @why WHERE {H.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("by", actor); upd.Parameters.AddWithValue("now", Now); upd.Parameters.AddWithValue("why", why!); upd.Parameters.AddWithValue("id", id);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await AuditAsync(work, TrackingReassignmentAuditEvents.Cancelled, actor, id, $"tracking reassignment cancelled; reason={why}", ct);
            return await ReloadAsync(work, id, ct);
        }, ct);

    public Task<ConfigResult<TrackingReassignmentView>> RejectAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, string? note, CancellationToken ct = default) =>
        Run(companyId, async work =>
        {
            var errors = new List<FieldError>();
            var n = NormalizeText(note, 500, "note", errors, true);
            if (errors.Count > 0) throw Abort(ConfigStatus.Invalid, "validation_failed", errors);
            var cur = await RequireAsync(work, id, expectedRevision, TrackingReassignmentStatus.Submitted, ct);
            if (actor == cur.CreatedBy || actor == cur.LastEditedBy || actor == cur.SubmittedBy) throw Abort(ConfigStatus.Conflict, "self_approval_not_allowed");
            await using (var upd = new NpgsqlCommand($"UPDATE {H.Table} SET {H.Status} = 4, {H.DecidedBy} = @by, {H.DecidedAtUtc} = @now, {H.DecisionNote} = @note WHERE {H.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("by", actor); upd.Parameters.AddWithValue("now", Now); upd.Parameters.AddWithValue("note", n!); upd.Parameters.AddWithValue("id", id);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await AuditAsync(work, TrackingReassignmentAuditEvents.Rejected, actor, id, $"tracking reassignment rejected; note={n}", ct);
            return await ReloadAsync(work, id, ct);
        }, ct);

    // ---------------------------------------------------------------------------------------------------------------- approve and post

    /// <summary>
    /// Approves AND posts, in one transaction, by an approver who is neither the creator, the last editor nor the submitter. Lock order (design 5.2): the item rows (FOR SHARE, serialises a tracking-flag change), then the cost position of each item and warehouse (FOR NO KEY UPDATE, the lock
    /// every posting takes first; the position itself is not changed), then the lot balances in (item, lot code) order by guarded UPDATEs (an overdraft is refused), then the entries. The effective expiry of the source lot (S3b) is judged at the later of the document date and the posting date (S3a, CQ-3).
    /// </summary>
    public Task<ConfigResult<TrackingReassignmentView>> ApproveAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default) =>
        Run(companyId, async work =>
        {
            await RequireGateAsync(work, ct);
            var cur = await RequireAsync(work, id, expectedRevision, TrackingReassignmentStatus.Submitted, ct);
            if (actor == cur.CreatedBy || actor == cur.LastEditedBy || actor == cur.SubmittedBy) throw Abort(ConfigStatus.Conflict, "self_approval_not_allowed");

            Guid branchId; string branchCode;
            await using (var wq = new NpgsqlCommand($"SELECT w.{W.IsActive}, b.{B.IsActive}, b.{B.Id}, b.{B.Code} FROM {W.Table} w JOIN {B.Table} b ON b.{B.Id} = w.{W.BranchId} WHERE w.{W.Id} = @w FOR SHARE OF w", work.Connection, work.Transaction))
            {
                wq.Parameters.AddWithValue("w", cur.WarehouseId);
                await using var r = await wq.ExecuteReaderAsync(ct);
                await r.ReadAsync(ct);
                if (!r.GetBoolean(0)) throw Abort(ConfigStatus.Conflict, "warehouse_inactive");
                if (!r.GetBoolean(1)) throw Abort(ConfigStatus.Conflict, "branch_inactive");
                branchId = r.GetGuid(2); branchCode = r.GetString(3);
            }
            var check = await FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, cur.Date, false, ct);
            if (!check.Allowed) throw Abort(ConfigStatus.Conflict, check.Reason!);
            Guid yearId; int yearLabel;
            await using (var yq = new NpgsqlCommand($"SELECT y.{FY.Id}, EXTRACT(YEAR FROM y.{FY.StartDate})::int FROM {CompanySchema.FiscalPeriod.Table} p JOIN {FY.Table} y ON y.{FY.Id} = p.{CompanySchema.FiscalPeriod.YearId} WHERE p.{CompanySchema.FiscalPeriod.Id} = @p", work.Connection, work.Transaction))
            {
                yq.Parameters.AddWithValue("p", check.PeriodId!.Value);
                await using var r = await yq.ExecuteReaderAsync(ct);
                await r.ReadAsync(ct);
                yearId = r.GetGuid(0); yearLabel = r.GetInt32(1);
            }

            var lines = await LoadLinesAsync(work.Connection, work.Transaction, id, ct);
            var now = Now;
            var operative = TrackingExpiry.OperativeDate(cur.Date, now);

            // 1. items FOR SHARE (re-validated against the CURRENT flags), then the cost positions FOR NO KEY UPDATE, both in a deterministic order
            foreach (var item in lines.Select(l => l.ItemId).Distinct().OrderBy(x => x.ToString("N"), StringComparer.Ordinal))
            {
                await using (var iq = new NpgsqlCommand($"SELECT i.{I.IsLot}, i.{I.HasExpiry}, i.{I.IsSerial} FROM {I.Table} i WHERE i.{I.Id} = @i FOR SHARE", work.Connection, work.Transaction))
                {
                    iq.Parameters.AddWithValue("i", item);
                    await using var r = await iq.ExecuteReaderAsync(ct);
                    await r.ReadAsync(ct);
                    if (r.GetBoolean(2)) throw Abort(ConfigStatus.Conflict, "reassignment_item_serial_not_supported");
                    if (!r.GetBoolean(0) && !r.GetBoolean(1)) throw Abort(ConfigStatus.Conflict, "reassignment_item_not_lot_tracked");
                }
                await using var pq = new NpgsqlCommand($"SELECT p.{CP.Id} FROM {CP.Table} p WHERE p.{CP.ItemId} = @i AND p.{CP.WarehouseId} = @w FOR NO KEY UPDATE", work.Connection, work.Transaction);
                pq.Parameters.AddWithValue("i", item); pq.Parameters.AddWithValue("w", cur.WarehouseId);
                await pq.ExecuteScalarAsync(ct);
            }

            var number = await NumberingService.IssueOrRefuseAsync(() => NumberingService.IssueAsync(work.Connection, work.Transaction, DocumentTypes.TrackingReassignment, new NumberScope(branchId, branchCode, yearId, yearLabel.ToString(CultureInfo.InvariantCulture)), id, actor, now, ct),
                DocumentTypes.TrackingReassignment, logger, () => Abort(ConfigStatus.Conflict, NumberingService.NumberAlreadyIssued));

            // 2. the lines in (item, source lot, target lot, line) order: expiry of the source lot, guarded decrement, increment, the two entries
            foreach (var l in lines.OrderBy(x => x.ItemId.ToString("N"), StringComparer.Ordinal).ThenBy(x => x.FromLot, StringComparer.Ordinal).ThenBy(x => x.ToLot, StringComparer.Ordinal).ThenBy(x => x.LineNo))
            {
                DateOnly? effective = null;
                await using (var eq = new NpgsqlCommand($"SELECT {ExpiryCorrections.LotEffective("l")} FROM {LOT.Table} l WHERE l.{LOT.Id} = @l", work.Connection, work.Transaction))
                {
                    eq.Parameters.AddWithValue("l", l.FromLotId);
                    await using var er = await eq.ExecuteReaderAsync(ct);
                    if (await er.ReadAsync(ct) && !er.IsDBNull(0)) effective = er.GetFieldValue<DateOnly>(0);
                }
                if (TrackingExpiry.IsExpired(effective, operative)) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "lot_expired", [new FieldError($"lines[{l.LineNo - 1}].fromLot", "lot_expired")]);
                await using (var dec = new NpgsqlCommand($"UPDATE {TB.Table} SET {TB.Quantity} = {TB.Quantity} - @q, {TB.UpdatedAtUtc} = @now WHERE {TB.ItemId} = @i AND {TB.WarehouseId} = @w AND {TB.LotId} = @l AND {TB.Quantity} >= @q", work.Connection, work.Transaction))
                {
                    dec.Parameters.AddWithValue("q", l.Quantity); dec.Parameters.AddWithValue("now", now); dec.Parameters.AddWithValue("i", l.ItemId); dec.Parameters.AddWithValue("w", cur.WarehouseId); dec.Parameters.AddWithValue("l", l.FromLotId);
                    if (await dec.ExecuteNonQueryAsync(ct) != 1) throw new StockDocumentService.Abort(ConfigStatus.Conflict, "lot_quantity_insufficient", [new FieldError($"lines[{l.LineNo - 1}].quantity", "lot_quantity_insufficient")]);
                }
                await using (var inc = new NpgsqlCommand(
                    $"INSERT INTO {TB.Table} ({TB.ItemId}, {TB.WarehouseId}, {TB.LotId}, {TB.Quantity}, {TB.UpdatedAtUtc}) VALUES (@i, @w, @l, @q, @now) " +
                    $"ON CONFLICT ({TB.ItemId}, {TB.WarehouseId}, {TB.LotId}) DO UPDATE SET {TB.Quantity} = {TB.Table}.{TB.Quantity} + EXCLUDED.{TB.Quantity}, {TB.UpdatedAtUtc} = EXCLUDED.{TB.UpdatedAtUtc}", work.Connection, work.Transaction))
                {
                    inc.Parameters.AddWithValue("i", l.ItemId); inc.Parameters.AddWithValue("w", cur.WarehouseId); inc.Parameters.AddWithValue("l", l.ToLotId); inc.Parameters.AddWithValue("q", l.Quantity); inc.Parameters.AddWithValue("now", now);
                    await inc.ExecuteNonQueryAsync(ct);
                }
                foreach (var (direction, lot) in new[] { ((short)2, l.FromLotId), ((short)1, l.ToLotId) })
                {
                    await using var ins = new NpgsqlCommand(
                        $"INSERT INTO {TE.Table} ({PAR.ReassignmentId}, {PAR.ReassignmentLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.LotId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) VALUES (@r, @n, @i, @w, @l, @d, @q, @eff, @now)", work.Connection, work.Transaction);
                    ins.Parameters.AddWithValue("r", id); ins.Parameters.AddWithValue("n", l.LineNo); ins.Parameters.AddWithValue("i", l.ItemId); ins.Parameters.AddWithValue("w", cur.WarehouseId); ins.Parameters.AddWithValue("l", lot);
                    ins.Parameters.AddWithValue("d", direction); ins.Parameters.AddWithValue("q", l.Quantity); ins.Parameters.AddWithValue("eff", cur.Date); ins.Parameters.AddWithValue("now", now);
                    await ins.ExecuteNonQueryAsync(ct);
                }
            }

            await using (var upd = new NpgsqlCommand($"UPDATE {H.Table} SET {H.Status} = 3, {H.Number} = @num, {H.FiscalYearId} = @fy, {H.DecidedBy} = @by, {H.DecidedAtUtc} = @now WHERE {H.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("num", number.Number); upd.Parameters.AddWithValue("fy", yearId); upd.Parameters.AddWithValue("by", actor); upd.Parameters.AddWithValue("now", now); upd.Parameters.AddWithValue("id", id);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await AuditAsync(work, TrackingReassignmentAuditEvents.Posted, actor, id, $"tracking reassignment approved and posted number={number.Number}; date={cur.Date:yyyy-MM-dd}; lines={lines.Count}; quantity only, no cost entry, no journal", ct);
            return await ReloadAsync(work, id, ct);
        }, ct);
}

/// <summary>Authorization in front of <see cref="TrackingReassignmentService"/> (company-wide permissions <c>company.stockreassignment.*</c>, privileged, in no preset role): view for the reads, create for create, edit and cancel, submit for submit, approve for approve (which also posts) and reject.</summary>
public sealed class TrackingReassignmentManagementService(AccessService access, TrackingReassignmentService service)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private Task<bool> Allowed(Guid user, Guid company, string code, CancellationToken ct) => access.IsAllowedAsync(user, company, code, ScopeTarget.Company, ct);

    public async Task<ConfigResult<TrackingReassignmentView>> CreateAsync(Guid user, Guid company, TrackingReassignmentInput? input, CancellationToken ct = default) =>
        await Allowed(user, company, PermissionCatalog.Codes.StockReassignmentCreate, ct) ? await service.CreateAsync(user, company, input, ct) : Denied<TrackingReassignmentView>();

    public async Task<ConfigResult<TrackingReassignmentView>> UpdateAsync(Guid user, Guid company, Guid id, long? expectedRevision, string? reference, string? reason, CancellationToken ct = default) =>
        await Allowed(user, company, PermissionCatalog.Codes.StockReassignmentCreate, ct) ? await service.UpdateAsync(user, company, id, expectedRevision, reference, reason, ct) : Denied<TrackingReassignmentView>();

    public async Task<ConfigResult<TrackingReassignmentView>> SubmitAsync(Guid user, Guid company, Guid id, long? expectedRevision, CancellationToken ct = default) =>
        await Allowed(user, company, PermissionCatalog.Codes.StockReassignmentSubmit, ct) ? await service.SubmitAsync(user, company, id, expectedRevision, ct) : Denied<TrackingReassignmentView>();

    public async Task<ConfigResult<TrackingReassignmentView>> CancelAsync(Guid user, Guid company, Guid id, long? expectedRevision, string? reason, CancellationToken ct = default) =>
        await Allowed(user, company, PermissionCatalog.Codes.StockReassignmentCreate, ct) ? await service.CancelAsync(user, company, id, expectedRevision, reason, ct) : Denied<TrackingReassignmentView>();

    public async Task<ConfigResult<TrackingReassignmentView>> ApproveAsync(Guid user, Guid company, Guid id, long? expectedRevision, CancellationToken ct = default) =>
        await Allowed(user, company, PermissionCatalog.Codes.StockReassignmentApprove, ct) ? await service.ApproveAsync(user, company, id, expectedRevision, ct) : Denied<TrackingReassignmentView>();

    public async Task<ConfigResult<TrackingReassignmentView>> RejectAsync(Guid user, Guid company, Guid id, long? expectedRevision, string? note, CancellationToken ct = default) =>
        await Allowed(user, company, PermissionCatalog.Codes.StockReassignmentApprove, ct) ? await service.RejectAsync(user, company, id, expectedRevision, note, ct) : Denied<TrackingReassignmentView>();

    public async Task<ConfigResult<TrackingReassignmentView>> GetAsync(Guid user, Guid company, Guid id, CancellationToken ct = default)
    {
        if (!await Allowed(user, company, PermissionCatalog.Codes.StockReassignmentView, ct)) return Denied<TrackingReassignmentView>();
        return await service.GetAsync(company, id, ct) is { } v ? ConfigResult<TrackingReassignmentView>.Ok(v) : ConfigResult<TrackingReassignmentView>.Fail(ConfigStatus.NotFound, "reassignment_not_found");
    }

    public async Task<ConfigResult<IReadOnlyList<TrackingReassignmentView>>> ListAsync(Guid user, Guid company, int? status = null, int skip = 0, int take = 50, CancellationToken ct = default) =>
        await Allowed(user, company, PermissionCatalog.Codes.StockReassignmentView, ct) ? ConfigResult<IReadOnlyList<TrackingReassignmentView>>.Ok(await service.ListAsync(company, status, skip, take, ct)) : Denied<IReadOnlyList<TrackingReassignmentView>>();
}
