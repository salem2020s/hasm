using System.Collections.Concurrent;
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
/// M-REC-06: observer that turns engine events into <see cref="RecurringAlert"/>s with the existing builder. One alert per (template, cycle, kind) however often the event repeats; the event detail
/// (a failure reason) is deliberately dropped, so no exception text or secret can reach an alert. Never throws.
/// F11 LIMIT (open): the suppression set is PROCESS-LOCAL. It is not durable deduplication: after a restart (or in a second process) the same cycle event is published again, and the set grows with the number of distinct
/// (template, cycle, kind) keys seen by the process. Keys are never evicted, because eviction would let a duplicate alert through; the durable fix is deduplication at the notification sink by the stable
/// <see cref="RecurringAlert.DedupKey"/>, which needs an authorized durable notification sink (none exists in the admitted scope: Cloud request, see docs/evidence/lb-next/n1/PROGRESS.md).
/// </summary>
public sealed class RecurringAlertObserver(IRecurringAlertSink sink) : IRecurringRunObserver
{
    private readonly ConcurrentDictionary<string, byte> _published = new();

    public void Observe(RecurringCycleEvent evt, Guid companyId, Guid templateId, int cycleIndex, string? detail)
    {
        try
        {
            if (RecurringAlertBuilder.KindOf(evt) is not { } kind) return;
            var alert = RecurringAlertBuilder.Build(templateId, cycleIndex, kind);
            if (_published.TryAdd(alert.DedupKey, 0)) sink.Publish(alert);
        }
        catch { /* an observer never changes an outcome */ }
    }
}
