using Hasm.Infrastructure.CompanyDatabase;
using System.Numerics;
using Npgsql;
using EM = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochMember;
using EL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochEntryLineage;
using EN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using LY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostLayer;

namespace Hasm.Infrastructure.Costing;

public sealed partial class InventoryCostingService
{
    /// <summary>
    /// The guarded entry writer (slice E2a; E2b's storno and rebook writers sit on it, no caller exists yet): appends ONE cost entry of an epoch member operation to a position, moves the position (the last date with
    /// <c>GREATEST</c>) and returns the entry id. The scope must belong to this unit of work; a back-dated date is accepted only when the database condition of <see cref="EpochWriteScope.IsMemberOfThisExecutionAsync"/> holds.
    /// Moving-average positions only: the FIFO layer and consumption writes are slice E2b, so a FIFO position is refused (fail closed) rather than half-written.
    /// </summary>
    internal async Task<long> AppendEpochEntryAsync(CompanyAuditedWork work, EpochWriteScope scope, Guid operationId, Guid itemId, Guid warehouseId, CostEntryKind kind, int direction, DateOnly date, decimal quantity, decimal amount, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.RequireTransaction(work);
        if (direction is not (1 or -1)) throw new CostingException("invalid_lines");
        var cx = await BeginAsync(work, ct);
        cx.Scope = scope;
        await LockPositionsAsync(cx, [(itemId, warehouseId)], false, ct);
        var pos = cx.Positions[(itemId, warehouseId)];
        if (pos.Method != CostMethod.MovingAverage) throw new CostingException("epoch_position_method_unsupported", $"{itemId}/{warehouseId}");
        var item = await ItemAsync(cx, itemId, true, false, ct);
        return await AppendEntryAsync(cx, operationId, pos, kind, direction, date, Quantity(quantity, item), Amount(amount, cx.MoneyDecimals), null, ct);
    }

    // ================================================================================================================ slice E2b: the storno and rebook writers and the event member hook (no caller exists yet)

    /// <summary>
    /// Slice E2b, change 3 of the executor plan: the plan-scoped member row of the EVENT operation, inserted right after the operation row and before its entries, ONLY when the request carries an <see cref="EpochWriteScope"/>
    /// (set by <c>PostInWorkAsync</c> for the executor's own event posting). The scope must belong to this unit of work; the member row is then what the database condition of the engine barrier re-reads for every entry.
    /// With no scope (every ordinary request) nothing runs here.
    /// </summary>
    private async Task EpochEventMemberAsync(Context cx, EpochWriteScope? scope, Guid operationId, CancellationToken ct)
    {
        if (scope is null) return;
        scope.RequireTransaction(cx.Work);
        await using (var ins = new NpgsqlCommand($"INSERT INTO {EM.Table} ({EM.OperationId}, {EM.ExecutionId}, {EM.Role}, {EM.OriginalOperationId}) VALUES (@o, @x, @r, NULL)", cx.Work.Connection, cx.Work.Transaction))
        {
            ins.Parameters.AddWithValue("o", operationId); ins.Parameters.AddWithValue("x", scope.ExecutionId); ins.Parameters.AddWithValue("r", (short)EpochRole.Event);
            await ins.ExecuteNonQueryAsync(ct);
        }
        cx.Scope = scope;
    }

    /// <summary>The layers of an item with their deterministic keys (position, creating entry sequence, ordinal in creation order), the keys the derived content names them by.</summary>
    private static async Task<Dictionary<(Guid Warehouse, long EntrySequence, int Ordinal), Guid>> EpochLayerIdsAsync(CompanyAuditedWork work, Guid itemId, CancellationToken ct)
    {
        var map = new Dictionary<(Guid Warehouse, long EntrySequence, int Ordinal), Guid>(); var ordinal = new Dictionary<(Guid, long), int>();
        await using var q = new NpgsqlCommand($"SELECT l.{LY.Id}, l.{LY.WarehouseId}, e.{EN.Seq} FROM {LY.Table} l JOIN {EN.Table} e ON e.{EN.Id} = l.{LY.EntryId} WHERE l.{LY.ItemId} = @i ORDER BY l.{LY.WarehouseId}, e.{EN.Seq}, l.{LY.Seq}", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("i", itemId);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var k = (r.GetGuid(1), r.GetInt64(2)); ordinal[k] = ordinal.TryGetValue(k, out var o) ? o + 1 : 0;
            map[(k.Item1, k.Item2, ordinal[k])] = r.GetGuid(0);
        }
        return map;
    }

    /// <summary>
    /// Slice E2b: writes ONE storno or rebook operation of a replay epoch exactly as the derived plan says (design 3.2 and 5; executor plan E2b): the operation row (key, source type and creator as the T2 O line states them),
    /// then its <c>EpochMember</c> row, then every entry in plan order with the FIFO layer and consumption rows of <paramref name="content"/> (the content entries of THIS operation). A storno carries the entry-level link to its
    /// original; a rebook none. The event is NOT written here: the executor's own event posting does that through <c>PostInWorkAsync</c> (the member hook). Every entry is checked against the plan before the next one (sequence,
    /// running quantity and value, the arrival rank of a created layer), so a plan that disagrees with the live position fails closed (<c>epoch_schedule_inconsistent</c>) and the caller's transaction rolls back. Returns the id
    /// of every entry, in plan order. No caller exists yet: the unforgeable <see cref="EpochWriteScope"/> and the per-entry database condition guard every back-dated entry. (The signature takes plain plan data only, so that the
    /// pure derivation types stay unreferenced by the engine, the reachability pin of slice E1.)
    /// </summary>
    internal async Task<IReadOnlyList<long>> WriteEpochOperationAsync(CompanyAuditedWork work, EpochWriteScope scope, Guid itemId, EpochOperationPlan op, IReadOnlyList<EpochEntryContent> content, string key, string sourceType, Guid createdBy, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scope); ArgumentNullException.ThrowIfNull(op); ArgumentNullException.ThrowIfNull(content); ArgumentNullException.ThrowIfNull(sourceType);
        scope.RequireTransaction(work);
        if (op.Role == EpochRole.Event) throw new CostingException("epoch_event_written_by_posting");
        if (op.OriginalOperationId is null || createdBy == Guid.Empty || string.IsNullOrWhiteSpace(sourceType) || op.Entries.IsDefaultOrEmpty || content.Select(x => x.Operation).Distinct().Count() > 1) throw new CostingException("epoch_schedule_inconsistent");
        ValidateKey(key);
        // the content must describe exactly the entries of the plan (one content entry per plan entry, no duplicate, no extra) and agree with each entry, before anything is written
        if (content.Count != op.Entries.Length || content.Select(x => x.Entry).Distinct().Count() != content.Count || content.Any(x => x.Entry < 0 || x.Entry >= op.Entries.Length)) throw new CostingException("epoch_schedule_inconsistent");
        foreach (var x in content)
        {
            var e = op.Entries[x.Entry];
            if (x.Sequence != e.Sequence || x.WarehouseId != e.WarehouseId || x.OriginalEntryId != e.OriginalEntryId) throw new CostingException("epoch_schedule_inconsistent");
            if (!x.Consumptions.IsEmpty && (x.Consumptions.Sum(u => u.Quantity) != e.Quantity || x.Consumptions.Sum(u => u.Amount) != e.Amount)) throw new CostingException("epoch_schedule_inconsistent");      // FIFO: what an entry takes from or gives back to layers is exactly its quantity and amount
            if (!x.Layers.IsEmpty && (x.Layers.Sum(l => l.Quantity) != e.Quantity || x.Layers.Sum(l => l.Amount) != e.Amount)) throw new CostingException("epoch_schedule_inconsistent");               // and the layers it creates add up to them
        }
        var cx = await BeginAsync(work, ct);
        cx.Scope = scope;
        await LockPositionsAsync(cx, op.Entries.Select(e => (itemId, e.WarehouseId)), false, ct);
        var operationId = await InsertOperationAsync(cx, key, op.Kind, Hash("epoch|" + key), new CostingSource(sourceType, null), op.Date, createdBy, null, ct);
        await using (var ins = new NpgsqlCommand($"INSERT INTO {EM.Table} ({EM.OperationId}, {EM.ExecutionId}, {EM.Role}, {EM.OriginalOperationId}) VALUES (@o, @x, @r, @g)", work.Connection, work.Transaction))
        {
            ins.Parameters.AddWithValue("o", operationId); ins.Parameters.AddWithValue("x", scope.ExecutionId); ins.Parameters.AddWithValue("r", (short)op.Role); ins.Parameters.AddWithValue("g", op.OriginalOperationId!.Value);
            await ins.ExecuteNonQueryAsync(ct);
        }
        var written = new List<long>();
        for (var n = 0; n < op.Entries.Length; n++)
        {
            var e = op.Entries[n];
            var c = content.Single(x => x.Entry == n);
            var pos = cx.Positions[(itemId, e.WarehouseId)];
            if (pos.LastSeq + 1 != e.Sequence || c.Sequence != e.Sequence || c.WarehouseId != e.WarehouseId) throw new CostingException("epoch_schedule_inconsistent");
            if (pos.Method != CostMethod.Fifo && (!c.Consumptions.IsEmpty || !c.Layers.IsEmpty)) throw new CostingException("epoch_schedule_inconsistent");
            var entryId = await AppendEntryAsync(cx, operationId, pos, e.Kind, e.Direction, e.Date, CostingMath.ToUnits(e.Quantity, CostingMath.QuantityScale), CostingMath.ToUnits(e.Amount, CostingMath.AmountScale), op.Role == EpochRole.Storno ? e.OriginalEntryId : null, ct);
            var after = cx.Positions[(itemId, e.WarehouseId)];
            if (Q(after.Quantity) != e.QuantityAfter || M(after.Value) != e.ValueAfter) throw new CostingException("epoch_schedule_inconsistent");
            if (pos.Method == CostMethod.Fifo && (!c.Consumptions.IsEmpty || !c.Layers.IsEmpty))
            {
                var ids = await EpochLayerIdsAsync(work, itemId, ct);
                foreach (var u in c.Consumptions)
                {
                    if (!ids.TryGetValue((u.Layer.WarehouseId, u.Layer.EntrySequence, u.Layer.Ordinal), out var layerId)) throw new CostingException("epoch_schedule_inconsistent");
                    BigInteger q = CostingMath.ToUnits(u.Quantity, CostingMath.QuantityScale), a = CostingMath.ToUnits(u.Amount, CostingMath.AmountScale);
                    await AdjustLayerAsync(cx, layerId, u.Restores ? q : -q, u.Restores ? a : -a, ct);
                    await AddConsumptionAsync(cx, entryId, layerId, q, a, u.Restores, ct);
                }
                foreach (var l in c.Layers)
                {
                    Guid? source = null;
                    if (l.Source is { } sk) source = ids.TryGetValue((sk.WarehouseId, sk.EntrySequence, sk.Ordinal), out var sid) ? sid : throw new CostingException("epoch_schedule_inconsistent");
                    var layerId = await InsertLayerAsync(cx, after, entryId, CostingMath.ToUnits(l.Quantity, CostingMath.QuantityScale), CostingMath.ToUnits(l.Amount, CostingMath.AmountScale), source, ct);
                    await using var rank = new NpgsqlCommand($"SELECT {LY.Seq} FROM {LY.Table} WHERE {LY.Id} = @id", work.Connection, work.Transaction);
                    rank.Parameters.AddWithValue("id", layerId);
                    if ((long)(await rank.ExecuteScalarAsync(ct))! != l.ArrivalRank) throw new CostingException("epoch_schedule_inconsistent");
                    ids[(l.Key.WarehouseId, l.Key.EntrySequence, l.Key.Ordinal)] = layerId;
                }
            }
            written.Add(entryId);
        }
        return written;
    }

    /// <summary>
    /// Q-R7 end-of-plan check (review M-2): after the executor's verification and before the plan is marked executed, every touched position (the locks are held; they are taken again idempotently) must still cover its active
    /// reservations, else <c>stock_reserved</c> (naming the reservations) and the whole plan rolls back. Skipped per entry inside the epoch because storno dips are not the final state. No-op while the reservations table is absent.
    /// </summary>
    internal async Task EnsureReservationsCoveredAsync(CompanyAuditedWork work, EpochWriteScope scope, Guid itemId, IEnumerable<Guid> warehouseIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scope); ArgumentNullException.ThrowIfNull(warehouseIds);
        scope.RequireTransaction(work);
        var cx = await BeginAsync(work, ct);
        var wanted = warehouseIds.Distinct().Select(w => (itemId, w)).ToList();
        await LockPositionsAsync(cx, wanted, false, ct);
        foreach (var (item, wh) in wanted.OrderBy(x => x.w).ThenBy(x => x.itemId))
            await ReservationPostingRule.EnsureCoveredAsync(reserved, work, item, wh, Q(cx.Positions[(item, wh)].Quantity), ct);
    }

    /// <summary>Slice E2b: the entry-level lineage rows of an epoch (original entry, its storno entry, its rebook entry, the execution), written after the storno and rebook operations. <paramref name="written"/> maps (operation index, entry index) of the plan to the entry id the writer returned.</summary>
    internal async Task WriteEpochLineageAsync(CompanyAuditedWork work, EpochWriteScope scope, IReadOnlyList<EpochLineagePlan> lineage, IReadOnlyDictionary<(int Operation, int Entry), long> written, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scope); ArgumentNullException.ThrowIfNull(lineage); ArgumentNullException.ThrowIfNull(written);
        scope.RequireTransaction(work);
        foreach (var l in lineage)
        {
            if (!written.TryGetValue((l.StornoOperation, l.StornoEntry), out var storno) || !written.TryGetValue((l.RebookOperation, l.RebookEntry), out var rebook)) throw new CostingException("epoch_schedule_inconsistent");
            await using var ins = new NpgsqlCommand($"INSERT INTO {EL.Table} ({EL.OriginalEntryId}, {EL.StornoEntryId}, {EL.RebookEntryId}, {EL.ExecutionId}) VALUES (@o, @s, @r, @x)", work.Connection, work.Transaction);
            ins.Parameters.AddWithValue("o", l.OriginalEntryId); ins.Parameters.AddWithValue("s", storno); ins.Parameters.AddWithValue("r", rebook); ins.Parameters.AddWithValue("x", scope.ExecutionId);
            await ins.ExecuteNonQueryAsync(ct);
        }
    }
}
