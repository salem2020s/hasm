using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using M = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemMinStock;
using U = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Unit;
using W = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;

namespace Hasm.Infrastructure.Inventory;

/// <summary>Business audit events of the minimum stock level (owner decision D-296 P3), inside the inventory master-data range 1120-1139.</summary>
public static class MinStockAuditEvents
{
    public const short Set = 1132;
    public const short Cleared = 1133;
}

/// <summary>One configured threshold: the minimum stock of an item in a warehouse, in the item's BASE unit. An unset threshold has no record at all (the alert is disabled).</summary>
public sealed record MinStockView(Guid ItemId, string ItemCode, Guid WarehouseId, string WarehouseCode, string BaseUnitCode, decimal MinQuantity, long Revision, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

public sealed record MinStockPage(IReadOnlyList<MinStockView> Items, long Total);

/// <summary>
/// One item and warehouse whose physical on-hand quantity is BELOW its threshold (equal is not low). <see cref="OnHandQuantity"/> is the physical quantity of the costing ledger, exactly the quantity of the stock balances report.
/// <see cref="AvailableQuantity"/> is null with <see cref="AvailabilityReason"/> because Release 1 has NO reservation or allocation (owner decisions D-077 and the reservation scope clarification: quotes, orders and other documents reserve nothing;
/// a stock-allocation contract is a future capability), so no approved rule defines "available" yet. The alert is therefore evaluated on the physical on-hand quantity.
/// </summary>
public sealed record LowStockRow(Guid ItemId, string ItemCode, string? ItemNameAr, string? ItemNameEn, Guid WarehouseId, string WarehouseCode, string? WarehouseNameAr, string? WarehouseNameEn, string BaseUnitCode,
    decimal MinQuantity, decimal OnHandQuantity, decimal? AvailableQuantity, string? AvailabilityReason, decimal Shortfall, long ThresholdRevision);

public sealed record LowStockPage(IReadOnlyList<LowStockRow> Items, long Total);

/// <summary>
/// Minimum stock thresholds per item and warehouse (owner decision D-296 P3). <b>No authorization here by design:</b> <see cref="MinStockManagementService"/> wraps it and passes the warehouses the caller may see; the restriction is
/// applied INSIDE every query before paging and totals. A change runs in <see cref="CompanyAuditedTransactions"/> (the change and its audit event commit or roll back together) with optimistic concurrency on the revision of the row.
/// This creates NO stock movement, NO ledger entry, NO reservation and NO purchase document; nothing here writes to stock or costing tables.
/// </summary>
public sealed class MinStockService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock)
{
    /// <summary>Why <see cref="LowStockRow.AvailableQuantity"/> is null (an open question for the owner, recorded in docs/INTEGRATION-STATUS.md).</summary>
    public const string AvailabilityNotDefined = "reservations_not_implemented";

    private sealed class Unchanged(MinStockView value) : Exception("unchanged") { public MinStockView Value { get; } = value; }

    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null, long? currentRevision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code, currentRevision);
    }

    private static NpgsqlParameter Ids(string name, IEnumerable<Guid> ids) => new(name, NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.Distinct().ToArray() };
    private static string? S(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static Abort Invalid(string field, string code) => new(ConfigStatus.Invalid, "validation_failed", [new FieldError(field, code)]);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private static string ViewSelect => $"SELECT m.{M.ItemId}, i.{I.Code}, m.{M.WarehouseId}, w.{W.Code}, bu.{U.Code}, m.{M.MinQuantity}, m.{M.Revision}, m.{M.CreatedAtUtc}, m.{M.UpdatedAtUtc} " +
        $"FROM {M.Table} m JOIN {I.Table} i ON i.{I.Id} = m.{M.ItemId} JOIN {W.Table} w ON w.{W.Id} = m.{M.WarehouseId} JOIN {U.Table} bu ON bu.{U.Id} = i.{I.BaseUnitId}";

    private static MinStockView ReadView(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetDecimal(5), r.GetInt64(6),
        new DateTimeOffset(DateTime.SpecifyKind(r.GetDateTime(7), DateTimeKind.Utc)), new DateTimeOffset(DateTime.SpecifyKind(r.GetDateTime(8), DateTimeKind.Utc)));

    private static async Task<MinStockView?> Load(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid itemId, Guid warehouseId, bool forUpdate, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"{ViewSelect} WHERE m.{M.ItemId} = @i AND m.{M.WarehouseId} = @w{(forUpdate ? $" FOR UPDATE OF m" : "")}", conn, tx);
        q.Parameters.AddWithValue("i", itemId); q.Parameters.AddWithValue("w", warehouseId);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadView(r) : null;
    }

    private async Task<ConfigResult<T>> Mutate<T>(Guid companyId, Func<CompanyAuditedWork, Task<T>> work, CancellationToken ct)
    {
        try { return ConfigResult<T>.Ok(await transactions.ExecuteAsync(companyId, work, ct)); }
        catch (Abort a) { return a.To<T>(); }
        catch (Unchanged u) when (u.Value is T v) { return ConfigResult<T>.Ok(v); }   // nothing was written: the transaction rolls back and no audit event exists
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "min_stock_exists"); }
    }

    /// <summary>
    /// Sets or changes the threshold of one item in one warehouse. <paramref name="expectedRevision"/> null creates (refused when one exists); a value updates that exact revision. The quantity is positive and has at most the
    /// decimals of the item's base unit (the precision of every stock quantity). Only an active goods item in an active warehouse can get a threshold.
    /// </summary>
    public Task<ConfigResult<MinStockView>> SetAsync(Guid actor, Guid companyId, Guid itemId, Guid warehouseId, long? expectedRevision, decimal? minQuantity, CancellationToken ct = default) =>
        Mutate(companyId, async work =>
        {
            var conn = work.Connection; var tx = work.Transaction;
            if (minQuantity is not { } qty) throw Invalid("minQuantity", "required");
            if (qty <= 0) throw Invalid("minQuantity", "must_be_positive");
            if (qty >= 1_000_000_000m) throw Invalid("minQuantity", "out_of_range");
            string itemCode; string warehouseCode; int decimals;
            await using (var q = new NpgsqlCommand(
                $"SELECT i.{I.Code}, i.{I.ItemType}, i.{I.IsActive}, bu.{U.Decimals} FROM {I.Table} i JOIN {U.Table} bu ON bu.{U.Id} = i.{I.BaseUnitId} WHERE i.{I.Id} = @i FOR KEY SHARE OF i", conn, tx))
            {
                q.Parameters.AddWithValue("i", itemId);
                await using var r = await q.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct)) throw new Abort(ConfigStatus.NotFound, "item_not_found");
                itemCode = r.GetString(0);
                if (r.GetInt16(1) != 1) throw Invalid("itemId", "item_not_stockable");
                if (!r.GetBoolean(2)) throw Invalid("itemId", "item_inactive");
                decimals = r.GetInt32(3);
            }
            await using (var q = new NpgsqlCommand($"SELECT {W.Code}, {W.IsActive} FROM {W.Table} WHERE {W.Id} = @w FOR KEY SHARE", conn, tx))
            {
                q.Parameters.AddWithValue("w", warehouseId);
                await using var r = await q.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct)) throw new Abort(ConfigStatus.NotFound, "warehouse_not_found");
                warehouseCode = r.GetString(0);
                if (!r.GetBoolean(1)) throw Invalid("warehouseId", "warehouse_inactive");
            }
            if (decimal.Round(qty, decimals, MidpointRounding.ToEven) != qty) throw Invalid("minQuantity", "too_many_decimals");
            var cur = await Load(conn, tx, itemId, warehouseId, true, ct);
            if (cur is null)
            {
                if (expectedRevision is not null) throw new Abort(ConfigStatus.NotFound, "min_stock_not_found");
                await using var ins = new NpgsqlCommand(
                    $"INSERT INTO {M.Table} ({M.ItemId}, {M.WarehouseId}, {M.MinQuantity}, {M.Revision}, {M.CreatedBy}, {M.CreatedAtUtc}, {M.UpdatedBy}, {M.UpdatedAtUtc}) VALUES (@i, @w, @q, 1, @a, @now, @a, @now)", conn, tx);
                ins.Parameters.AddWithValue("i", itemId); ins.Parameters.AddWithValue("w", warehouseId); ins.Parameters.AddWithValue("q", qty); ins.Parameters.AddWithValue("a", actor); ins.Parameters.AddWithValue("now", Now);
                await ins.ExecuteNonQueryAsync(ct);
                await work.AppendAuditAsync(new AuditEventData(MinStockAuditEvents.Set, ActorUserId: actor, SubjectId: itemId, Detail: $"min stock item {itemCode} warehouse {warehouseCode} set {qty:0.##########} r1 (warehouse {warehouseId})"), ct);
            }
            else
            {
                if (expectedRevision is null) throw new Abort(ConfigStatus.PreconditionRequired, "precondition_required", null, cur.Revision);
                if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
                if (cur.MinQuantity == qty) throw new Unchanged(cur);   // nothing changes: no revision bump, no audit event
                await using var upd = new NpgsqlCommand($"UPDATE {M.Table} SET {M.MinQuantity} = @q, {M.Revision} = {M.Revision} + 1, {M.UpdatedBy} = @a, {M.UpdatedAtUtc} = @now WHERE {M.ItemId} = @i AND {M.WarehouseId} = @w", conn, tx);
                upd.Parameters.AddWithValue("i", itemId); upd.Parameters.AddWithValue("w", warehouseId); upd.Parameters.AddWithValue("q", qty); upd.Parameters.AddWithValue("a", actor); upd.Parameters.AddWithValue("now", Now);
                await upd.ExecuteNonQueryAsync(ct);
                await work.AppendAuditAsync(new AuditEventData(MinStockAuditEvents.Set, ActorUserId: actor, SubjectId: itemId, Detail: $"min stock item {itemCode} warehouse {warehouseCode} {cur.MinQuantity:0.##########} -> {qty:0.##########} r{cur.Revision + 1} (warehouse {warehouseId})"), ct);
            }
            return (await Load(conn, tx, itemId, warehouseId, false, ct))!;
        }, ct);

    /// <summary>Clears the threshold (deletes the row: an unset threshold disables the alert). The exact revision is required; the removed record is returned.</summary>
    public Task<ConfigResult<MinStockView>> ClearAsync(Guid actor, Guid companyId, Guid itemId, Guid warehouseId, long? expectedRevision, CancellationToken ct = default)
    {
        if (expectedRevision is null) return Task.FromResult(ConfigResult<MinStockView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required"));
        return Mutate(companyId, async work =>
        {
            var cur = await Load(work.Connection, work.Transaction, itemId, warehouseId, true, ct) ?? throw new Abort(ConfigStatus.NotFound, "min_stock_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            await using (var del = new NpgsqlCommand($"DELETE FROM {M.Table} WHERE {M.ItemId} = @i AND {M.WarehouseId} = @w", work.Connection, work.Transaction))
            {
                del.Parameters.AddWithValue("i", itemId); del.Parameters.AddWithValue("w", warehouseId);
                await del.ExecuteNonQueryAsync(ct);
            }
            await work.AppendAuditAsync(new AuditEventData(MinStockAuditEvents.Cleared, ActorUserId: actor, SubjectId: itemId, Detail: $"min stock item {cur.ItemCode} warehouse {cur.WarehouseCode} cleared (was {cur.MinQuantity:0.##########} r{cur.Revision}; warehouse {warehouseId})"), ct);
            return cur;
        }, ct);
    }

    /// <summary>The configured thresholds in the warehouses given (an optional item and warehouse filter); a warehouse not in <paramref name="visibleWarehouses"/> is never read.</summary>
    public async Task<MinStockPage> ListAsync(Guid companyId, IReadOnlyCollection<Guid> visibleWarehouses, Guid? itemId, Guid? warehouseId, int offset, int limit, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var where = $"WHERE m.{M.WarehouseId} = ANY(@vis) AND (@i::uuid IS NULL OR m.{M.ItemId} = @i) AND (@w::uuid IS NULL OR m.{M.WarehouseId} = @w)";
        long total;
        await using (var c = new NpgsqlCommand($"SELECT count(*) FROM {M.Table} m {where}", conn))
        {
            c.Parameters.Add(Ids("vis", visibleWarehouses)); c.Parameters.Add(new NpgsqlParameter("i", NpgsqlDbType.Uuid) { Value = (object?)itemId ?? DBNull.Value }); c.Parameters.Add(new NpgsqlParameter("w", NpgsqlDbType.Uuid) { Value = (object?)warehouseId ?? DBNull.Value });
            total = Convert.ToInt64(await c.ExecuteScalarAsync(ct));
        }
        var rows = new List<MinStockView>();
        await using var q = new NpgsqlCommand($"{ViewSelect} {where} ORDER BY i.{I.Code}, w.{W.Code}, m.{M.ItemId}, m.{M.WarehouseId} LIMIT @lim OFFSET @off", conn);
        q.Parameters.Add(Ids("vis", visibleWarehouses)); q.Parameters.Add(new NpgsqlParameter("i", NpgsqlDbType.Uuid) { Value = (object?)itemId ?? DBNull.Value }); q.Parameters.Add(new NpgsqlParameter("w", NpgsqlDbType.Uuid) { Value = (object?)warehouseId ?? DBNull.Value });
        q.Parameters.AddWithValue("lim", Math.Clamp(limit, 1, 200)); q.Parameters.AddWithValue("off", Math.Max(0, offset));
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) rows.Add(ReadView(r));
        return new MinStockPage(rows, total);
    }

    /// <summary>
    /// The low-stock list: active goods items with a threshold whose PHYSICAL on-hand quantity (the sum of the costing entries, the quantity of the stock balances report) is below it. Equal is not low; an item without any entry has
    /// on-hand 0; an item without a threshold never appears. Restricted to <paramref name="visibleWarehouses"/> inside the query, before paging and the total.
    /// </summary>
    public async Task<LowStockPage> LowStockAsync(Guid companyId, IReadOnlyCollection<Guid> visibleWarehouses, Guid? warehouseId, int offset, int limit, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var from =
            $"FROM {M.Table} m JOIN {I.Table} i ON i.{I.Id} = m.{M.ItemId} JOIN {W.Table} w ON w.{W.Id} = m.{M.WarehouseId} JOIN {U.Table} bu ON bu.{U.Id} = i.{I.BaseUnitId} " +
            // the ledger is read through the unique position of the pair (item, warehouse) and the (position, seq) index of the cost entries, never by a scan of all entries; a pair without a position has on-hand 0
            $"LEFT JOIN {CP.Table} p ON p.{CP.ItemId} = m.{M.ItemId} AND p.{CP.WarehouseId} = m.{M.WarehouseId} " +
            $"CROSS JOIN LATERAL (SELECT COALESCE(SUM(e.{CE.Direction} * e.{CE.Quantity}), 0) AS qty FROM {CE.Table} e WHERE e.{CE.PositionId} = p.{CP.Id}) s " +
            $"WHERE m.{M.WarehouseId} = ANY(@vis) AND (@w::uuid IS NULL OR m.{M.WarehouseId} = @w) AND i.{I.IsActive} AND i.{I.ItemType} = 1 AND w.{W.IsActive} AND s.qty < m.{M.MinQuantity}";
        void Bind(NpgsqlCommand c) { c.Parameters.Add(Ids("vis", visibleWarehouses)); c.Parameters.Add(new NpgsqlParameter("w", NpgsqlDbType.Uuid) { Value = (object?)warehouseId ?? DBNull.Value }); }
        long total;
        await using (var c = new NpgsqlCommand($"SELECT count(*) {from}", conn)) { Bind(c); total = Convert.ToInt64(await c.ExecuteScalarAsync(ct)); }
        var rows = new List<LowStockRow>();
        await using var q = new NpgsqlCommand(
            $"SELECT m.{M.ItemId}, i.{I.Code}, i.{I.NameAr}, i.{I.NameEn}, m.{M.WarehouseId}, w.{W.Code}, w.{W.NameAr}, w.{W.NameEn}, bu.{U.Code}, m.{M.MinQuantity}, s.qty, m.{M.Revision} {from} " +
            $"ORDER BY i.{I.Code}, w.{W.Code}, m.{M.ItemId}, m.{M.WarehouseId} LIMIT @lim OFFSET @off", conn);
        Bind(q); q.Parameters.AddWithValue("lim", Math.Clamp(limit, 1, 200)); q.Parameters.AddWithValue("off", Math.Max(0, offset));
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var min = r.GetDecimal(9); var onHand = r.GetDecimal(10);
            rows.Add(new LowStockRow(r.GetGuid(0), r.GetString(1), S(r, 2), S(r, 3), r.GetGuid(4), r.GetString(5), S(r, 6), S(r, 7), r.GetString(8), min, onHand, null, AvailabilityNotDefined, min - onHand, r.GetInt64(11)));
        }
        return new LowStockPage(rows, total);
    }
}

/// <summary>
/// Authorized entry point. Viewing (the list and the thresholds) needs <c>company.stockbalance.view</c> on the warehouse (warehouse-scoped, so a branch-restricted user sees only their warehouses; it is the permission of the stock balances
/// report the widget links to). Setting or clearing needs the inventory master-data edit permission <c>company.items.update</c> AND <c>company.stockbalance.view</c> on that warehouse (no write into, and no disclosure of, a warehouse the caller cannot see).
/// </summary>
public sealed class MinStockManagementService(AccessService access, StockBalanceManagementService balances, MinStockService service)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");

    private async Task<IReadOnlyList<Guid>> VisibleAsync(Guid user, Guid company, CancellationToken ct) => [.. (await balances.VisibleAsync(user, company, ct)).Visible.Select(w => w.Id)];

    public async Task<ConfigResult<LowStockPage>> LowStockAsync(Guid user, Guid company, Guid? warehouseId, int offset, int limit, CancellationToken ct = default)
    {
        var visible = await VisibleAsync(user, company, ct);
        return visible.Count == 0 ? Denied<LowStockPage>() : ConfigResult<LowStockPage>.Ok(await service.LowStockAsync(company, visible, warehouseId, offset, limit, ct));
    }

    public async Task<ConfigResult<MinStockPage>> ListAsync(Guid user, Guid company, Guid? itemId, Guid? warehouseId, int offset, int limit, CancellationToken ct = default)
    {
        var visible = await VisibleAsync(user, company, ct);
        return visible.Count == 0 ? Denied<MinStockPage>() : ConfigResult<MinStockPage>.Ok(await service.ListAsync(company, visible, itemId, warehouseId, offset, limit, ct));
    }

    private async Task<bool> MayWrite(Guid user, Guid company, Guid warehouseId, CancellationToken ct) =>
        await access.IsAllowedAsync(user, company, PermissionCatalog.Codes.ItemsUpdate, ScopeTarget.Company, ct) && (await VisibleAsync(user, company, ct)).Contains(warehouseId);

    public async Task<ConfigResult<MinStockView>> SetAsync(Guid user, Guid company, Guid itemId, Guid warehouseId, long? expectedRevision, decimal? minQuantity, CancellationToken ct = default) =>
        await MayWrite(user, company, warehouseId, ct) ? await service.SetAsync(user, company, itemId, warehouseId, expectedRevision, minQuantity, ct) : Denied<MinStockView>();

    public async Task<ConfigResult<MinStockView>> ClearAsync(Guid user, Guid company, Guid itemId, Guid warehouseId, long? expectedRevision, CancellationToken ct = default) =>
        await MayWrite(user, company, warehouseId, ct) ? await service.ClearAsync(user, company, itemId, warehouseId, expectedRevision, ct) : Denied<MinStockView>();
}
