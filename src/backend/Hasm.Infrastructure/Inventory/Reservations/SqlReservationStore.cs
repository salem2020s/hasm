using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Npgsql;
using NG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NegativeStockGuard;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using R = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;

namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>
/// M-RES-01..04: the PostgreSQL <see cref="IReservationStore"/> / <see cref="IReservationHousekeeping"/> over the installed company migration 0078 (physical names only from <see cref="CompanySchema"/>). One store per company (the port carries no company id; the wiring
/// factory binds it to the authenticated company, like the resolution store). <see cref="WithPositionLockAsync{T}"/> is ONE company audited transaction: the costing engine's own position lock (warehouse then item, creating the position
/// when absent) is taken first, the on-hand quantity, active sum and idempotency key are read AFTER it on the same connection, the row and its audit event are written in that transaction (the audit stream lock is the last lock) and a unit that wrote nothing
/// (any refusal) is rolled back instead of committed. The idempotency key is unique per (creator, key): an insert that loses that race returns false and the service replays. Rows are never deleted and a release or expiry is a compare-and-set on the
/// Active status. The clock is always the database transaction instant. INERT: no DI registration, no route; the gate stays OFF.
/// </summary>
public sealed class SqlReservationStore(Guid companyId, CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, InventoryCostingService costing) : IReservationStore, IReservationHousekeeping
{
    public Guid CompanyId => companyId;

    private const string Columns = $"{R.Id}, {R.ItemId}, {R.WarehouseId}, {R.Quantity}, {R.Status}, {R.PurposeReference}, {R.Reason}, {R.CreatedBy}, {R.CreatedAtUtc}, {R.ExpiresAtUtc}, {R.ReleasedBy}, {R.ReleasedAtUtc}, {R.ReleaseReason}, {R.IdempotencyKey}, {R.RequestFingerprint}, {R.Revision}";

    private sealed class NothingWritten<T>(T result) : Exception { public T Result { get; } = result; }

    internal static StockReservation Read(NpgsqlDataReader r, int o = 0) =>
        new(r.GetGuid(o), r.GetGuid(o + 1), r.GetGuid(o + 2), r.GetDecimal(o + 3), (ReservationStatus)r.GetInt16(o + 4), r.IsDBNull(o + 5) ? null : r.GetString(o + 5), r.GetString(o + 6), r.GetGuid(o + 7),
            r.GetFieldValue<DateTimeOffset>(o + 8), r.GetFieldValue<DateTimeOffset>(o + 9), r.IsDBNull(o + 10) ? null : r.GetGuid(o + 10), r.IsDBNull(o + 11) ? null : r.GetFieldValue<DateTimeOffset>(o + 11),
            r.IsDBNull(o + 12) ? null : r.GetString(o + 12), r.IsDBNull(o + 13) ? null : r.GetString(o + 13), r.IsDBNull(o + 14) ? null : r.GetString(o + 14), r.GetInt64(o + 15));

    /// <summary>Maps a 0078 guard refusal to its stable rule name by the (static, data-free) message of the RAISE EXCEPTION; unknown guards keep a generic name.</summary>
    internal static string RuleOf(PostgresException e)
    {
        var m = e.MessageText ?? "";
        if (m.Contains("starts active at revision 1", StringComparison.Ordinal)) return ReservationRules.StartsActiveRevisionOne;
        if (m.Contains("release time", StringComparison.Ordinal)) return ReservationRules.ReleaseTimeInvalid;   // before the creation-time test: this message also mentions "not in the future" and "creation"
        if (m.Contains("creation time of a reservation is not in the future", StringComparison.Ordinal)) return ReservationRules.CreationNotInFuture;
        if (m.Contains("already expired", StringComparison.Ordinal)) return ReservationRules.AlreadyExpired;
        if (m.Contains("only an active goods item", StringComparison.Ordinal)) return ReservationRules.OnlyActiveGoods;
        if (m.Contains("tracked items", StringComparison.Ordinal)) return ReservationRules.TrackedNotReservable;
        if (m.Contains("active warehouse", StringComparison.Ordinal)) return ReservationRules.WarehouseNotActive;
        if (m.Contains("never change", StringComparison.Ordinal)) return ReservationRules.ImmutableColumns;
        if (m.Contains("advances by one", StringComparison.Ordinal)) return ReservationRules.RevisionAdvancesByOne;
        if (m.Contains("is final", StringComparison.Ordinal)) return ReservationRules.FinalState;
        if (m.Contains("at or after its expiry", StringComparison.Ordinal)) return ReservationRules.ExpiredBeforeDue;
        if (m.Contains("released or marked expired only", StringComparison.Ordinal)) return ReservationRules.OnlyReleaseOrExpire;
        if (m.Contains("never deleted", StringComparison.Ordinal)) return ReservationRules.NeverDeleted;
        return e.SqlState == PostgresErrorCodes.CheckViolation ? ReservationRules.ShapeCheck : "database_guard";
    }

    public async Task<T> WithPositionLockAsync<T>(Guid itemId, Guid warehouseId, Func<IReservationPosition, Task<T>> work, CancellationToken ct)
    {
        try
        {
            return await transactions.ExecuteAsync(companyId, async w =>
            {
                IReservationPosition position;
                List<ReservationAuditEntry> audits;
                try
                {
                    // the costing engine's own lock (warehouse then item; the position is created when absent); the engine keeps its tracked-item refusal (only receipt posting opts in)
                    var locked = (await costing.LockPositionsInWorkAsync(w, [(itemId, warehouseId)], ct))[(itemId, warehouseId)];
                    var p = new Position(w, itemId, warehouseId, locked.Quantity);
                    await p.StartAsync(ct);
                    position = p; audits = p.Audits;
                }
                catch (CostingException)
                {
                    // the engine refused the position (tracked, unknown or unusable item/warehouse): the unit runs against a READ-ONLY position that reports the real item facts with nothing on hand, so the service answers its own stable refusal and nothing is written
                    var p = new Position(w, itemId, warehouseId, 0m);
                    await p.StartAsync(ct);
                    throw new NothingWritten<T>(await work(new ReadOnlyPosition(p)));
                }
                var result = await work(position);
                if (audits.Count == 0) throw new NothingWritten<T>(result);   // a refusal: roll back (the audited transaction needs an event to commit)
                foreach (var a in audits) await w.AppendAuditAsync(ToEvent(a), ct);   // the audit stream lock is the LAST lock
                return result;
            }, ct);
        }
        catch (NothingWritten<T> n) { return n.Result; }
    }

    private static async Task<DateTimeOffset> NowAsync(CompanyAuditedWork w, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand("SELECT transaction_timestamp()", w.Connection, w.Transaction);
        await using var r = await q.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return r.GetFieldValue<DateTimeOffset>(0);
    }

    private sealed class ReadOnlyPosition(Position inner) : IReservationPosition
    {
        public DateTimeOffset NowUtc => inner.NowUtc;
        public Task<ItemFacts> GetItemFactsAsync(CancellationToken ct) => inner.GetItemFactsAsync(ct);
        public Task<bool> WarehouseIsActiveAsync(CancellationToken ct) => inner.WarehouseIsActiveAsync(ct);
        public Task<decimal> OnHandAsync(CancellationToken ct) => Task.FromResult(0m);   // no lock was taken: nothing may be promised
        public Task<decimal> ActiveSumAsync(CancellationToken ct) => inner.ActiveSumAsync(ct);
        public Task<StockReservation?> FindByKeyAsync(Guid actor, string key, CancellationToken ct) => inner.FindByKeyAsync(actor, key, ct);
        public Task<bool> InsertAsync(StockReservation row, ReservationAuditEntry audit, CancellationToken ct) => throw new ReservationRuleViolationException(ReservationRules.OnlyActiveGoods);
    }

    internal static AuditEventData ToEvent(ReservationAuditEntry a)
    {
        var detail = a.Detail.Length > AuditEventData.MaxDetailLength ? a.Detail[..AuditEventData.MaxDetailLength] : a.Detail;
        return new AuditEventData(a.EventType, ActorUserId: a.ActorUserId, SubjectId: a.SubjectId, Detail: detail);
    }

    private sealed class Position(CompanyAuditedWork w, Guid item, Guid warehouse, decimal onHand) : IReservationPosition
    {
        public List<ReservationAuditEntry> Audits { get; } = [];
        public DateTimeOffset NowUtc { get; private set; }

        public async Task StartAsync(CancellationToken ct) => NowUtc = await NowAsync(w, ct);   // the database transaction instant, never an application clock

        private NpgsqlCommand Cmd(string sql) => new(sql, w.Connection, w.Transaction);

        public async Task<ItemFacts> GetItemFactsAsync(CancellationToken ct)
        {
            bool exists, goods, tracked;
            await using (var q = Cmd($"SELECT {CompanySchema.Item.ItemType}, {CompanySchema.Item.IsActive}, {CompanySchema.Item.IsLot}, {CompanySchema.Item.IsSerial}, {CompanySchema.Item.HasExpiry} FROM {CompanySchema.Item.Table} WHERE {CompanySchema.Item.Id} = @i"))
            {
                q.Parameters.AddWithValue("i", item);
                await using var r = await q.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct)) return new ItemFacts(false, false, false, false);
                exists = true; goods = r.GetInt16(0) == 1 && r.GetBoolean(1); tracked = r.GetBoolean(2) || r.GetBoolean(3) || r.GetBoolean(4);
            }
            await using var o = Cmd($"SELECT {NG.HasOpenFunction}(@i, @w)");
            o.Parameters.AddWithValue("i", item); o.Parameters.AddWithValue("w", warehouse);
            return new ItemFacts(exists, goods, tracked, (bool)(await o.ExecuteScalarAsync(ct))!);
        }

        public async Task<bool> WarehouseIsActiveAsync(CancellationToken ct)
        {
            // FOR SHARE (Part B M-1): serializes with warehouse deactivation, which holds the same row FOR UPDATE. A creation that read "active" keeps the share lock until this unit commits, so a concurrent deactivation waits and then sees the reservation;
            // a deactivation that committed first is waited for here and the re-evaluated row reads inactive.
            await using var q = Cmd($"SELECT {CompanySchema.Warehouse.IsActive} FROM {CompanySchema.Warehouse.Table} WHERE {CompanySchema.Warehouse.Id} = @w FOR SHARE");
            q.Parameters.AddWithValue("w", warehouse);
            return await q.ExecuteScalarAsync(ct) is true;
        }

        public Task<decimal> OnHandAsync(CancellationToken ct) => Task.FromResult(onHand);   // read under the position lock taken at the start of the unit

        public async Task<decimal> ActiveSumAsync(CancellationToken ct)
        {
            await using var q = Cmd($"SELECT coalesce(sum({R.Quantity}), 0) FROM {R.Table} WHERE {R.ItemId} = @i AND {R.WarehouseId} = @w AND {SqlReservedStockReader.ActivePredicate}");
            q.Parameters.AddWithValue("i", item); q.Parameters.AddWithValue("w", warehouse);
            return (decimal)(await q.ExecuteScalarAsync(ct))!;
        }

        public async Task<StockReservation?> FindByKeyAsync(Guid actor, string key, CancellationToken ct)
        {
            await using var q = Cmd($"SELECT {Columns} FROM {R.Table} WHERE {R.CreatedBy} = @a AND {R.IdempotencyKey} = @k");
            q.Parameters.AddWithValue("a", actor); q.Parameters.AddWithValue("k", key);
            await using var r = await q.ExecuteReaderAsync(ct);
            return await r.ReadAsync(ct) ? Read(r) : null;
        }

        public async Task<bool> InsertAsync(StockReservation row, ReservationAuditEntry audit, CancellationToken ct)
        {
            try
            {
                await using var q = Cmd($"INSERT INTO {R.Table} ({Columns}) VALUES (@id, @i, @w, @q, 0, @p, @reason, @by, @created, @expires, NULL, NULL, NULL, @key, @fp, 1) ON CONFLICT ({R.CreatedBy}, {R.IdempotencyKey}) DO NOTHING");
                q.Parameters.AddWithValue("id", row.Id); q.Parameters.AddWithValue("i", row.ItemId); q.Parameters.AddWithValue("w", row.WarehouseId); q.Parameters.AddWithValue("q", row.Quantity);
                q.Parameters.AddWithValue("p", (object?)row.PurposeRef ?? DBNull.Value); q.Parameters.AddWithValue("reason", row.Reason); q.Parameters.AddWithValue("by", row.CreatedBy);
                q.Parameters.AddWithValue("created", row.CreatedAtUtc); q.Parameters.AddWithValue("expires", row.ExpiresAtUtc);
                q.Parameters.AddWithValue("key", (object?)row.IdempotencyKey ?? DBNull.Value); q.Parameters.AddWithValue("fp", (object?)row.RequestFingerprint ?? DBNull.Value);
                if (await q.ExecuteNonQueryAsync(ct) != 1) return false;
            }
            catch (PostgresException e) when (e.SqlState is PostgresErrorCodes.RaiseException or PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation)
            {
                throw new ReservationRuleViolationException(RuleOf(e));
            }
            Audits.Add(audit);
            return true;
        }
    }

    public async Task<StockReservation?> GetAsync(Guid id, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {Columns} FROM {R.Table} WHERE {R.Id} = @id", conn);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Read(r) : null;
    }

    public async Task<AvailableStockView> ReadAvailableAsync(Guid itemId, Guid warehouseId, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        // ONE statement: on-hand and the active sum are evaluated at the same transaction instant and snapshot
        await using var q = new NpgsqlCommand(
            $"SELECT coalesce((SELECT p.{PO.Quantity} FROM {PO.Table} p WHERE p.{PO.ItemId} = @i AND p.{PO.WarehouseId} = @w), 0), " +
            $"coalesce((SELECT sum(x.{R.Quantity}) FROM {R.Table} x WHERE x.{R.ItemId} = @i AND x.{R.WarehouseId} = @w AND x.{R.Status} = 0 AND x.{R.ExpiresAtUtc} > transaction_timestamp()), 0)", conn);
        q.Parameters.AddWithValue("i", itemId); q.Parameters.AddWithValue("w", warehouseId);
        await using var r = await q.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        var onHand = r.GetDecimal(0); var reserved = r.GetDecimal(1);
        return new AvailableStockView(itemId, warehouseId, onHand, reserved, onHand - reserved);
    }

    public async Task<ReservationPage> ListAsync(IReadOnlyCollection<Guid> visibleWarehouses, Guid? itemId, Guid? warehouseId, bool activeOnly, int offset, int limit, CancellationToken ct)
    {
        var scope = warehouseId is { } w ? (visibleWarehouses.Contains(w) ? [w] : Array.Empty<Guid>()) : visibleWarehouses.ToArray();
        if (scope.Length == 0) return new ReservationPage([], 0);   // out of scope = the same empty page as a permitted empty one
        await using var conn = await resolver.OpenAsync(companyId, ct);
        // scope, item and active filters are ONE predicate applied before the total and the paging; the total row always exists (LEFT JOIN), even for an empty page
        var filter = $"{R.WarehouseId} = ANY(@whs) AND (@item::uuid IS NULL OR {R.ItemId} = @item){(activeOnly ? $" AND {SqlReservedStockReader.ActivePredicate}" : "")}";
        await using var q = new NpgsqlCommand(
            $"WITH f AS (SELECT {Columns} FROM {R.Table} WHERE {filter}), c AS (SELECT count(*) AS n FROM f) " +
            $"SELECT c.n, p.* FROM c LEFT JOIN (SELECT * FROM f ORDER BY {R.CreatedAtUtc} DESC, {R.Id} OFFSET @o LIMIT @l) p ON true ORDER BY p.{R.CreatedAtUtc} DESC, p.{R.Id}", conn);
        q.Parameters.AddWithValue("whs", scope); q.Parameters.Add(new NpgsqlParameter("item", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)itemId ?? DBNull.Value });
        q.Parameters.AddWithValue("o", Math.Max(0, offset)); q.Parameters.AddWithValue("l", Math.Max(0, limit));
        await using var r = await q.ExecuteReaderAsync(ct);
        long total = 0; var items = new List<StockReservation>();
        while (await r.ReadAsync(ct))
        {
            total = r.GetInt64(0);
            if (!r.IsDBNull(1)) items.Add(Read(r, 1));
        }
        return new ReservationPage(items, total);
    }

    public async Task<StockReservation?> ReleaseIfActiveAsync(Guid id, Guid actor, string reason, ReservationAuditEntry audit, CancellationToken ct)
    {
        try
        {
            return await transactions.ExecuteAsync(companyId, async w =>
            {
                StockReservation? released = null;
                await using (var q = new NpgsqlCommand(
                    $"UPDATE {R.Table} SET {R.Status} = 1, {R.ReleaseKind} = 1, {R.ReleasedBy} = @by, {R.ReleasedAtUtc} = transaction_timestamp(), {R.ReleaseReason} = @reason, {R.Revision} = {R.Revision} + 1 WHERE {R.Id} = @id AND {R.Status} = 0 RETURNING {Columns}",
                    w.Connection, w.Transaction))
                {
                    q.Parameters.AddWithValue("by", actor); q.Parameters.AddWithValue("reason", reason); q.Parameters.AddWithValue("id", id);
                    await using var r = await q.ExecuteReaderAsync(ct);
                    if (await r.ReadAsync(ct)) released = Read(r);
                }
                if (released is null) throw new NothingWritten<StockReservation?>(null);
                await w.AppendAuditAsync(ToEvent(audit), ct);   // state and audit commit or roll back together
                return released;
            }, ct);
        }
        catch (NothingWritten<StockReservation?>) { return null; }
        catch (PostgresException e) when (e.SqlState is PostgresErrorCodes.RaiseException or PostgresErrorCodes.CheckViolation) { throw new ReservationRuleViolationException(RuleOf(e)); }
    }

    public async Task<StockReservation?> MarkExpiredIfDueAsync(Guid id, CancellationToken ct)
    {
        // expiry is derived state: no audit event number exists for it (1134-1137 unchanged), so this is a plain transaction; the database clock decides and the 0078 trigger repeats the rule
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            await using var q = new NpgsqlCommand(
                $"UPDATE {R.Table} SET {R.Status} = 2, {R.ReleasedAtUtc} = transaction_timestamp(), {R.Revision} = {R.Revision} + 1 WHERE {R.Id} = @id AND {R.Status} = 0 AND {R.ExpiresAtUtc} <= transaction_timestamp() RETURNING {Columns}", conn, tx);
            q.Parameters.AddWithValue("id", id);
            StockReservation? row;
            await using (var r = await q.ExecuteReaderAsync(ct)) row = await r.ReadAsync(ct) ? Read(r) : null;
            await tx.CommitAsync(ct);
            return row;
        }
        catch (PostgresException e) when (e.SqlState is PostgresErrorCodes.RaiseException or PostgresErrorCodes.CheckViolation) { throw new ReservationRuleViolationException(RuleOf(e)); }
    }
}
