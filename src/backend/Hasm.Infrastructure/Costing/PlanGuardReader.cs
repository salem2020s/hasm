using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlan;
using CX = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecution;
using EM = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochMember;
using EL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochEntryLineage;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;

namespace Hasm.Infrastructure.Costing;

/// <summary>
/// Phase 3.8D executor slice E2c (existing-path changes 4 to 6): the application-level answers that company migration 0036 already enforces in the database, given BEFORE any write so that the caller receives a stable code
/// and nothing is written. The database rules stay the backstop and are never relaxed. Every lookup is one indexed read of a table that is EMPTY until a plan or an epoch exists, so an ordinary request returns exactly what
/// it returned before. Kept in its own file of the engine area so that the posting and reversal services name none of the plan tables.
/// </summary>
internal static class PlanGuardReader
{
    internal const string DocumentBoundToPlan = "document_bound_to_plan";
    internal const string OperationRewrittenByEpoch = "operation_rewritten_by_epoch";
    internal const string PlanOnEpochPosition = "plan_on_epoch_position";

    /// <summary>SQL fragment: true when the operation named by <paramref name="operationColumn"/> is an epoch member (any role). Used by readers inside an existing query, so no extra command is spent.</summary>
    internal static string IsEpochMemberSql(string operationColumn) => $"EXISTS(SELECT 1 FROM {EM.Table} gm WHERE gm.{EM.OperationId}={operationColumn})";

    /// <summary>
    /// Change 4 (N13): a stock document bound to a PROPOSED or APPROVED plan is posted only by the execution of that plan. Refused with <c>document_bound_to_plan</c> unless the call carries the
    /// <see cref="EpochWriteScope"/> of the execution of THAT plan, written in THIS transaction (the condition of the database trigger); a scope of another plan's execution, of another transaction, or no scope does not lift the refusal.
    /// </summary>
    internal static async Task RequireDocumentPostableAsync(CompanyAuditedWork work, Guid documentId, EpochWriteScope? scope, CancellationToken ct)
    {
        Guid? plan;
        await using (var q = new NpgsqlCommand($"SELECT {CP.Id} FROM {CP.Table} WHERE {CP.DocumentId} = @d AND {CP.Status} IN (1, 2)", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("d", documentId);
            plan = await q.ExecuteScalarAsync(ct) as Guid?;
        }
        if (plan is null) return;
        if (scope is not null)
        {
            scope.RequireTransaction(work);
            await using var q = new NpgsqlCommand($"SELECT 1 FROM {CX.Table} WHERE {CX.Id} = @x AND {CX.PlanId} = @p AND {CX.CreatedXact} = pg_current_xact_id()", work.Connection, work.Transaction);
            q.Parameters.AddWithValue("x", scope.ExecutionId); q.Parameters.AddWithValue("p", plan.Value);
            if (await q.ExecuteScalarAsync(ct) is not null) return;
        }
        throw new CostingException(DocumentBoundToPlan);
    }

    /// <summary>Change 5 (N14, N27): an operation that is an epoch member, or that has entries taken back by an epoch storno, is never reversed. Refused with <c>operation_rewritten_by_epoch</c> before any lock or write.</summary>
    internal static async Task RequireReversibleAsync(CompanyAuditedWork work, Guid operationId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(
            $"SELECT EXISTS(SELECT 1 FROM {EM.Table} m WHERE m.{EM.OperationId} = @o) OR EXISTS(SELECT 1 FROM {EL.Table} l JOIN {CE.Table} e ON e.{CE.Id} = l.{EL.OriginalEntryId} WHERE e.{CE.OperationId} = @o)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("o", operationId);
        if ((bool)(await q.ExecuteScalarAsync(ct))!) throw new CostingException(OperationRewrittenByEpoch);
    }
}
