using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Infrastructure.Commercial;

/// <summary>
/// The counting hook of the Trial limit (docs/PHASE-3.13.md section 7; owner decision D-215, OD-12/T-2). Contract: called INSIDE the posting transaction (<paramref name="work"/>), once per unique, user-originated business event at its first
/// successful posting, keyed by (<paramref name="kind"/>, <paramref name="sourceId"/>); a repeated key is a replay and must not count again (an implementation is idempotent per key); never called for an automatic journal, a replay epoch or any other
/// system-generated entry. FAIL CLOSED: an exception from the counter propagates out of the caller's transaction, which then commits nothing. The registered implementation is a no-op until Phase 4.2 defines the Trial unit (OD-12);
/// 3.13-S3a delivers the interface and the no-op only, with NO call site. Which kinds (a return, a reversal, a delivery and its later invoice) are counted is open question O-4 and is not decided here.
/// </summary>
public interface IPostedBusinessTransactionCounter
{
    Task RecordOnceAsync(CompanyAuditedWork work, string kind, Guid sourceId, CancellationToken ct = default);
}

/// <summary>The registered counter: validates its arguments (a blank kind or an empty source id is a programming error and fails closed) and does NOTHING else: no persistence, no state, no audit event.</summary>
public sealed class NoOpPostedBusinessTransactionCounter : IPostedBusinessTransactionCounter
{
    public Task RecordOnceAsync(CompanyAuditedWork work, string kind, Guid sourceId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        if (sourceId == Guid.Empty) throw new ArgumentException("A source id is required.", nameof(sourceId));
        return Task.CompletedTask;
    }
}
