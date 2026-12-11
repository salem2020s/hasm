using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using System.Reflection;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Npgsql;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using OP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using EN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using CX = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecution;
using EM = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochMember;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8D slice E2a (executor plan section 4): the guarded exception of the costing engine. A back-dated entry is accepted only under an <c>EpochWriteScope</c> AND when the database condition holds for ITS operation
/// (an epoch member of an execution written in THIS transaction); the position's last date is written with GREATEST. Nothing calls the factory in production (no executor exists); every scenario here runs inside one real
/// audited transaction that holds a genuine execution row and is rolled back at its end (a probe), so nothing of an epoch is ever committed. Tests N6, N12, N16, N22 and N23 stay in <see cref="PlanExecutionGuardTests"/>.
/// </summary>
public class PlanExecutionEpochScopeTests : PlanExecutionTestBase
{
    private sealed class Probe : Exception;

    private async Task<Plan> History()
    {
        await PrepareRuntime(executorGrant: true);
        await ReceiveDoc(Avg, 10m, 100m, "2026-03-10");
        await IssueDoc(Avg, 4m, "2026-03-12");                                   // AVG1/W1: 6 for 60.00, last date 12 March, sequence 2
        return await ApprovedPlan(Avg, "2026-03-11");
    }

    /// <summary>Runs <paramref name="body"/> inside the executing transaction of the plan (audit event, execution row, a back-dated operation of 11 March, with or without its epoch member row), then rolls everything back.</summary>
    private async Task<(T? Result, Exception? Error)> Inside<T>(Plan p, bool member, Func<CompanyAuditedWork, Guid, Task<T>> body)
    {
        var e = Guid.NewGuid();
        T? result = default; Exception? error = null;
        var script = new Script { AuditSubject = p.Id, AuditTarget = p.Execution, GrantPlan = p.Id, GrantExecution = p.Execution };
        script.Add(("audit", []));
        script.Add(("execution", [ExecutionInsert(p)]));
        script.Add(("event", member ? [Op(e, 1, D2), Member(e, p.Execution, 2, null)] : [Op(e, 1, D2)]));
        script.WorkHooks["event"] = async work =>
        {
            try { result = await body(work, e); } catch (Exception ex) when (ex is not Probe) { error = ex; }
            throw new Probe();
        };
        Assert.Contains(nameof(Probe), await Run(script) ?? "");                 // the transaction was rolled back by the probe, never committed
        return (result, error);
    }

    private static string Scope(string column, ItemView item, WarehouseView w) => $"SELECT {column}::text FROM {PO.Table} WHERE {PO.ItemId} = '{item.Id}' AND {PO.WarehouseId} = '{w.Id}'";

    private static async Task<(string LastDate, long Seq, decimal Qty, decimal Value)> PositionOf(CompanyAuditedWork work, ItemView item, WarehouseView w)
    {
        await using var q = new NpgsqlCommand($"SELECT {PO.LastEffectiveDate}::text, {PO.LastSeq}, {PO.Quantity}, {PO.Value} FROM {PO.Table} WHERE {PO.ItemId} = @i AND {PO.WarehouseId} = @w", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("i", item.Id); q.Parameters.AddWithValue("w", w.Id);
        await using var r = await q.ExecuteReaderAsync();
        await r.ReadAsync();
        return (r.GetString(0), r.GetInt64(1), r.GetDecimal(2), r.GetDecimal(3));
    }

    [PostgresRoleFact]
    public async Task A01_a_scope_and_a_member_row_of_this_transaction_accept_a_back_dated_entry_and_the_position_date_never_goes_back()
    {
        var p = await History();
        var (pos, error) = await Inside(p, member: true, async (work, e) =>
        {
            var scope = EpochWriteScope.EpochWriteScopeFactory.Create(work, p.Execution);
            var entry = await Cost.AppendEpochEntryAsync(work, scope, e, Avg.Id, W1.Id, CostEntryKind.Receipt, 1, D2, 10m, 200m);
            Assert.True(entry > 0);
            return await PositionOf(work, Avg, W1);
        });
        Assert.Null(error);
        Assert.Equal(("2026-03-12", 3L, 16m, 260m), pos);                        // GREATEST: 11 March never lowers 12 March; quantity and value moved exactly
        var after = await Pos(Avg);
        Assert.Equal((6m, 60m), (after.Quantity, after.Value));                  // the probe rolled it back
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresRoleFact]
    public async Task A02_a_scope_without_a_member_row_of_this_transaction_is_refused_with_the_ordinary_code_and_writes_nothing()
    {
        var p = await History();
        // no member row at all
        var (_, e1) = await Inside<long>(p, member: false, (work, e) => Cost.AppendEpochEntryAsync(work, EpochWriteScope.EpochWriteScopeFactory.Create(work, p.Execution), e, Avg.Id, W1.Id, CostEntryKind.Receipt, 1, D2, 10m, 200m));
        Assert.Equal("backdated_not_supported", Assert.IsType<CostingException>(e1).Code);
        // a member row of the execution, but the scope names another execution: the scope is intent, the database decides
        var (_, e2) = await Inside<long>(p, member: true, (work, e) => Cost.AppendEpochEntryAsync(work, EpochWriteScope.EpochWriteScopeFactory.Create(work, Guid.NewGuid()), e, Avg.Id, W1.Id, CostEntryKind.Receipt, 1, D2, 10m, 200m));
        Assert.Equal("backdated_not_supported", Assert.IsType<CostingException>(e2).Code);
        // an operation that is a member of ANOTHER operation's place: a second operation of the same transaction without its own member row is refused although the first has one
        var (_, e3) = await Inside<long>(p, member: true, async (work, e) =>
        {
            var scope = EpochWriteScope.EpochWriteScopeFactory.Create(work, p.Execution);
            var other = Guid.NewGuid();
            await using (var cmd = new NpgsqlCommand(Op(other, 1, D2), work.Connection, work.Transaction)) await cmd.ExecuteNonQueryAsync();
            return await Cost.AppendEpochEntryAsync(work, scope, other, Avg.Id, W1.Id, CostEntryKind.Receipt, 1, D2, 1m, 10m);
        });
        Assert.Equal("backdated_not_supported", Assert.IsType<CostingException>(e3).Code);
        Assert.Equal((6m, 60m), ((await Pos(Avg)).Quantity, (await Pos(Avg)).Value));
    }

    [PostgresRoleFact]
    public async Task A03_a_scope_created_for_another_transaction_or_used_after_its_transaction_ended_is_refused()
    {
        var p = await History();
        CompanyAuditedWork? staleWork = null; EpochWriteScope? stale = null;
        await Assert.ThrowsAsync<Probe>(() => RuntimeTx.ExecuteAsync<int>(Company.Id, work => { staleWork = work; stale = EpochWriteScope.EpochWriteScopeFactory.Create(work, p.Execution); throw new Probe(); }));   // rolled back: the transaction has ended
        // used after its transaction ended (with the stale unit of work, and with a scope of the ended transaction inside a new one)
        var ended = await Assert.ThrowsAsync<CostingException>(() => Cost.AppendEpochEntryAsync(staleWork!, stale!, Guid.NewGuid(), Avg.Id, W1.Id, CostEntryKind.Receipt, 1, D2, 10m, 200m));
        Assert.Equal("epoch_scope_wrong_transaction", ended.Code);
        var (_, other) = await Inside<long>(p, member: true, (work, e) => Cost.AppendEpochEntryAsync(work, stale!, e, Avg.Id, W1.Id, CostEntryKind.Receipt, 1, D2, 10m, 200m));
        Assert.Equal("epoch_scope_wrong_transaction", Assert.IsType<CostingException>(other).Code);
        // a scope of a second, still OPEN transaction is refused as well (the scope belongs to one unit of work)
        var (_, concurrent) = await Inside<long>(p, member: true, async (work, e) =>
        {
            CostingException? refused = null;
            await Assert.ThrowsAsync<Probe>(() => RuntimeTx.ExecuteAsync<int>(Company.Id, async w2 =>
            {
                var foreign = EpochWriteScope.EpochWriteScopeFactory.Create(w2, p.Execution);
                try { await Cost.AppendEpochEntryAsync(work, foreign, e, Avg.Id, W1.Id, CostEntryKind.Receipt, 1, D2, 10m, 200m); } catch (CostingException ex) { refused = ex; }
                throw new Probe();
            }));
            throw refused!;
        });
        Assert.Equal("epoch_scope_wrong_transaction", Assert.IsType<CostingException>(concurrent).Code);
        Assert.Throws<ArgumentException>(() => EpochWriteScope.EpochWriteScopeFactory.Create(staleWork!, Guid.Empty));
    }

    [PostgresRoleFact]
    public async Task A04_a_first_in_first_out_position_is_refused_fail_closed_until_the_layer_writers_of_the_next_slice()
    {
        var p = await History();
        await ReceiveDoc(Fifo, 5m, 50m, "2026-03-10");
        await IssueDoc(Fifo, 1m, "2026-03-12");
        var (_, error) = await Inside<long>(p, member: true, (work, e) => Cost.AppendEpochEntryAsync(work, EpochWriteScope.EpochWriteScopeFactory.Create(work, p.Execution), e, Fifo.Id, W1.Id, CostEntryKind.Receipt, 1, D2, 1m, 10m));
        Assert.Equal("epoch_position_method_unsupported", Assert.IsType<CostingException>(error).Code);
    }

    [PostgresRoleFact]
    public async Task A05_ordinary_path_pin_the_written_date_equals_the_entry_date_and_a_back_dated_ordinary_request_is_still_refused()
    {
        await PrepareRuntime(executorGrant: true);
        await ReceiveDoc(Avg, 10m, 100m, "2026-03-10");
        Assert.Equal("2026-03-10", await Sql<string>(Scope(PO.LastEffectiveDate, Avg, W1)));
        await IssueDoc(Avg, 4m, "2026-03-12");
        Assert.Equal("2026-03-12", await Sql<string>(Scope(PO.LastEffectiveDate, Avg, W1)));
        await ReceiveDoc(Avg, 1m, 10m, "2026-03-15");
        Assert.Equal("2026-03-15", await Sql<string>(Scope(PO.LastEffectiveDate, Avg, W1)));
        var before = (await Digest(EN.Table), await Digest(PO.Table), await Digest(OP.Table));
        var refused = await Assert.ThrowsAsync<CostingException>(() => Receive(Avg, 1m, 10m, null, D3));
        Assert.Equal("backdated_not_supported", refused.Code);
        Assert.Equal(before, (await Digest(EN.Table), await Digest(PO.Table), await Digest(OP.Table)));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ---- the caller scan (IL, token based, with a positive control): only the executor may reference the factory and the scope constructor

    private static readonly Dictionary<short, System.Reflection.Emit.OpCode> OpCodes = typeof(System.Reflection.Emit.OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (System.Reflection.Emit.OpCode)f.GetValue(null)!).ToDictionary(o => o.Value);

    private const BindingFlags AllMembers = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>Every method or constructor of <paramref name="types"/> whose code references (call, newobj, ldftn, ldtoken, field, type token) the factory type or a constructor of the scope. Unresolvable tokens fail the scan.</summary>
    private static List<(Type Type, string Name)> ReferencesToScopeFactory(IEnumerable<Type> types)
    {
        var scope = typeof(EpochWriteScope); var factory = typeof(EpochWriteScope.EpochWriteScopeFactory);
        var found = new List<(Type Type, string Name)>();
        foreach (var type in types)
            foreach (var method in type.GetMethods(AllMembers).Cast<MethodBase>().Concat(type.GetConstructors(AllMembers)))
            {
                var il = method.GetMethodBody()?.GetILAsByteArray();
                if (il is null) continue;
                var tg = type.IsGenericType ? type.GetGenericArguments() : null; var mg = method.IsGenericMethod ? method.GetGenericArguments() : null;
                for (var i = 0; i < il.Length;)
                {
                    short code = il[i++];
                    if (code == 0xFE) code = (short)(0xFE00 | il[i++]);
                    var op = OpCodes[code];
                    int size = op.OperandType switch
                    {
                        System.Reflection.Emit.OperandType.InlineNone => 0,
                        System.Reflection.Emit.OperandType.ShortInlineBrTarget or System.Reflection.Emit.OperandType.ShortInlineI or System.Reflection.Emit.OperandType.ShortInlineVar => 1,
                        System.Reflection.Emit.OperandType.InlineVar => 2,
                        System.Reflection.Emit.OperandType.InlineI8 or System.Reflection.Emit.OperandType.InlineR => 8,
                        System.Reflection.Emit.OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                        _ => 4,
                    };
                    if (op.OperandType is System.Reflection.Emit.OperandType.InlineMethod or System.Reflection.Emit.OperandType.InlineField or System.Reflection.Emit.OperandType.InlineType or System.Reflection.Emit.OperandType.InlineTok)
                    {
                        var token = BitConverter.ToInt32(il, i);
                        var member = op.OperandType == System.Reflection.Emit.OperandType.InlineType ? method.Module.ResolveType(token, tg, mg)
                            : (MemberInfo?)method.Module.ResolveMember(token, tg, mg);
                        var owner = member as Type ?? member?.DeclaringType;
                        if (owner == factory || (member is ConstructorInfo && owner == scope) || (member is Type t && t == factory))
                            found.Add((type, type.FullName + "." + method.Name));
                    }
                    i += size;
                }
            }
        return found;
    }

    /// <summary>Control: a type that DOES call the factory, so the scan can be shown to see such a reference.</summary>
    private static class ScopeCallerFixture
    {
        internal static object Make(CompanyAuditedWork work) => EpochWriteScope.EpochWriteScopeFactory.Create(work, Guid.NewGuid());
    }

    /// <summary>
    /// The types allowed to reference the factory, by EXACT TYPE IDENTITY (never by name): exactly the executor of slice E3 (<c>CompensationPlanExecutor</c>), added here as a typeof by that slice. A nested or compiler-generated type (closure, async state machine) is judged by its outermost declaring type.
    /// </summary>
    private static readonly Type[] AllowedCallerTypes = [typeof(CompensationPlanExecutor)];

    private static bool IsExecutor(Type caller)
    {
        while (caller.DeclaringType is { } outer) caller = outer;
        return AllowedCallerTypes.Contains(caller);
    }

    /// <summary>Negative control (reviewer mutation M3 of PR 642): not the executor, but a method NAMED like one calls the factory. A name test would let it through; the identity test must refuse it.</summary>
    private static class CostingHelpersMutant
    {
        internal static object CompensationPlanExecutorBypass(CompanyAuditedWork work) => EpochWriteScope.EpochWriteScopeFactory.Create(work, Guid.NewGuid());
    }

    [PostgresFact]
    public void A06_only_the_compensation_plan_executor_references_the_scope_factory_or_the_scope_constructor()
    {
        // positive control: the scan sees the fixture's call
        Assert.NotEmpty(ReferencesToScopeFactory([typeof(ScopeCallerFixture)]));
        // negative control: a name-alike caller that is not an allowed type is an offender (and so is the fixture)
        Assert.Contains(ReferencesToScopeFactory([typeof(CostingHelpersMutant)]), r => !IsExecutor(r.Type) && r.Name.Contains("CompensationPlanExecutorBypass", StringComparison.Ordinal));
        var factory = typeof(EpochWriteScope.EpochWriteScopeFactory);
        Assert.Single(typeof(EpochWriteScope).GetConstructors(AllMembers));
        Assert.True(typeof(EpochWriteScope).GetConstructors(AllMembers).Single().IsPrivate, "the scope constructor is private");
        Assert.True(typeof(EpochWriteScope).IsSealed);
        var assemblies = new[] { typeof(InventoryCostingService).Assembly, typeof(Program).Assembly };
        var types = assemblies.SelectMany(a => a.GetTypes()).Where(t => t != factory).ToList();
        Assert.True(types.Count > 1000, "the scan covers the whole backend");
        var offenders = ReferencesToScopeFactory(types).Where(r => !IsExecutor(r.Type)).Select(r => r.Name).ToList();
        Assert.Empty(offenders);
        // the scan also sees the engine's own use of the scope type and finds NO construction there (it only reads the scope)
        Assert.Empty(ReferencesToScopeFactory([typeof(InventoryCostingService)]));
    }

    [PostgresFact]
    public void A07_the_scope_is_not_a_service_and_holds_exactly_a_transaction_and_an_execution_id()
    {
        var fields = typeof(EpochWriteScope).GetFields(AllMembers).Where(f => !f.IsStatic).Select(f => f.FieldType).OrderBy(t => t.Name).ToList();
        Assert.Equal([typeof(CompanyAuditedWork), typeof(Guid), typeof(NpgsqlTransaction)], fields);
        Assert.Empty(typeof(EpochWriteScope).GetFields(AllMembers).Where(f => f.IsStatic));
    }
    /// <summary>Every method of <paramref name="types"/> whose code calls (or takes the address of) one of <paramref name="targets"/>.</summary>
    private static List<(Type Type, string Name)> CallersOf(IEnumerable<Type> types, IReadOnlyCollection<MethodBase> targets)
    {
        var found = new List<(Type Type, string Name)>();
        foreach (var type in types)
            foreach (var method in type.GetMethods(AllMembers).Cast<MethodBase>().Concat(type.GetConstructors(AllMembers)))
            {
                var il = method.GetMethodBody()?.GetILAsByteArray();
                if (il is null) continue;
                var tg = type.IsGenericType ? type.GetGenericArguments() : null; var mg = method.IsGenericMethod ? method.GetGenericArguments() : null;
                for (var i = 0; i < il.Length;)
                {
                    short code = il[i++];
                    if (code == 0xFE) code = (short)(0xFE00 | il[i++]);
                    var op = OpCodes[code];
                    int size = op.OperandType switch
                    {
                        System.Reflection.Emit.OperandType.InlineNone => 0,
                        System.Reflection.Emit.OperandType.ShortInlineBrTarget or System.Reflection.Emit.OperandType.ShortInlineI or System.Reflection.Emit.OperandType.ShortInlineVar => 1,
                        System.Reflection.Emit.OperandType.InlineVar => 2,
                        System.Reflection.Emit.OperandType.InlineI8 or System.Reflection.Emit.OperandType.InlineR => 8,
                        System.Reflection.Emit.OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                        _ => 4,
                    };
                    if (op.OperandType is System.Reflection.Emit.OperandType.InlineMethod or System.Reflection.Emit.OperandType.InlineTok)
                    {
                        var member = method.Module.ResolveMember(BitConverter.ToInt32(il, i), tg, mg);
                        if (member is MethodBase mb && targets.Contains(mb)) found.Add((type, type.FullName + "." + method.Name + " -> " + mb.Name));
                    }
                    i += size;
                }
            }
        return found;
    }

    private static class WriterCallerFixture
    {
        internal static Task Write(InventoryCostingService costing, CompanyAuditedWork work) => costing.WriteEpochLineageAsync(work, null!, [], new Dictionary<(int, int), long>());
    }

    [PostgresFact]
    public void A08_only_the_executor_calls_the_epoch_writers_and_the_epoch_derivation()
    {
        // E2b review L-4 and plan R2: the callers of the storno/rebook writer, the lineage writer, the guarded entry writer and the pure derivation, by type identity, with a positive control
        var targets = new MethodBase[]
        {
            typeof(InventoryCostingService).GetMethod(nameof(InventoryCostingService.WriteEpochOperationAsync), AllMembers)!,
            typeof(InventoryCostingService).GetMethod(nameof(InventoryCostingService.WriteEpochLineageAsync), AllMembers)!,
            typeof(InventoryCostingService).GetMethod(nameof(InventoryCostingService.AppendEpochEntryAsync), AllMembers)!,
            typeof(EpochSchedule).GetMethod(nameof(EpochSchedule.Derive), AllMembers)!,
            typeof(EpochContent).GetMethod(nameof(EpochContent.Derive), AllMembers)!,
            typeof(EpochText).GetMethod(nameof(EpochText.FromEpoch), AllMembers)!,
        };
        Assert.All(targets, Assert.NotNull);
        Assert.NotEmpty(CallersOf([typeof(WriterCallerFixture)], targets));                                    // positive control
        var assemblies = new[] { typeof(InventoryCostingService).Assembly, typeof(Program).Assembly };
        var types = assemblies.SelectMany(a => a.GetTypes()).Where(t => t != typeof(EpochSchedule) && t != typeof(EpochContent) && t != typeof(EpochText) && !(t.DeclaringType is { } d && (d == typeof(EpochSchedule) || d == typeof(EpochContent) || d == typeof(EpochText)))).ToList();
        var callers = CallersOf(types, targets);
        Assert.Empty(callers.Where(r => !IsExecutor(r.Type)).Select(r => r.Name));
        Assert.Contains(callers, r => IsExecutor(r.Type));                                                    // and the executor does call them
    }
}
