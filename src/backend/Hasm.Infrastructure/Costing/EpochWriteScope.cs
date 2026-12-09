using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using EM = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochMember;
using CX = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecution;

namespace Hasm.Infrastructure.Costing;

/// <summary>
/// Phase 3.8D executor slice E2a: the statement of intent that lets the costing engine consider a back-dated entry for ONE execution, in ONE transaction (executor plan, E2a). The scope alone never opens anything:
/// for every back-dated entry the engine also re-reads, in the database, that the entry's operation is an epoch member of this very execution written in THIS transaction (the condition company migration 0036
/// enforces independently). No member row: the barrier answers <c>backdated_not_supported</c> exactly as today.
/// <para><b>Unforgeable by construction.</b> The constructor is private; the only way to obtain a scope is <see cref="EpochWriteScopeFactory.Create"/>, which binds it to one unit of work (one connection, one
/// transaction) and one execution id. The engine compares the bound transaction with the transaction of every call and refuses any other (<c>epoch_scope_wrong_transaction</c>), and refuses a scope whose transaction has
/// ended. Only the executor (<c>CompensationPlanExecutor</c>, slice E3, and its nested types) may call the factory: a caller scan in <c>PlanExecutionEpochScopeTests</c> enforces that on the compiled code, not by convention.
/// Nothing calls it yet, so nothing in production can open the exception.</para>
/// </summary>
internal sealed class EpochWriteScope
{
    /// <summary>The unit of work (one per transaction) the scope is bound to. Npgsql REUSES its transaction object for the next transaction of a pooled connection, so the transaction reference alone is not an identity.</summary>
    internal CompanyAuditedWork Work { get; }
    internal NpgsqlTransaction Transaction { get; }
    internal Guid ExecutionId { get; }

    private EpochWriteScope(CompanyAuditedWork work, Guid executionId) { Work = work; Transaction = work.Transaction; ExecutionId = executionId; }

    /// <summary>The only way to obtain a scope. Nested, so that the private constructor stays private; the IL caller scan allows only the executor to reference this type.</summary>
    internal static class EpochWriteScopeFactory
    {
        internal static EpochWriteScope Create(CompanyAuditedWork work, Guid executionId)
        {
            ArgumentNullException.ThrowIfNull(work);
            if (executionId == Guid.Empty) throw new ArgumentException("an execution id is required", nameof(executionId));
            return new EpochWriteScope(work, executionId);
        }
    }

    /// <summary>Refuses a scope that was created for another transaction, or whose transaction has ended. Called by the engine for every call that carries a scope.</summary>
    internal void RequireTransaction(CompanyAuditedWork work)
    {
        if (!ReferenceEquals(Work, work) || !ReferenceEquals(Transaction, work.Transaction) || !ReferenceEquals(LiveConnection(Transaction), work.Connection))
            throw new CostingException("epoch_scope_wrong_transaction");
    }

    /// <summary>The connection of a transaction that is still running; null once it ended (a completed or disposed Npgsql transaction has no connection, or throws when asked).</summary>
    private static NpgsqlConnection? LiveConnection(NpgsqlTransaction transaction)
    {
        try { return transaction.Connection; }
        catch (ObjectDisposedException) { return null; }
    }

    /// <summary>
    /// Phase 3.8D E2a, the database condition re-read for EVERY back-dated entry of a call that carries a scope: the entry's operation is an epoch member of the scope's execution, and that execution was written in THIS
    /// transaction (the same <c>created_xact</c> binding that company migration 0036 enforces). The scope is a statement of intent, never evidence. One indexed query by operation id.
    /// </summary>
    internal async Task<bool> IsMemberOfThisExecutionAsync(CompanyAuditedWork work, Guid operationId, CancellationToken ct)
    {
        RequireTransaction(work);
        await using var q = new NpgsqlCommand(
            $"SELECT 1 FROM {EM.Table} m JOIN {CX.Table} x ON x.{CX.Id} = m.{EM.ExecutionId} WHERE m.{EM.OperationId} = @o AND m.{EM.ExecutionId} = @e AND x.{CX.CreatedXact} = pg_current_xact_id()", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("o", operationId); q.Parameters.AddWithValue("e", ExecutionId);
        return await q.ExecuteScalarAsync(ct) is not null;
    }
}
