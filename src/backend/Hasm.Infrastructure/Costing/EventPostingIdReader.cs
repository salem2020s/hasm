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
}
