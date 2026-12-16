using Hasm.Infrastructure.Recurring.Alerts;
using Hasm.Infrastructure.Recurring.Cycle;
using Hasm.Infrastructure.Recurring.Policy;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Recurring;

/// <summary>
/// M-REC-03: the company's recurring draft policy: which document types a template may produce, which payment/transfer types are always refused, and the gate mode.
/// Auto-approval and auto-posting are carried only so that they can be REFUSED (OQ-B2-1); there is no way to enable them. Evaluates through <see cref="RecurringDocumentEligibility"/>, the single decision.
/// </summary>
public sealed class RecurringDraftPolicy
{
    private readonly IReadOnlySet<string> _registered;
    private readonly IReadOnlySet<string> _denied;

    public RecurringDraftPolicy(IEnumerable<string> registeredTypes, IEnumerable<string> paymentDenyList, RecurringGateMode mode = RecurringGateMode.DraftOnly)
    {
        ArgumentNullException.ThrowIfNull(registeredTypes); ArgumentNullException.ThrowIfNull(paymentDenyList);
        _registered = registeredTypes.ToHashSet(StringComparer.Ordinal);
        _denied = paymentDenyList.ToHashSet(StringComparer.Ordinal);
        Mode = mode;
    }

    public RecurringGateMode Mode { get; }
    public bool HasRegisteredTypes => _registered.Count > 0;

    public RecurringEligibilityVerdict Evaluate(string? documentType) =>
        RecurringDocumentEligibility.Evaluate(new RecurringEligibilityRequest(documentType, Mode), _registered, _denied);
}

/// <summary>The draft-request contract a registered document module implements. It receives the claimed cycle, the immutable snapshot and the gate mode; it must create a DRAFT (or submit into approval) only, idempotently by <c>Request.IdempotencyKey</c>.</summary>
public sealed record RecurringDraftCommand(RecurringDocumentRequest Request, RecurringCycleSnapshot Snapshot, RecurringGateMode Mode);

public interface IRecurringDraftPort
{
    Task<RecurringDocumentOutcome> CreateDraftAsync(RecurringDraftCommand command, CancellationToken ct);
}

public enum RecurringSnapshotCheck { Recorded, Matches, Changed }

/// <summary>
/// M-REC-06 durable-linkage port: remembers the snapshot hash a cycle was FIRST generated from, so a retry or stale-claim replay can never silently build the cycle from changed content.
/// No durable implementation exists (the 0079/0073 schema has no snapshot column): see docs/evidence/lb-next/n1/REQUEST-cycle-snapshot-persistence.md. Without one the workflow refuses every replay (fail closed).
/// </summary>
public interface IRecurringSnapshotRegistry
{
    Task<RecurringSnapshotCheck> RecordOrVerifyAsync(Guid templateId, int cycleIndex, string sha256, CancellationToken ct);
}

/// <summary>Process-local registry for tests and single-process composition; NOT durable.</summary>
public sealed class InMemoryRecurringSnapshotRegistry : IRecurringSnapshotRegistry
{
    private readonly object _gate = new();
    private readonly Dictionary<(Guid, int), string> _seen = new();

    public Task<RecurringSnapshotCheck> RecordOrVerifyAsync(Guid templateId, int cycleIndex, string sha256, CancellationToken ct)
    {
        lock (_gate)
        {
            if (!_seen.TryGetValue((templateId, cycleIndex), out var first)) { _seen[(templateId, cycleIndex)] = sha256; return Task.FromResult(RecurringSnapshotCheck.Recorded); }
            return Task.FromResult(first == sha256 ? RecurringSnapshotCheck.Matches : RecurringSnapshotCheck.Changed);
        }
    }
}

/// <summary>
/// M-REC-03/06: the <see cref="IRecurringDocumentFactory"/> the run engine uses. It re-reads the template (store is company-scoped), refuses by <see cref="RecurringDraftPolicy"/> (unknown/payment type, auto flags),
/// builds the cycle snapshot, checks it against the registry, and only then asks the draft port. Every refusal is a stable code (never an exception text). INERT: not registered anywhere.
/// A first attempt may proceed without a registry only when <paramref name="allowUnrecordedFirstAttempt"/> is true; any replay (Attempt &gt; 1) without a registry is refused.
/// </summary>
public sealed class EligibleRecurringDocumentFactory(
    IRecurringTemplateStore templates, RecurringDraftPolicy policy, IRecurringDraftPort? port,
    IRecurringSnapshotRegistry? registry = null, bool allowUnrecordedFirstAttempt = false) : IRecurringDocumentFactory
{
    public const string TemplateNotFound = "recurring_factory_template_not_found";
    public const string SnapshotChanged = "recurring_cycle_snapshot_changed";
    public const string SnapshotNotDurable = "recurring_cycle_snapshot_not_durable";
    public const string SnapshotInvalid = "recurring_cycle_snapshot_invalid";
    public const string DraftNotCreated = "recurring_draft_not_created";
    public const string DraftOnlyViolation = "recurring_draft_type_mismatch";

    public bool IsRegistered => port is not null && policy.HasRegisteredTypes;

    public async Task<RecurringDocumentOutcome> CreateAsync(RecurringDocumentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsRegistered) return RecurringDocumentOutcome.Failure("recurring_factory_not_registered");
        var t = await templates.GetAsync(request.TemplateId, ct);
        if (t is null) return RecurringDocumentOutcome.Failure(TemplateNotFound);
        var verdict = policy.Evaluate(t.DocumentType);
        if (!verdict.Allowed) return RecurringDocumentOutcome.Failure(verdict.Code ?? RecurringDocumentEligibility.TypeNotRegistered);

        RecurringCycleSnapshot snap;
        try { snap = RecurringCycleSnapshot.Create(t, request.CycleIndex); }
        catch (ArgumentException) { return RecurringDocumentOutcome.Failure(SnapshotInvalid); }

        if (registry is null)
        {
            if (request.Attempt > 1 || !allowUnrecordedFirstAttempt) return RecurringDocumentOutcome.Failure(SnapshotNotDurable);
        }
        else if (await registry.RecordOrVerifyAsync(t.Id, request.CycleIndex, snap.Sha256, ct) == RecurringSnapshotCheck.Changed)
            return RecurringDocumentOutcome.Failure(SnapshotChanged);

        var outcome = await port!.CreateDraftAsync(new RecurringDraftCommand(request, snap, verdict.Mode), ct);
        if (outcome is { Succeeded: true, DocumentType: { Length: > 0 } dt, DocumentId: { } id } && id != Guid.Empty)
            return dt == t.DocumentType ? outcome : RecurringDocumentOutcome.Failure(DraftOnlyViolation);
        return RecurringDocumentOutcome.Failure(outcome.FailureReason ?? DraftNotCreated);
    }
}

/// <summary>Where an alert goes. Message delivery is outside this module (SRS 12): a sink only receives the record.</summary>
public interface IRecurringAlertSink
{
    void Publish(RecurringAlert alert);
}

/// <summary>
/// Bounded, process-local, thread-safe "already published" set with first-in-first-out eviction. INTERIM FLOOD GUARD ONLY (owner decision D-673): it is lost on restart and an evicted key may alert again; it is NOT a durable
/// once-per-key claim, there is NO table and NO claim of durable delivery. The durable direction is a derived Inbox projection (Cloud/Codex, N-10a). Eviction rule: only the OLDEST key is dropped when the set is full, so a key is
/// never suppressed because of a DIFFERENT key; the worst case is that an old evicted key may alert once more. Memory is O(capacity).
/// </summary>
public sealed class BoundedDedupSet(int capacity = BoundedDedupSet.DefaultCapacity)
{
    public const int DefaultCapacity = 10_000;
    private readonly object _gate = new();
    private readonly Dictionary<string, LinkedListNode<string>> _nodes = [];
    private readonly LinkedList<string> _order = new();
    private readonly int _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));

    public int Count { get { lock (_gate) return _nodes.Count; } }

    /// <summary>Entries held in the eviction queue (always equal to <see cref="Count"/>: Remove unlinks its entry, so repeated add/remove cycles never grow the structure).</summary>
    public int QueueLength { get { lock (_gate) return _order.Count; } }

    /// <summary>True when the key was not present (it is now); evicts the oldest key when full.</summary>
    public bool TryAdd(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock (_gate)
        {
            if (_nodes.ContainsKey(key)) return false;
            _nodes[key] = _order.AddLast(key);
            while (_nodes.Count > _capacity) { var oldest = _order.First!; _order.RemoveFirst(); _nodes.Remove(oldest.Value); }
            return true;
        }
    }

    /// <summary>Forgets a key (used when the publish failed, so a later event can try again). Its queue entry is unlinked at once, so a re-added key is never evicted early by a stale entry and the structure stays bounded.</summary>
    public void Remove(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock (_gate) { if (_nodes.Remove(key, out var node)) _order.Remove(node); }
    }
}

/// <summary>
/// M-REC-06: observer that turns engine events into <see cref="RecurringAlert"/>s with the existing builder. One alert per (template, cycle, kind) while the key stays in the BOUNDED process-local set (it was an unbounded dictionary);
/// the event detail (a failure reason) is deliberately dropped, so no exception text or secret can reach an alert. A key whose publish failed is forgotten so it can be retried. Never throws.
/// F11 stays INTERIM (D-673): a flood guard only, process-local and lost on restart; not durable deduplication and not durable delivery (N-10a, derived Inbox projection is the Cloud/Codex direction).
/// </summary>
public sealed class RecurringAlertObserver(IRecurringAlertSink sink, BoundedDedupSet? published = null) : IRecurringRunObserver
{
    private readonly BoundedDedupSet _published = published ?? new BoundedDedupSet();

    public void Observe(RecurringCycleEvent evt, Guid companyId, Guid templateId, int cycleIndex, string? detail)
    {
        string? added = null;
        try
        {
            if (RecurringAlertBuilder.KindOf(evt) is not { } kind) return;
            var alert = RecurringAlertBuilder.Build(templateId, cycleIndex, kind);
            if (!_published.TryAdd(alert.DedupKey)) return;
            added = alert.DedupKey;
            sink.Publish(alert);
        }
        catch { if (added is not null) _published.Remove(added); /* an observer never changes an outcome */ }
    }
}
