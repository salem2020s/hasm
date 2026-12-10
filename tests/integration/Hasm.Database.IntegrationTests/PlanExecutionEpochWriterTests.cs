using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using Npgsql;
using CX = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecution;
using EL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochEntryLineage;
using EM = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochMember;
using EN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using LY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostLayer;
using OP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8D executor slice E2b (executor plan section 4, E2b): the entry-level storno and rebook writers of the costing engine and the plan-scoped member hook of the event posting, at WRITER LEVEL (no orchestration,
/// no executor exists, nothing here commits an epoch). Every scenario runs inside one real audited transaction that holds a genuine execution row and is rolled back by a probe at its end. The event is posted by the
/// REAL <c>StockPostingService.PostInWorkAsync</c> with the scope (the hook), the storno and rebook operations by <c>WriteEpochOperationAsync</c>; the oracle (design L2, ODC review of PR 221) then compares EVERY row the writers
/// produced with the derived plan (<see cref="EpochSchedule"/>, <see cref="EpochContent"/>, the O lines of <see cref="EpochText"/>): entries including dates, layers, consumptions, remaining figures, positions, operation rows
/// (key, kind, date, source, creator), member rows and lineage rows; the cost ledger reconciles inside the transaction. Tests N2, N4, N9, N10, N11, N20, N26, N30 and the writer part of N27 of design section 8.
/// </summary>
public class PlanExecutionEpochWriterTests : PlanExecutionTestBase
{
    private sealed class Probe : Exception;

    private sealed record Built(Plan Plan, ItemView Item, CostFlowSnapshot Snapshot, EpochScheduleResult Schedule, EpochContentResult Content, EpochTextInput Text, decimal EventAmount);

    /// <summary>Builds the history, the approved plan of the event document and the derived plan of the epoch (read before the executing transaction, as the executor will).</summary>
    private async Task<Built> Build(CostMethod method, int scenario)
    {
        await PrepareRuntime(executorGrant: true);
        var item = method == CostMethod.Fifo ? Fifo : Avg;
        string date; decimal qty, amount; ProposedFlowOperation proposal; var closure = new List<(Guid, Guid)>();
        switch (scenario)
        {
            case 0:     // the worked example: an issue behind a back-dated receipt
                await ReceiveDoc(item, 10m, 100m, "2026-03-10"); await IssueDoc(item, 4m, "2026-03-12");
                date = "2026-03-11"; qty = 10m; amount = 200m;
                proposal = new(Guid.NewGuid(), D2, CostOperationKind.Receipt, [new ProposedFlowLine(W1.Id, 10m, 200m)]);
                break;
            case 1:     // two layers, a transfer consuming both (two mirrors), an issue at the destination; the event is back-dated before everything
                await Receive(item, 10, 100); await Receive(item, 10, 200, W1, D2); await Move(item, 15, W1, W2, D2); await IssueOf(item, 5, W2, D3);
                date = "2026-03-09"; qty = 5m; amount = 25m;
                proposal = new(Guid.NewGuid(), D1.AddDays(-1), CostOperationKind.Receipt, [new ProposedFlowLine(W1.Id, 5m, 25m)]);
                closure.Add((item.Id, W2.Id));
                break;
            case 2:     // the position is empty at the end (receipt 10, issue 10): the epoch is valid; N11 then opens an obligation on it
                await ReceiveDoc(item, 10m, 100m, "2026-03-10"); await IssueDoc(item, 10m, "2026-03-12");
                date = "2026-03-11"; qty = 10m; amount = 200m;
                proposal = new(Guid.NewGuid(), D2, CostOperationKind.Receipt, [new ProposedFlowLine(W1.Id, 10m, 200m)]);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(scenario));
        }
        var p = new Plan { Doc = await Approved(Receipt(W1, date, L(item, Pcs, qty))), Item = item.Id, Warehouse = W1.Id };
        Assert.Null(await Rt([PlanInsert(p), Closure(p, item.Id, W1.Id), .. closure.Select(c => Closure(p, c.Item1, c.Item2))]));
        Assert.Null(await Rt(ApprovalInsert(p), Approve(p)));
        var load = await new CostFlowSnapshotService(Resolver, Rbac).LoadAsync(Admin.Id, Company.Id, item.Id, [W1.Id, W2.Id]);
        Assert.True(load.IsOk, load.Code);
        var snapshot = load.Value!;
        var schedule = EpochSchedule.Derive(snapshot, CostFlowComparison.Calculate(snapshot, proposal));
        var content = EpochContent.Derive(snapshot, schedule);
        Assert.NotEmpty(schedule.Lineage);
        return new Built(p, item, snapshot, schedule, content, EpochText.FromEpoch(snapshot, schedule, content, p.Id, Executor), amount);
    }

    private async Task<Plan> ApprovedPlanOf(ItemView item, string date, decimal qty)
    {
        var p = new Plan { Doc = await Approved(Receipt(W1, date, L(item, Pcs, qty))), Item = item.Id, Warehouse = W1.Id };
        Assert.Null(await Rt(PlanInsert(p), Closure(p, item.Id, W1.Id)));
        Assert.Null(await Rt(ApprovalInsert(p), Approve(p)));
        return p;
    }

    /// <summary>Runs <paramref name="body"/> inside the executing transaction of the plan (audit event, execution row), then rolls everything back. Returns what the body threw, if anything.</summary>
    private async Task<Exception?> Inside(Plan p, Func<CompanyAuditedWork, EpochWriteScope, Task> body)
    {
        Exception? error = null;
        var script = new Script { AuditSubject = p.Id, AuditTarget = p.Execution, GrantPlan = p.Id, GrantExecution = p.Execution };
        script.Add(("audit", []));
        script.Add(("execution", [ExecutionInsert(p)]));
        script.Add(("work", []));
        script.WorkHooks["work"] = async work =>
        {
            try { await body(work, EpochWriteScope.EpochWriteScopeFactory.Create(work, p.Execution)); } catch (Exception ex) when (ex is not Probe) { error = ex; }
            throw new Probe();
        };
        Assert.Contains(nameof(Probe), await Run(script) ?? "");
        return error;
    }

    /// <summary>The writer call for operation <paramref name="index"/> of a derived plan, from the plan's own data (operation plan, its content entries, the O line's key, source type and creator).</summary>
    private Task<IReadOnlyList<long>> WriteOne(CompanyAuditedWork work, EpochWriteScope scope, Guid item, EpochScheduleResult schedule, EpochContentResult content, int index, EpochTextOperation text) =>
        Cost.WriteEpochOperationAsync(work, scope, item, schedule.Operations[index], [.. content.Entries.Where(e => e.Operation == index)], text.Key, text.SourceType!, text.CreatedBy);

    private static async Task<string> Outcome<T>(Func<Task<ConfigResult<T>>> action)
    {
        try { var r = await action(); return r.IsOk ? "ok" : $"{r.Status} {r.Code}"; }
        catch (Exception ex) { return Describe(ex); }
    }

    private static void Rethrow(Exception? error) { if (error is not null) ExceptionDispatchInfo.Capture(error).Throw(); }

    private static async Task<List<object[]>> Query(CompanyAuditedWork work, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, work.Connection, work.Transaction);
        await using var r = await cmd.ExecuteReaderAsync();
        var rows = new List<object[]>();
        while (await r.ReadAsync()) { var row = new object[r.FieldCount]; r.GetValues(row); rows.Add(row); }
        return rows;
    }

    private static async Task<T> One<T>(CompanyAuditedWork work, string sql) => (T)(await Query(work, sql)).Single()[0];

    /// <summary>The writers' sequence: every operation in plan order (the event through the real posting with the scope), then the lineage. Returns the entry id of every plan entry.</summary>
    private async Task<Dictionary<(int Operation, int Entry), long>> WriteAll(CompanyAuditedWork work, EpochWriteScope scope, Built b)
    {
        var written = new Dictionary<(int, int), long>();
        for (var i = 0; i < b.Schedule.Operations.Length; i++)
        {
            var op = b.Schedule.Operations[i];
            if (op.Role == EpochRole.Event)
            {
                var view = await Posting.PostInWorkAsync(work, Executor, b.Plan.Doc.Id, b.Plan.Doc.Revision, Amounts(b.EventAmount), default, null, scope);
                var ids = await Query(work, $"SELECT {EN.Id} FROM {EN.Table} WHERE {EN.OperationId} = '{view.CostOperationId}' ORDER BY {EN.Id}");
                Assert.Equal(op.Entries.Length, ids.Count);
                for (var n = 0; n < ids.Count; n++) written[(i, n)] = (long)ids[n][0];
            }
            else
            {
                var ids = await WriteOne(work, scope, b.Item.Id, b.Schedule, b.Content, i, b.Text.Operations[i]);
                for (var n = 0; n < ids.Count; n++) written[(i, n)] = ids[n];
            }
        }
        await Cost.WriteEpochLineageAsync(work, scope, b.Schedule.Lineage, written);
        return written;
    }

    // ------------------------------------------------------------------------------------------------------------ the oracle (L2)

    private async Task AssertOracle(CompanyAuditedWork work, Built b, Dictionary<(int Operation, int Entry), long> written)
    {
        var item = b.Item.Id;
        // ---- entries: every entry the plan names is the row the writers wrote, dates and links included
        for (var i = 0; i < b.Schedule.Operations.Length; i++)
        {
            var op = b.Schedule.Operations[i];
            for (var n = 0; n < op.Entries.Length; n++)
            {
                var e = op.Entries[n];
                var row = (await Query(work, $"SELECT {EN.Id}, {EN.Kind}, {EN.Direction}, {EN.Quantity}, {EN.Amount}, {EN.QuantityAfter}, {EN.ValueAfter}, {EN.EffectiveDate}::text, {EN.ReversesEntryId}, {EN.Seq} FROM {EN.Table} WHERE {EN.ItemId} = '{item}' AND {EN.WarehouseId} = '{e.WarehouseId}' AND {EN.Seq} = {e.Sequence}")).Single();
                Assert.Equal((written[(i, n)], (short)e.Kind, (short)e.Direction, e.Quantity, e.Amount, e.QuantityAfter, e.ValueAfter, e.Date.ToString("yyyy-MM-dd"), e.Role == EpochRole.Storno ? e.OriginalEntryId : null),
                    ((long)row[0], (short)row[1], (short)row[2], (decimal)row[3], (decimal)row[4], (decimal)row[5], (decimal)row[6], (string)row[7], row[8] as long?));
            }
        }
        // ---- operation rows and member rows: the O lines (key, kind, effective date, source type and id, reverses, creator); the event operation is written by the real posting (its key and source are the posting's)
        for (var i = 0; i < b.Schedule.Operations.Length; i++)
        {
            var op = b.Schedule.Operations[i]; var o = b.Text.Operations[i];
            var operationId = await One<Guid>(work, $"SELECT {EN.OperationId} FROM {EN.Table} WHERE {EN.Id} = {written[(i, 0)]}");
            var row = (await Query(work, $"SELECT {OP.Kind}, {OP.EffectiveDate}::text, {OP.SourceType}, {OP.SourceId}, {OP.CreatedBy}, {OP.ReversesOperationId}, {OP.Key} FROM {OP.Table} WHERE {OP.Id} = '{operationId}'")).Single();
            var member = (await Query(work, $"SELECT {EM.ExecutionId}, {EM.Role}, {EM.OriginalOperationId} FROM {EM.Table} WHERE {EM.OperationId} = '{operationId}'")).Single();
            Assert.Equal((b.Plan.Execution, (short)op.Role, op.OriginalOperationId), ((Guid)member[0], (short)member[1], member[2] as Guid?));
            Assert.Equal(((short)op.Kind, op.Date.ToString("yyyy-MM-dd"), (Guid?)null), ((short)row[0], (string)row[1], row[5] as Guid?));
            if (op.Role == EpochRole.Event) continue;
            Assert.Equal((o.Key, o.SourceType, (Guid?)null, o.CreatedBy), ((string)row[6], (string?)(row[2] as string), row[3] as Guid?, (Guid)row[4]));
        }
        // ---- lineage: original, storno (reverses the original), rebook (same position)
        var lineage = await Query(work, $"SELECT {EL.OriginalEntryId}, {EL.StornoEntryId}, {EL.RebookEntryId}, {EL.ExecutionId} FROM {EL.Table} ORDER BY {EL.OriginalEntryId}");
        Assert.Equal(b.Schedule.Lineage.OrderBy(l => l.OriginalEntryId).Select(l => (l.OriginalEntryId, written[(l.StornoOperation, l.StornoEntry)], written[(l.RebookOperation, l.RebookEntry)], b.Plan.Execution)),
            lineage.Select(r => ((long)r[0], (long)r[1], (long)r[2], (Guid)r[3])));
        // ---- positions: the figures the replay proves, the last date never lowered, the layers
        foreach (var t in b.Content.Positions)
        {
            var found = await Query(work, $"SELECT {PO.Quantity}, {PO.Value}, {PO.LastSeq}, {PO.LastEffectiveDate}::text FROM {PO.Table} WHERE {PO.ItemId} = '{item}' AND {PO.WarehouseId} = '{t.WarehouseId}'");
            if (found.Count == 0) { Assert.Equal((0m, 0m, 0L, 0), (t.Quantity, t.Value, t.LastSequence, t.OpenLayers)); continue; }          // a root warehouse that holds no position of the item: nothing written there
            var row = found.Single();
            Assert.Equal((t.Quantity, t.Value, t.LastSequence), ((decimal)row[0], (decimal)row[1], (long)row[2]));
            Assert.Equal(await One<string>(work, $"SELECT max({EN.EffectiveDate})::text FROM {EN.Table} WHERE {EN.ItemId} = '{item}' AND {EN.WarehouseId} = '{t.WarehouseId}'"), (string)row[3]);   // GREATEST: the last date is the latest entry date, never lowered by a back-dated entry
            var open = await Query(work, $"SELECT {LY.RemainingQuantity}, {LY.RemainingAmount} FROM {LY.Table} WHERE {LY.ItemId} = '{item}' AND {LY.WarehouseId} = '{t.WarehouseId}' AND {LY.RemainingQuantity} > 0 ORDER BY {LY.Seq}");
            Assert.Equal(t.OpenLayers, open.Count);
        }
        if (b.Snapshot.Method == CostMethod.Fifo)
        {
            var db = new Dictionary<EpochLayerKey, (long Rank, decimal OrigQ, decimal OrigA, decimal RemQ, decimal RemA, Guid Id, Guid? Source)>(); var ordinal = new Dictionary<(Guid, long), int>();
            foreach (var r in await Query(work, $"SELECT l.{LY.WarehouseId}, e.{EN.Seq}, l.{LY.Seq}, l.{LY.OriginalQuantity}, l.{LY.OriginalAmount}, l.{LY.RemainingQuantity}, l.{LY.RemainingAmount}, l.{LY.Id}, l.{LY.SourceLayerId} FROM {LY.Table} l JOIN {EN.Table} e ON e.{EN.Id} = l.{LY.EntryId} WHERE l.{LY.ItemId} = '{item}' ORDER BY l.{LY.WarehouseId}, e.{EN.Seq}, l.{LY.Seq}"))
            {
                var k = ((Guid)r[0], (long)r[1]); ordinal[k] = ordinal.TryGetValue(k, out var o) ? o + 1 : 0;
                db[new EpochLayerKey(k.Item1, k.Item2, ordinal[k])] = ((long)r[2], (decimal)r[3], (decimal)r[4], (decimal)r[5], (decimal)r[6], (Guid)r[7], r[8] as Guid?);
            }
            foreach (var l in b.Content.Layers)
            {
                var d = db[l.Key];
                Assert.Equal((l.ArrivalRank, l.OriginalQuantity, l.OriginalAmount, l.AfterQuantity, l.AfterAmount), (d.Rank, d.OrigQ, d.OrigA, d.RemQ, d.RemA));
            }
            foreach (var c in b.Content.Entries.SelectMany(e => e.Layers))        // a created layer's source is the layer of its key
                Assert.Equal(c.Source is null ? (Guid?)null : db[c.Source].Id, db[c.Key].Source);
            foreach (var e in b.Content.Entries)                                   // consumption rows of every epoch entry
            {
                var entryId = written[(e.Operation, e.Entry)];
                var rows = await Query(work, $"SELECT {CompanySchema.CostConsumption.LayerId}, {CompanySchema.CostConsumption.Quantity}, {CompanySchema.CostConsumption.Amount}, {CompanySchema.CostConsumption.Restores} FROM {CompanySchema.CostConsumption.Table} WHERE {CompanySchema.CostConsumption.EntryId} = {entryId} ORDER BY {CompanySchema.CostConsumption.Id}");
                Assert.Equal(e.Consumptions.Select(c => (db[c.Layer].Id, c.Quantity, c.Amount, c.Restores)), rows.Select(r => ((Guid)r[0], (decimal)r[1], (decimal)r[2], (bool)r[3])));
            }
        }
        // ---- the ledger reconciles (positions equal their entries, layers equal positions) inside the very transaction
        Assert.Empty(await InventoryCostingService.ReconcileAsync(work.Connection));
    }

    private async Task<(string Entries, string Operations)> HistoryDigest(CompanyAuditedWork work, long lastEntry) => (
        await One<string>(work, $"SELECT count(*)::text || ':' || coalesce(md5(string_agg(x::text, ',' ORDER BY x::text)), '') FROM {EN.Table} x WHERE x.{EN.Id} <= {lastEntry}"),
        await One<string>(work, $"SELECT count(*)::text || ':' || coalesce(md5(string_agg(x::text, ',' ORDER BY x::text)), '') FROM {OP.Table} x WHERE x.{OP.CreatedAtUtc} < now() - interval '0 seconds' AND NOT EXISTS (SELECT 1 FROM {EM.Table} m WHERE m.{EM.OperationId} = x.{OP.Id})"));

    // ------------------------------------------------------------------------------------------------------------ the oracle tests

    [PostgresRoleFact] public Task Oracle_moving_average_worked_example() => Oracle(CostMethod.MovingAverage, 0);
    [PostgresRoleFact] public Task Oracle_fifo_worked_example() => Oracle(CostMethod.Fifo, 0);
    [PostgresRoleFact] public Task Oracle_moving_average_transfers_across_two_positions() => Oracle(CostMethod.MovingAverage, 1);
    [PostgresRoleFact] public Task Oracle_fifo_layers_consumptions_and_mirror_layers_across_two_positions() => Oracle(CostMethod.Fifo, 1);

    /// <summary>The writers and the event hook produce exactly the derived epoch (every row compared with the plan) and leave history untouched.</summary>
    private async Task Oracle(CostMethod method, int scenario)
    {
        var b = await Build(method, scenario);
        var lastEntry = await Sql<long>($"SELECT max({EN.Id}) FROM {EN.Table}");
        var before = await Digest(EN.Table, $"x.{EN.Id} <= {lastEntry}");
        var error = await Inside(b.Plan, async (work, scope) =>
        {
            var history = await HistoryDigest(work, lastEntry);
            var written = await WriteAll(work, scope, b);
            await AssertOracle(work, b, written);
            Assert.Equal(history.Entries, (await HistoryDigest(work, lastEntry)).Entries);                  // every earlier entry byte-identical
            Assert.Equal(before, (await One<string>(work, $"SELECT count(*)::text || ':' || coalesce(md5(string_agg(x::text, ',' ORDER BY x::text)), '') FROM {EN.Table} x WHERE x.{EN.Id} <= {lastEntry}")));
            Assert.Equal(0L, await One<long>(work, $"SELECT count(*) FROM {OP.Table} WHERE {OP.ReversedByOperationId} IS NOT NULL"));   // no reversed-by mark: storno is not a reversal (N30)
        });
        Rethrow(error);
        Assert.Equal(0L, await Rows(EM.Table));                                                              // the probe rolled everything back
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresRoleFact]
    public async Task The_event_member_hook_runs_only_with_a_scope_an_ordinary_posting_writes_no_member_row_and_behaves_as_before()
    {
        await PrepareRuntime(executorGrant: true);
        await ReceiveDoc(Avg, 10m, 100m, "2026-03-10");
        var rows = (await Rows(EM.Table), await Rows(CX.Table), await Rows(EL.Table));
        var ordinary = await ReceiveDoc(Avg, 2m, 30m, "2026-03-11");                                          // an ordinary receipt: no scope, no member row, the written date is the entry date
        Assert.Equal(rows, (await Rows(EM.Table), await Rows(CX.Table), await Rows(EL.Table)));
        Assert.Equal(("2026-03-11", (short)1), (await Sql<string>($"SELECT {EN.EffectiveDate}::text FROM {EN.Table} WHERE {EN.OperationId} = '{ordinary.CostOperationId}'"), await Sql<short>($"SELECT {OP.Kind} FROM {OP.Table} WHERE {OP.Id} = '{ordinary.CostOperationId}'")));
        Assert.Equal("2026-03-11", await Sql<string>($"SELECT {PO.LastEffectiveDate}::text FROM {PO.Table} WHERE {PO.ItemId} = '{Avg.Id}' AND {PO.WarehouseId} = '{W1.Id}'"));
        Assert.Equal(("stock_document", ordinary.DocumentId), (await Sql<string>($"SELECT {OP.SourceType} FROM {OP.Table} WHERE {OP.Id} = '{ordinary.CostOperationId}'"), await Sql<Guid>($"SELECT {OP.SourceId} FROM {OP.Table} WHERE {OP.Id} = '{ordinary.CostOperationId}'")));
        // with a scope the same call writes the member row of its operation first, and the back-dated entry is accepted
        var p = await ApprovedPlanOf(Avg, "2026-03-10", 1m);
        var error = await Inside(p, async (work, scope) =>
        {
            var view = await Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, Amounts(5m), default, null, scope);
            var member = (await Query(work, $"SELECT {EM.ExecutionId}, {EM.Role}, {EM.OriginalOperationId} FROM {EM.Table} WHERE {EM.OperationId} = '{view.CostOperationId}'")).Single();
            Assert.Equal((p.Execution, (short)2, (Guid?)null), ((Guid)member[0], (short)member[1], member[2] as Guid?));
            Assert.Equal("2026-03-11", await One<string>(work, $"SELECT {PO.LastEffectiveDate}::text FROM {PO.Table} WHERE {PO.ItemId} = '{Avg.Id}' AND {PO.WarehouseId} = '{W1.Id}'"));   // GREATEST: 10 March never lowers 11 March
        });
        Rethrow(error);
        // an ordinary BACK-DATED posting (no scope) is still refused by the engine, exactly as before
        var back = await Approved(Receipt(W1, "2026-03-10", L(Avg, Pcs, 1m)));
        Assert.Contains("backdated_not_supported", await Outcome(() => Post(back, Amounts(5m))));
        Assert.Equal(0L, await Rows(EM.Table));
    }

    // ------------------------------------------------------------------------------------------------------------ writer-level database refusals

    [PostgresRoleFact]
    public async Task N02_N04_a_scope_of_an_execution_of_an_earlier_transaction_or_of_no_execution_cannot_write_a_member()
    {
        var b = await Build(CostMethod.MovingAverage, 0);
        var snapshotBefore = (await Digest(EN.Table), await Digest(OP.Table));
        // N4: no execution at all (a random id): the member row is refused, nothing is written
        var none = await Record.ExceptionAsync(() => RuntimeTx.ExecuteAsync<int>(Company.Id, async work =>
        {
            await WriteOne(work, EpochWriteScope.EpochWriteScopeFactory.Create(work, Guid.NewGuid()), b.Item.Id, b.Schedule, b.Content, 0, b.Text.Operations[0]);
            return 0;
        }));
        Assert.NotNull(none);
        Assert.Matches("23503|P0001|42501", Describe(none!).Substring(0, 5));
        Assert.Equal(snapshotBefore, (await Digest(EN.Table), await Digest(OP.Table)));
        Assert.Equal(0L, await Rows(EM.Table));
    }

    [PostgresRoleFact]
    public async Task N02_a_member_written_for_an_execution_that_was_created_in_an_earlier_transaction_is_refused()
    {
        await PrepareRuntime(executorGrant: true);
        var s = await SimpleEpoch();
        var load = await new CostFlowSnapshotService(Resolver, Rbac).LoadAsync(Admin.Id, Company.Id, Avg.Id, [W1.Id]);
        var snapshot = load.Value!;
        var proposal = new ProposedFlowOperation(Guid.NewGuid(), D2, CostOperationKind.Receipt, [new ProposedFlowLine(W1.Id, 10m, 200m)]);
        var schedule = EpochSchedule.Derive(snapshot, CostFlowComparison.Calculate(snapshot, proposal));
        var content = EpochContent.Derive(snapshot, schedule);
        var text = EpochText.FromEpoch(snapshot, schedule, content, s.Plan.Id, Executor);
        Assert.Null(await Run(s.Script));                                                                      // the execution of the plan is committed (a different transaction from the writer's)
        var rows = (await Rows(EM.Table), await Digest(EN.Table), await Digest(OP.Table));
        var error = await Record.ExceptionAsync(() => RuntimeTx.ExecuteAsync<int>(Company.Id, async work =>
        {
            await WriteOne(work, EpochWriteScope.EpochWriteScopeFactory.Create(work, s.Plan.Execution), Avg.Id, schedule, content, 0, text.Operations[0]);
            return 0;
        }));
        Assert.NotNull(error);
        Assert.StartsWith(Refusal, Describe(error!));
        Assert.Equal(rows, (await Rows(EM.Table), await Digest(EN.Table), await Digest(OP.Table)));
    }

    [PostgresRoleFact]
    public async Task N26_a_storno_whose_original_entry_is_not_the_one_it_mirrors_is_refused_by_the_database_and_a_plan_that_disagrees_with_the_position_fails_closed()
    {
        var b = await Build(CostMethod.MovingAverage, 0);
        var stornoIndex = b.Schedule.Operations.Select((o, i) => (o, i)).First(x => x.o.Role == EpochRole.Storno).i;
        // the plan names a storno of ANOTHER entry (the receipt's): the database refuses an entry that does not mirror the entry it takes back
        var wrong = b.Snapshot.Entries.First(e => e.Direction > 0).Id;
        var tampered = b.Schedule with { Operations = b.Schedule.Operations.SetItem(stornoIndex, b.Schedule.Operations[stornoIndex] with { Entries = [b.Schedule.Operations[stornoIndex].Entries[0] with { OriginalEntryId = wrong }] }) };
        // the plan and its content disagree about the original: the writer fails closed before writing
        Assert.Equal("epoch_schedule_inconsistent", Assert.IsType<CostingException>(await Inside(b.Plan, (work, scope) => WriteOne(work, scope, b.Item.Id, tampered, b.Content, stornoIndex, b.Text.Operations[stornoIndex]))).Code);
        // both name the wrong entry: the database refuses an entry that does not mirror the entry it takes back
        var consistent = b.Content with { Entries = [.. b.Content.Entries.Select(e => e.Operation == stornoIndex ? e with { OriginalEntryId = wrong } : e)] };
        var error = await Inside(b.Plan, (work, scope) => WriteOne(work, scope, b.Item.Id, tampered, consistent, stornoIndex, b.Text.Operations[stornoIndex]));
        Assert.StartsWith(Refusal, Describe(error!));
        // a sequence the position does not have next, and running figures the position does not reach: fail closed with the plan's own code
        var skew = b.Schedule with { Operations = b.Schedule.Operations.SetItem(stornoIndex, b.Schedule.Operations[stornoIndex] with { Entries = [b.Schedule.Operations[stornoIndex].Entries[0] with { Sequence = 99 }] }) };
        Assert.Equal("epoch_schedule_inconsistent", Assert.IsType<CostingException>(await Inside(b.Plan, (work, scope) => WriteOne(work, scope, b.Item.Id, skew, b.Content, stornoIndex, b.Text.Operations[stornoIndex]))).Code);
        var figures = b.Schedule with { Operations = b.Schedule.Operations.SetItem(stornoIndex, b.Schedule.Operations[stornoIndex] with { Entries = [b.Schedule.Operations[stornoIndex].Entries[0] with { ValueAfter = 1m }] }) };
        Assert.Equal("epoch_schedule_inconsistent", Assert.IsType<CostingException>(await Inside(b.Plan, (work, scope) => WriteOne(work, scope, b.Item.Id, figures, b.Content, stornoIndex, b.Text.Operations[stornoIndex]))).Code);
        // the event is never written by this writer (the real posting does)
        var eventIndex = b.Schedule.Operations.Select((o, i) => (o, i)).First(x => x.o.Role == EpochRole.Event).i;
        Assert.Equal("epoch_event_written_by_posting", Assert.IsType<CostingException>(await Inside(b.Plan, (work, scope) => WriteOne(work, scope, b.Item.Id, b.Schedule, b.Content, eventIndex, b.Text.Operations[eventIndex]))).Code);
        Assert.Equal(0L, await Rows(EM.Table));
    }

    [PostgresRoleFact]
    public async Task N10_an_epoch_entry_in_a_soft_closed_or_final_closed_period_is_refused_at_writer_level()
    {
        var b = await Build(CostMethod.MovingAverage, 0);
        var stornoIndex = b.Schedule.Operations.Select((o, i) => (o, i)).First(x => x.o.Role == EpochRole.Storno).i;
        await Sql(PeriodStatus("2026-03-12", 2));
        RefusedByPeriod(SoftClosedMessage, Describe((await Inside(b.Plan, (work, scope) => WriteOne(work, scope, b.Item.Id, b.Schedule, b.Content, stornoIndex, b.Text.Operations[stornoIndex])))!));
        await Sql(PeriodStatus("2026-03-12", 3, $", {CompanySchema.FiscalPeriod.FinalClosedBy} = gen_random_uuid()"));
        RefusedByPeriod(FinalClosedMessage, Describe((await Inside(b.Plan, (work, scope) => WriteOne(work, scope, b.Item.Id, b.Schedule, b.Content, stornoIndex, b.Text.Operations[stornoIndex])))!));
    }

    [PostgresRoleFact]
    public async Task N11_an_epoch_on_a_position_with_an_open_negative_stock_obligation_is_refused_at_writer_level()
    {
        var b = await Build(CostMethod.MovingAverage, 2);                                                       // the epoch is derived on an empty, obligation-free position
        Ok(await Post(await Exceptional(Avg, 3m, "2026-03-13")));                                               // nothing on hand: the whole issue is an open obligation (no entry, the sequence does not move)
        Assert.Equal(3m, (await Obligations(openOnly: true)).Single().OpenQuantity);
        var stornoIndex = b.Schedule.Operations.Select((o, i) => (o, i)).First(x => x.o.Role == EpochRole.Storno).i;
        var error = await Inside(b.Plan, (work, scope) => WriteOne(work, scope, b.Item.Id, b.Schedule, b.Content, stornoIndex, b.Text.Operations[stornoIndex]));
        Assert.Equal("negative_obligation_open", Assert.IsType<CostingException>(error).Code);
    }

    [PostgresRoleFact]
    public async Task N09_a_rolled_back_savepoint_leaves_no_member_row_operation_or_entry_and_the_epoch_continues()
    {
        var b = await Build(CostMethod.MovingAverage, 0);
        var stornoIndex = b.Schedule.Operations.Select((o, i) => (o, i)).First(x => x.o.Role == EpochRole.Storno).i;
        var error = await Inside(b.Plan, async (work, scope) =>
        {
            var entries = await One<long>(work, $"SELECT count(*) FROM {EN.Table}"); var ops = await One<long>(work, $"SELECT count(*) FROM {OP.Table}");
            await work.Transaction.SaveAsync("hasm_e2b_probe");
            await WriteOne(work, scope, b.Item.Id, b.Schedule, b.Content, stornoIndex, b.Text.Operations[stornoIndex]);
            await work.Transaction.RollbackAsync("hasm_e2b_probe");
            Assert.Equal((entries, ops, 0L), (await One<long>(work, $"SELECT count(*) FROM {EN.Table}"), await One<long>(work, $"SELECT count(*) FROM {OP.Table}"), await One<long>(work, $"SELECT count(*) FROM {EM.Table}")));
            var written = await WriteAll(work, scope, b);                                                      // the same epoch is then written in full
            await AssertOracle(work, b, written);
        });
        Rethrow(error);
    }

    [PostgresRoleFact]
    public async Task N20_a_second_write_of_the_same_operation_is_refused_and_adopts_nothing()
    {
        var b = await Build(CostMethod.MovingAverage, 0);
        var stornoIndex = b.Schedule.Operations.Select((o, i) => (o, i)).First(x => x.o.Role == EpochRole.Storno).i;
        var error = await Inside(b.Plan, async (work, scope) =>
        {
            await WriteOne(work, scope, b.Item.Id, b.Schedule, b.Content, stornoIndex, b.Text.Operations[stornoIndex]);
            var operations = await One<long>(work, $"SELECT count(*) FROM {OP.Table}"); var members = await One<long>(work, $"SELECT count(*) FROM {EM.Table}"); var entries = await One<long>(work, $"SELECT count(*) FROM {EN.Table}");
            await work.Transaction.SaveAsync("hasm_e2b_dup");
            try { await WriteOne(work, scope, b.Item.Id, b.Schedule, b.Content, stornoIndex, b.Text.Operations[stornoIndex]); Assert.Fail("a second write of the same operation must be refused"); }
            catch (Exception ex) when (ex is not Xunit.Sdk.XunitException) { Assert.True(Describe(ex).StartsWith("23505") || ex is CostingException, Describe(ex)); }
            await work.Transaction.RollbackAsync("hasm_e2b_dup");
            Assert.Equal((operations, members, entries), (await One<long>(work, $"SELECT count(*) FROM {OP.Table}"), await One<long>(work, $"SELECT count(*) FROM {EM.Table}"), await One<long>(work, $"SELECT count(*) FROM {EN.Table}")));
        });
        Rethrow(error);
    }

    [PostgresRoleFact]
    public async Task N27_N30_an_epoch_operation_cannot_be_reversed_and_a_reversal_operation_is_never_a_member()
    {
        var b = await Build(CostMethod.MovingAverage, 0);
        var stornoIndex = b.Schedule.Operations.Select((o, i) => (o, i)).First(x => x.o.Role == EpochRole.Storno).i;
        var error = await Inside(b.Plan, async (work, scope) =>
        {
            await WriteAll(work, scope, b);
            // the reversal of a storno operation (an epoch member) through the ordinary engine is refused by the database
            var key = b.Text.Operations[stornoIndex].Key;
            var reversal = await Record.ExceptionAsync(() => Cost.ReverseAsync(work, Executor, new CostingReversalRequest("rev-" + key, key, D3, null)));
            Assert.NotNull(reversal);
            Assert.StartsWith(Refusal, Describe(reversal!));
            Assert.Contains("operation_rewritten_by_epoch", Describe(reversal!));                     // the database rule of 0036, not an unrelated failure
        });
        Rethrow(error);
    }

    // ------------------------------------------------------------------------------------------------------------ the fail-closed refusals of the scoped event posting (review M-1, L-1)

    private async Task<Plan> PlanFor(StockDocumentView doc, ItemView item)
    {
        var p = new Plan { Doc = doc, Item = item.Id, Warehouse = W1.Id };
        Assert.Null(await Rt(PlanInsert(p), Closure(p, item.Id, W1.Id)));
        Assert.Null(await Rt(ApprovalInsert(p), Approve(p)));
        return p;
    }

    private static async Task<(long Operations, long Entries, long Members, long Postings, long Journals)> Written(CompanyAuditedWork work) =>
        (await One<long>(work, $"SELECT count(*) FROM {OP.Table}"), await One<long>(work, $"SELECT count(*) FROM {EN.Table}"), await One<long>(work, $"SELECT count(*) FROM {EM.Table}"),
         await One<long>(work, $"SELECT count(*) FROM {SP.Table}"), await One<long>(work, $"SELECT count(*) FROM {JE.Table}"));

    /// <summary>A scoped posting of the plan's document inside the executing transaction is refused with <paramref name="code"/> and leaves nothing written (savepoint rolled back).</summary>
    private async Task ScopedPostingRefused(Plan p, string code, Func<CompanyAuditedWork, EpochWriteScope, Task> post)
    {
        var error = await Inside(p, async (work, scope) =>
        {
            var before = await Written(work);
            var refused = await Assert.ThrowsAsync<CostingException>(() => post(work, scope));
            Assert.Equal(code, refused.Code);
            Assert.Equal(before, await Written(work));
        });
        Rethrow(error);
    }

    [PostgresRoleFact]
    public async Task A_scoped_event_posting_with_an_issue_counter_override_is_refused_as_unsupported_and_writes_nothing()
    {
        await PrepareRuntime(executorGrant: true);
        await ReceiveDoc(Avg, 10m, 100m, "2026-03-10");
        var p = await PlanFor(await Approved(Issue(W1, "2026-03-13", L(Avg, Pcs, 2m))), Avg);
        await ScopedPostingRefused(p, "epoch_event_unsupported", (work, scope) => Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, null, default, new IssueCounterOverride(Guid.NewGuid(), "commercial_issue_counter"), scope));
    }

    [PostgresRoleFact]
    public async Task A_scoped_event_posting_that_would_settle_an_open_obligation_is_refused_as_unsupported_and_writes_nothing()
    {
        await PrepareRuntime(executorGrant: true);
        await ReceiveDoc(Avg, 3m, 15m, "2026-03-10");
        Ok(await Post(await Exceptional(Avg, 10m, "2026-03-12")));                                              // 3 covered, 7 into an open obligation
        var p = await PlanFor(await Approved(Receipt(W1, "2026-03-13", L(Avg, Pcs, 7m))), Avg);
        await ScopedPostingRefused(p, "epoch_event_unsupported", (work, scope) => Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, Amounts(70m), default, null, scope));
    }

    [PostgresRoleFact]
    public async Task A_scoped_event_posting_that_uses_the_negative_stock_exception_is_refused_as_unsupported_and_writes_nothing()
    {
        await PrepareRuntime(executorGrant: true);
        await ReceiveDoc(Avg, 3m, 15m, "2026-03-10");
        var p = await PlanFor(await Exceptional(Avg, 10m, "2026-03-13"), Avg);                                  // 10 out of 3 on hand: the approved exception
        await ScopedPostingRefused(p, "epoch_event_unsupported", (work, scope) => Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, null, default, null, scope));
    }

    [PostgresRoleFact]
    public async Task A_scoped_event_posting_for_an_execution_that_does_not_exist_in_this_transaction_is_refused_and_writes_nothing()
    {
        // the member row (written first, FK to the execution row) refuses before the posting id is read: EventPostingIdReader's own refusal (epoch_execution_missing) is defence in depth behind it
        await PrepareRuntime(executorGrant: true);
        await ReceiveDoc(Avg, 10m, 100m, "2026-03-10");
        var p = await ApprovedPlanOf(Avg, "2026-03-13", 2m);
        var error = await Inside(p, async (work, _) =>
        {
            await work.Transaction.SaveAsync("hasm_e2b_unknown");
            var before = await Written(work);
            var foreign = EpochWriteScope.EpochWriteScopeFactory.Create(work, Guid.NewGuid());
            var refused = await Record.ExceptionAsync(() => Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, Amounts(20m), default, null, foreign));
            Assert.NotNull(refused);
            Assert.True(Describe(refused!).StartsWith("23503") || Describe(refused!).StartsWith(Refusal) || refused is CostingException, Describe(refused!));
            await work.Transaction.RollbackAsync("hasm_e2b_unknown");
            Assert.Equal(before, await Written(work));
        });
        Rethrow(error);
    }

    [PostgresRoleFact]
    public async Task A_scoped_call_for_a_document_that_is_already_posted_is_refused_never_reported_as_a_success()
    {
        await PrepareRuntime(executorGrant: true);
        await ReceiveDoc(Avg, 10m, 100m, "2026-03-10");
        var p = await ApprovedPlanOf(Avg, "2026-03-11", 2m);
        var error = await Inside(p, async (work, scope) =>
        {
            await Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, Amounts(20m), default, null, scope);
            var before = await Written(work);
            var again = await Assert.ThrowsAsync<CostingException>(() => Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, Amounts(20m), default, null, scope));
            Assert.Equal("epoch_event_already_posted", again.Code);
            Assert.Equal(before, await Written(work));
        });
        Rethrow(error);
    }

    // ------------------------------------------------------------------------------------------------------------ the writer refuses a content that does not describe its operation (review L-2)

    [PostgresRoleFact]
    public async Task The_writer_refuses_a_duplicated_extra_or_inconsistent_content_before_writing_anything()
    {
        var b = await Build(CostMethod.Fifo, 0);
        var i = b.Schedule.Operations.Select((o, k) => (o, k)).First(x => x.o.Role == EpochRole.Storno).k;
        var mine = b.Content.Entries.Where(e => e.Operation == i).ToList();
        var first = mine[0];
        async Task Refused(ImmutableArray<EpochEntryContent> entries)
        {
            var error = await Inside(b.Plan, async (work, scope) =>
            {
                var before = await Written(work);
                var ex = await Assert.ThrowsAsync<CostingException>(() => Cost.WriteEpochOperationAsync(work, scope, b.Item.Id, b.Schedule.Operations[i], entries, b.Text.Operations[i].Key, b.Text.Operations[i].SourceType!, b.Text.Operations[i].CreatedBy));
                Assert.Equal("epoch_schedule_inconsistent", ex.Code);
                Assert.Equal(before, await Written(work));
            });
            Rethrow(error);
        }
        await Refused([first, first]);                                                                          // a duplicated entry index
        await Refused([first, first with { Entry = 5 }]);                                                       // an entry index outside the operation
        await Refused([first with { OriginalEntryId = 1 }]);                                                    // a content entry of another original
        Assert.NotEmpty(first.Consumptions);                                                                    // FIFO: the storno of an issue restores layers
        await Refused([first with { Consumptions = [first.Consumptions[0] with { Quantity = first.Consumptions[0].Quantity + 1m }, .. first.Consumptions.Skip(1)] }]);   // consumptions that do not add up to the entry
    }
}
