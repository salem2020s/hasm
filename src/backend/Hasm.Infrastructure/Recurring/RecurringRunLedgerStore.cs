using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Recurring;

/// <summary>Adapter of the PostgreSQL ledger service to the engine's store seam. No logic of its own; the ledger service owns authorization-free persistence, idempotency and audit. Unwired.</summary>
public sealed class RecurringRunLedgerStore(RecurringRunLedgerService ledger) : IRecurringRunStore
{
    public Task<IReadOnlyList<RecurringRunView>> ListAsync(Guid companyId, Guid templateId, CancellationToken ct) => ledger.ListAsync(companyId, templateId, ct);
    public Task<ConfigResult<RecurringRunClaim>> ClaimAsync(Guid actor, Guid companyId, Guid templateId, RecurrenceRule rule, int cycleIndex, DateOnly today, CancellationToken ct) => ledger.ClaimAsync(actor, companyId, templateId, rule, cycleIndex, today, ct);
    public Task<ConfigResult<RecurringRunView>> CompleteAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, string documentType, Guid documentId, CancellationToken ct) => ledger.CompleteAsync(actor, companyId, runId, expectedRevision, documentType, documentId, ct);
    public Task<ConfigResult<RecurringRunView>> FailAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, string reason, CancellationToken ct) => ledger.FailAsync(actor, companyId, runId, expectedRevision, reason, ct);
    public Task<ConfigResult<RecurringRunView>> RetryAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, CancellationToken ct) => ledger.RetryAsync(actor, companyId, runId, expectedRevision, ct);
}
