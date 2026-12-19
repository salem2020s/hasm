using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Npgsql;

namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>
/// Source of the facts of a MANDATORY reversal (design section 2: an explicit code allow-list of mandatory reversals). The company 0079 candidate says nothing about it (the reversal reference is only TEXT 1..200), so the SQL store does
/// not invent it: the facts and the on-hand quantity after the reversal come from this port. DOCUMENTED GAP (docs/review-records/resv-resolution-sqlstore-report-2026-12-15.md, G-1/G-2): no implementation exists; the default
/// <see cref="UnavailableMandatoryReversalSource"/> returns null (unknown), so every request and approval is refused fail closed as <c>reversal_not_found</c>.
/// </summary>
public interface IMandatoryReversalSource
{
    /// <summary>Item, warehouse and author of the allow-listed mandatory reversal, or null (unknown, outside the company, or not on the allow-list). Runs on the unit's connection and transaction.</summary>
    Task<ReversalFacts?> FindAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string reversalRef, CancellationToken ct);
    /// <summary>On-hand quantity of the position AFTER the reversal would post, or null when it cannot be determined.</summary>
    Task<decimal?> OnHandAfterAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string reversalRef, ReversalFacts facts, CancellationToken ct);
}

/// <summary>Fail-closed default: no reversal is known.</summary>
public sealed class UnavailableMandatoryReversalSource : IMandatoryReversalSource
{
    public Task<ReversalFacts?> FindAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string reversalRef, CancellationToken ct) => Task.FromResult<ReversalFacts?>(null);
    public Task<decimal?> OnHandAfterAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string reversalRef, ReversalFacts facts, CancellationToken ct) => Task.FromResult<decimal?>(null);
}

public enum ResolutionStoreFailure { Duplicate, Stale, ForeignKey, CheckViolation, Retryable, Privilege, SchemaAbsent, GuardRefused, SourceUnavailable, Unknown }

/// <summary>A store failure the service does not map: it propagates, the unit of work rolls back, nothing persists (fail closed).</summary>
public sealed class ReservationResolutionStoreException(ResolutionStoreFailure failure, string message) : Exception(message)
{
    public ResolutionStoreFailure Failure { get; } = failure;
}

/// <summary>Pure mapping of a PostgreSQL error to a fail-closed outcome (unit-testable without a database).</summary>
internal static class ResolutionSqlErrors
{
    public static ResolutionStoreFailure Map(string? sqlState, string? message) => sqlState switch
    {
        PostgresErrorCodes.UniqueViolation => ResolutionStoreFailure.Duplicate,
        PostgresErrorCodes.ForeignKeyViolation => ResolutionStoreFailure.ForeignKey,
        PostgresErrorCodes.CheckViolation => ResolutionStoreFailure.CheckViolation,
        PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected => ResolutionStoreFailure.Retryable,
        PostgresErrorCodes.InsufficientPrivilege => ResolutionStoreFailure.Privilege,
        PostgresErrorCodes.UndefinedTable => ResolutionStoreFailure.SchemaAbsent,
        // RAISE EXCEPTION of the 0079 guard functions: the stale check is named in the message (resolution_stale); every other guard refusal is a guard refusal
        PostgresErrorCodes.RaiseException => message is not null && message.Contains("(resolution_stale", StringComparison.Ordinal) ? ResolutionStoreFailure.Stale : ResolutionStoreFailure.GuardRefused,
        _ => ResolutionStoreFailure.Unknown,
    };
}

/// <summary>
/// ONE statement text per operation, physical names of the FINAL CANDIDATE company 0079 (opaque; they move to <c>CompanySchema</c> when the migration is merged, as <see cref="SqlReservedStockReader"/>). Every value is a parameter; the only
/// literals are the status numbers derived from the enums and the database clock <c>transaction_timestamp()</c> (chain review L-2: no timestamp is ever supplied by a caller).
/// </summary>
internal static class ReservationResolutionSql
{
    // request table (t_fe5696fa)
    internal const string RqTable = "t_fe5696fa", RqId = "c_61229849", RqItem = "c_c86cfb93", RqWarehouse = "c_7f59f9cc", RqRef = "c_29996c04", RqShortfall = "c_4c88857e", RqReason = "c_7e3222ba", RqBy = "c_1b6c1dee", RqAt = "c_c5c4fa44";
    // approval table (t_1006366a)
    internal const string ApTable = "t_1006366a", ApId = "c_96da1fa5", ApRequest = "c_eb02e612", ApBy = "c_622c20c8", ApAt = "c_b64147e7";
    // selected reservations of a request (t_bb064b99)
    internal const string ItTable = "t_bb064b99", ItRequest = "c_a2a5166d", ItReservation = "c_5718ef08", ItRevision = "c_e9156dd4";
    // reservation columns beyond SqlReservedStockReader's
    internal const string RsPurpose = "c_721c2835", RsReason = "c_0e382915", RsKey = "c_b0c57dd1", RsFingerprint = "c_573dacb3", RsCreatedBy = "c_75626d8c", RsCreatedAt = "c_47a14ac6", RsReleasedBy = "c_1f07ec52",
        RsReleasedAt = "c_639a3d1d", RsReleaseKind = "c_d186c153", RsReleaseReason = "c_0eaee2af", RsResolutionRef = "c_2da65358", RsRevision = "c_9ca283f4";
    internal const int Active = (int)ReservationStatus.Active, Released = (int)ReservationStatus.Released, ReleaseKindResolution = 2;

    private const string R = SqlReservedStockReader.Table;

    internal const string Now = "SELECT transaction_timestamp()";

    /// <summary>Lock order contract 6.4: the position row first (through the costing engine's helper), then these rows in ascending id order.</summary>
    internal static readonly string LockReservations =
        $"SELECT {SqlReservedStockReader.Id}, {SqlReservedStockReader.Item}, {SqlReservedStockReader.Warehouse}, {SqlReservedStockReader.Quantity}, {SqlReservedStockReader.Status}, {RsPurpose}, {RsReason}, {RsCreatedBy}, {RsCreatedAt}, {SqlReservedStockReader.Expires}, " +
        $"{RsReleasedBy}, {RsReleasedAt}, {RsReleaseReason}, {RsKey}, {RsFingerprint}, {RsRevision} FROM {R} WHERE {SqlReservedStockReader.Item} = @i AND {SqlReservedStockReader.Warehouse} = @w AND {SqlReservedStockReader.Id} = ANY(@ids) ORDER BY {SqlReservedStockReader.Id} FOR UPDATE";

    internal static readonly string ActiveSum = $"SELECT coalesce(sum({SqlReservedStockReader.Quantity}), 0) FROM {R} WHERE {SqlReservedStockReader.Item} = @i AND {SqlReservedStockReader.Warehouse} = @w AND {SqlReservedStockReader.ActivePredicate}";   // the ONE shared active predicate of the reservations backend (also used by the Q-R8 posting guard)

    internal static readonly string PendingExists = $"SELECT EXISTS (SELECT 1 FROM {RqTable} r WHERE r.{RqRef} = @ref AND NOT EXISTS (SELECT 1 FROM {ApTable} a WHERE a.{ApRequest} = r.{RqId}))";

    internal static readonly string ReadResolution =
        $"SELECT r.{RqId}, r.{RqRef}, r.{RqItem}, r.{RqWarehouse}, r.{RqShortfall}, r.{RqReason}, r.{RqBy}, r.{RqAt}, a.{ApId}, a.{ApBy}, a.{ApAt} FROM {RqTable} r LEFT JOIN {ApTable} a ON a.{ApRequest} = r.{RqId} WHERE r.{RqId} = @id";

    internal static readonly string ReadSelected =
        $"SELECT x.{ItReservation}, x.{ItRevision}, s.{SqlReservedStockReader.Quantity} FROM {ItTable} x JOIN {R} s ON s.{SqlReservedStockReader.Id} = x.{ItReservation} WHERE x.{ItRequest} = @id ORDER BY x.{ItReservation}";

    internal static readonly string InsertRequest =
        $"INSERT INTO {RqTable} ({RqId}, {RqItem}, {RqWarehouse}, {RqRef}, {RqShortfall}, {RqReason}, {RqBy}, {RqAt}) VALUES (@id, @i, @w, @ref, @shortfall, @reason, @by, transaction_timestamp())";

    internal static readonly string InsertSelected = $"INSERT INTO {ItTable} ({ItRequest}, {ItReservation}, {ItRevision}) VALUES (@req, @res, @rev)";

    /// <summary>Insert-only approval, unique per request; zero rows (conflict on the request) = false. Time is the database transaction time (0079 refuses anything else).</summary>
    internal static readonly string InsertApproval =
        $"INSERT INTO {ApTable} ({ApId}, {ApRequest}, {ApBy}, {ApAt}) VALUES (@id, @req, @by, transaction_timestamp()) ON CONFLICT ({ApRequest}) DO NOTHING";

    /// <summary>Release through the 0079 release-kind-2 path: compare-and-set on status and revision, resolution_ref = the APPROVAL id, instant = the database clock.</summary>
    internal static readonly string Release =
        $"UPDATE {R} SET {SqlReservedStockReader.Status} = {Released}, {RsReleaseKind} = {ReleaseKindResolution}, {RsResolutionRef} = @approval, {RsReleasedBy} = @by, {RsReleasedAt} = transaction_timestamp(), {RsReleaseReason} = @reason, {RsRevision} = {RsRevision} + 1 " +
        $"WHERE {SqlReservedStockReader.Id} = @id AND {SqlReservedStockReader.Status} = {Active} AND {RsRevision} = @rev";
}

/// <summary>
/// PostgreSQL adapter of <see cref="IReservationResolutionStore"/> (INERT: no DI registration, no route, gate default OFF; the 0079 tables do not exist until the migration is authorized, so every call fails closed with <c>SchemaAbsent</c>).
/// One store per company (the port carries no company id; a wiring factory builds it). Each <see cref="WithPositionLockAsync{T}"/> is a NEW company audited transaction (READ COMMITTED: after the lock every read must see committed rows, so
/// REPEATABLE READ would only add serialization failures): the engine's position lock (warehouse, then item, creating the position when absent), then the reservation rows by ascending id; audit events are BUFFERED and appended last (the audit
/// stream lock must be the last lock of the transaction), the commit happens on normal return and any exception rolls back everything. When the work wrote nothing (a refusal result) the transaction is rolled back instead of committed.
/// </summary>
public sealed class SqlReservationResolutionStore(Guid companyId, CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, InventoryCostingService costing, IMandatoryReversalSource? source = null) : IReservationResolutionStore
{
    /// <summary>The company this store is bound to. WIRING REQUIREMENT (review L-4): the factory builds the store from the SAME authenticated company id the service receives as its <c>company</c> argument; the service's access check and this binding are not cross-checked otherwise.</summary>
    public Guid CompanyId => companyId;

    private readonly IMandatoryReversalSource _source = source ?? new UnavailableMandatoryReversalSource();

    private sealed class NothingWritten<T>(T result) : Exception { public T Result { get; } = result; }

    public async Task<ReversalFacts?> FindReversalAsync(string reversalRef, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await _source.FindAsync(conn, null, reversalRef, ct);
    }

    public async Task<ReservationResolution?> FindResolutionAsync(Guid id, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await ReadResolutionAsync(conn, null, id, ct);
    }

    public async Task<T> WithPositionLockAsync<T>(Guid itemId, Guid warehouseId, Func<IReservationResolutionUnit, Task<T>> work, CancellationToken ct)
    {
        try
        {
            return await transactions.ExecuteAsync(companyId, async w =>
            {
                await costing.LockPositionsInWorkAsync(w, [(itemId, warehouseId)], ct);        // the engine's own lock, warehouse then item
                var unit = new Unit(w, itemId, warehouseId, _source);
                await unit.StartAsync(ct);
                var result = await work(unit);
                if (unit.Audits.Count == 0)
                {
                    throw new NothingWritten<T>(result);                                           // a refusal: roll back (nothing to commit, the audited transaction needs an event)
                }
                foreach (var a in unit.Audits) await w.AppendAuditAsync(ToEvent(a), ct);        // the audit stream lock is the LAST lock
                return result;
            }, ct);
        }
        catch (NothingWritten<T> n) { return n.Result; }
    }

    internal static AuditEventData ToEvent(ReservationAuditEntry a)
    {
        var detail = a.Detail.Length > AuditEventData.MaxDetailLength ? a.Detail[..AuditEventData.MaxDetailLength] : a.Detail;
        return new AuditEventData(a.EventType, ActorUserId: a.ActorUserId, SubjectId: a.SubjectId, Detail: detail);
    }

    internal static async Task<ReservationResolution?> ReadResolutionAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, CancellationToken ct)
    {
        Guid reqId, item, wh, by; string rref, reason; decimal shortfall; DateTimeOffset at; Guid? apId; Guid? apBy; DateTimeOffset? apAt;
        await using (var q = new NpgsqlCommand(ReservationResolutionSql.ReadResolution, conn, tx))
        {
            q.Parameters.AddWithValue("id", id);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            reqId = r.GetGuid(0); rref = r.GetString(1); item = r.GetGuid(2); wh = r.GetGuid(3); shortfall = r.GetDecimal(4); reason = r.GetString(5); by = r.GetGuid(6); at = r.GetFieldValue<DateTimeOffset>(7);
            apId = r.IsDBNull(8) ? null : r.GetGuid(8); apBy = r.IsDBNull(9) ? null : r.GetGuid(9); apAt = r.IsDBNull(10) ? null : r.GetFieldValue<DateTimeOffset>(10);
        }
        var selected = new List<SelectedReservation>();
        await using (var q = new NpgsqlCommand(ReservationResolutionSql.ReadSelected, conn, tx))
        {
            q.Parameters.AddWithValue("id", id);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) selected.Add(new SelectedReservation(r.GetGuid(0), r.GetInt64(1), r.GetDecimal(2)));
        }
        return new ReservationResolution(reqId, rref, item, wh, selected, shortfall, reason, by, at, apId, apBy, apAt);
    }

    private sealed class Unit(CompanyAuditedWork w, Guid item, Guid warehouse, IMandatoryReversalSource source) : IReservationResolutionUnit
    {
        public List<ReservationAuditEntry> Audits { get; } = [];
        public DateTimeOffset NowUtc { get; private set; }

        public async Task StartAsync(CancellationToken ct)
        {
            await using var q = new NpgsqlCommand(ReservationResolutionSql.Now, w.Connection, w.Transaction);
            await using var r = await q.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            NowUtc = r.GetFieldValue<DateTimeOffset>(0);                     // the database transaction instant, never an application clock
        }

        private NpgsqlCommand Cmd(string sql) => new(sql, w.Connection, w.Transaction);

        public Task<ReversalFacts?> GetReversalAsync(string reversalRef, CancellationToken ct) => source.FindAsync(w.Connection, w.Transaction, reversalRef, ct);

        public async Task<decimal> ShortfallAsync(string reversalRef, CancellationToken ct)
        {
            var facts = await source.FindAsync(w.Connection, w.Transaction, reversalRef, ct);
            if (facts is null || facts.ItemId != item || facts.WarehouseId != warehouse) return 0m;                       // unknown reversal: no conflict, the caller refuses
            var after = await source.OnHandAfterAsync(w.Connection, w.Transaction, reversalRef, facts, ct)
                ?? throw new ReservationResolutionStoreException(ResolutionStoreFailure.SourceUnavailable, "the on-hand quantity after the reversal is unknown");
            await using var q = Cmd(ReservationResolutionSql.ActiveSum);
            q.Parameters.AddWithValue("i", item); q.Parameters.AddWithValue("w", warehouse);
            return (decimal)(await q.ExecuteScalarAsync(ct))! - after;
        }

        public async Task<IReadOnlyList<StockReservation>> LockReservationsAsync(IReadOnlyList<Guid> idsAscending, CancellationToken ct)
        {
            var rows = new List<StockReservation>();
            await using var q = Cmd(ReservationResolutionSql.LockReservations);
            q.Parameters.AddWithValue("i", item); q.Parameters.AddWithValue("w", warehouse); q.Parameters.AddWithValue("ids", idsAscending.ToArray());
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                rows.Add(new StockReservation(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetDecimal(3), (ReservationStatus)r.GetInt16(4), r.IsDBNull(5) ? null : r.GetString(5), r.GetString(6), r.GetGuid(7), r.GetFieldValue<DateTimeOffset>(8),
                    r.GetFieldValue<DateTimeOffset>(9), r.IsDBNull(10) ? null : r.GetGuid(10), r.IsDBNull(11) ? null : r.GetFieldValue<DateTimeOffset>(11), r.IsDBNull(12) ? null : r.GetString(12), r.IsDBNull(13) ? null : r.GetString(13),
                    r.IsDBNull(14) ? null : r.GetString(14), r.GetInt64(15)));
            return rows;
        }

        public Task<ReservationResolution?> GetResolutionAsync(Guid id, CancellationToken ct) => ReadResolutionAsync(w.Connection, w.Transaction, id, ct);

        public async Task<bool> PendingRequestExistsAsync(string reversalRef, CancellationToken ct)
        {
            await using var q = Cmd(ReservationResolutionSql.PendingExists);
            q.Parameters.AddWithValue("ref", reversalRef);
            return (bool)(await q.ExecuteScalarAsync(ct))!;
        }

        public async Task InsertRequestAsync(ReservationResolution request, ReservationAuditEntry audit, CancellationToken ct)
        {
            if (audit.ActorUserId != request.RequestedBy) throw new InvalidOperationException("the audit actor is the requester");
            await Guarded(async () =>
            {
                await using (var q = Cmd(ReservationResolutionSql.InsertRequest))
                {
                    q.Parameters.AddWithValue("id", request.Id); q.Parameters.AddWithValue("i", request.ItemId); q.Parameters.AddWithValue("w", request.WarehouseId); q.Parameters.AddWithValue("ref", request.ReversalRef);
                    q.Parameters.AddWithValue("shortfall", request.ShortfallAtSelection); q.Parameters.AddWithValue("reason", request.Reason); q.Parameters.AddWithValue("by", request.RequestedBy);
                    await q.ExecuteNonQueryAsync(ct);
                }
                foreach (var s in request.Selected.OrderBy(x => x.ReservationId))            // the frozen set, in the request's own transaction (0079 refuses any other)
                {
                    await using var q = Cmd(ReservationResolutionSql.InsertSelected);
                    q.Parameters.AddWithValue("req", request.Id); q.Parameters.AddWithValue("res", s.ReservationId); q.Parameters.AddWithValue("rev", s.Revision);
                    await q.ExecuteNonQueryAsync(ct);
                }
                return true;
            });
            Audits.Add(audit);
        }

        public async Task<bool> InsertApprovalAsync(Guid requestId, Guid approvalId, Guid approver, ReservationAuditEntry audit, CancellationToken ct)
        {
            if (audit.ActorUserId != approver) throw new InvalidOperationException("the audit actor is the approver");
            var rows = await Guarded(async () =>
            {
                await using var q = Cmd(ReservationResolutionSql.InsertApproval);
                q.Parameters.AddWithValue("id", approvalId); q.Parameters.AddWithValue("req", requestId); q.Parameters.AddWithValue("by", approver);
                return await q.ExecuteNonQueryAsync(ct);
            }, duplicate: 0);
            if (rows == 0) return false;
            Audits.Add(audit);
            return true;
        }

        public async Task<bool> ReleaseForResolutionAsync(Guid reservationId, long expectedRevision, Guid approvalId, Guid actor, string reason, ReservationAuditEntry audit, CancellationToken ct)
        {
            if (audit.ActorUserId != actor) throw new InvalidOperationException("the audit actor is the releaser");
            var rows = await Guarded(async () =>
            {
                await using var q = Cmd(ReservationResolutionSql.Release);
                q.Parameters.AddWithValue("approval", approvalId); q.Parameters.AddWithValue("by", actor); q.Parameters.AddWithValue("reason", reason); q.Parameters.AddWithValue("id", reservationId); q.Parameters.AddWithValue("rev", expectedRevision);
                return await q.ExecuteNonQueryAsync(ct);
            }, duplicate: 0, stale: 0);
            if (rows == 0) return false;
            Audits.Add(audit);
            return true;
        }

        /// <summary>Runs one statement group; a unique conflict or the 0079 stale refusal gives the supplied "lost" value (when the caller allows it), every other database error becomes a typed, fail-closed store exception.</summary>
        private static async Task<T> Guarded<T>(Func<Task<T>> body, T? duplicate = default, T? stale = default) where T : struct
        {
            try { return await body(); }
            catch (PostgresException e)
            {
                var f = ResolutionSqlErrors.Map(e.SqlState, e.MessageText);
                if (f == ResolutionStoreFailure.Duplicate && duplicate is { } d) return d;
                if (f == ResolutionStoreFailure.Stale && stale is { } s) return s;
                throw new ReservationResolutionStoreException(f, $"{f} sqlstate={e.SqlState}");
            }
        }
    }
}
