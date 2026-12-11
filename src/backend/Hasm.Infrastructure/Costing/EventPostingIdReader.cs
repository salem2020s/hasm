using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CX = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecution;

namespace Hasm.Infrastructure.Costing;

/// <summary>
/// Phase 3.8D slice E2b: reads the posting id the execution row of THIS transaction names (read, never chosen). The executor's own event posting is that posting (the database rule of company migration 0036: a plan-bound
/// document is posted only by the execution of that plan). The scope must belong to this unit of work; an execution row that is not of this transaction is refused fail closed (<c>epoch_execution_missing</c>). No caller outside
/// the event posting; kept in its own file of the internal engine area so that the posting service names none of the plan types.
/// </summary>
internal static class EventPostingIdReader
{
    internal static async Task<Guid> ReadAsync(CompanyAuditedWork work, EpochWriteScope scope, CancellationToken ct)
    {
        scope.RequireTransaction(work);
        await using var q = new NpgsqlCommand($"SELECT {CX.PostingId} FROM {CX.Table} WHERE {CX.Id} = @x AND {CX.CreatedXact} = pg_current_xact_id()", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("x", scope.ExecutionId);
        return await q.ExecuteScalarAsync(ct) is Guid id ? id : throw new CostingException("epoch_execution_missing");
    }

    /// <summary>
    /// Phase 3.8D slice E3 (review L-3 of PR 689, the key and source override carried ONLY by the scope): the identity of the executor's event cost operation as the signed epoch text names it (E1b <c>FromEpoch</c> of the epoch text type,
    /// re-read at commit by company migration 0043): key <c>epoch:&lt;plan&gt;:2</c>, source type <c>stock-posting</c>, source id = the posting id the execution row of THIS transaction names. Both ids are READ from that row, never
    /// supplied by a caller; no execution row of this transaction: <c>epoch_execution_missing</c>. Every ordinary posting (no scope) keeps its own key and source.
    /// </summary>
    internal static async Task<(CostingSource Source, string Key)> EventIdentityAsync(CompanyAuditedWork work, EpochWriteScope scope, CancellationToken ct)
    {
        scope.RequireTransaction(work);
        await using var q = new NpgsqlCommand($"SELECT {CX.PlanId}, {CX.PostingId} FROM {CX.Table} WHERE {CX.Id} = @x AND {CX.CreatedXact} = pg_current_xact_id()", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("x", scope.ExecutionId);
        await using var r = await q.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) throw new CostingException("epoch_execution_missing");
        var plan = r.GetGuid(0); var posting = r.GetGuid(1);
        return (new CostingSource("stock-posting", posting), "epoch:" + plan.ToString("D", System.Globalization.CultureInfo.InvariantCulture) + ":2");
    }
}
