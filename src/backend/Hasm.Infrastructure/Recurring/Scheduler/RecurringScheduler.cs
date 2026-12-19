namespace Hasm.Infrastructure.Recurring.Scheduler;

/// <summary>A held lease. Disposing releases it (idempotent). The lease is a LIVENESS aid only: correctness (no double run) is always the ledger's unique (template, cycle) claim, never the lease.</summary>
public interface IRecurringLease : IAsyncDisposable
{
    string Key { get; }
    string Owner { get; }
    DateTimeOffset ExpiresAtUtc { get; }
}

/// <summary>The lease port of LW-M25 M-A (T-PRT-002; Q-CDF-012). Production has NO implementation in this package: the DB lease is Cloud's (template table 0080 is unauthorized (number per D-659, was 0078)). The in-memory implementation serves tests and a single-process host only.</summary>
public interface IRecurringLeaseStore
{
    /// <summary>Null when another owner holds an unexpired lease on the key. An expired lease is taken over (a crashed worker never blocks a template forever).</summary>
    Task<IRecurringLease?> TryAcquireAsync(string key, string owner, TimeSpan ttl, CancellationToken ct);
}

public sealed class InMemoryRecurringLeaseStore(TimeProvider clock) : IRecurringLeaseStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, (string Owner, DateTimeOffset Expires, long Token)> _held = [];
    private long _token;

    public Task<IRecurringLease?> TryAcquireAsync(string key, string owner, TimeSpan ttl, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(owner) || ttl <= TimeSpan.Zero) return Task.FromResult<IRecurringLease?>(null);
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            if (_held.TryGetValue(key, out var cur) && cur.Expires > now) return Task.FromResult<IRecurringLease?>(null);
            var token = ++_token;
            _held[key] = (owner, now + ttl, token);
            return Task.FromResult<IRecurringLease?>(new Lease(this, key, owner, now + ttl, token));
        }
    }

    public bool IsHeld(string key) { lock (_gate) return _held.TryGetValue(key, out var c) && c.Expires > clock.GetUtcNow(); }

    private void Release(string key, long token) { lock (_gate) { if (_held.TryGetValue(key, out var c) && c.Token == token) _held.Remove(key); } }   // a taken-over lease is never released by its old holder

    private sealed class Lease(InMemoryRecurringLeaseStore owner, string key, string who, DateTimeOffset expires, long token) : IRecurringLease
    {
        private int _released;
        public string Key => key;
        public string Owner => who;
        public DateTimeOffset ExpiresAtUtc => expires;
        public ValueTask DisposeAsync() { if (Interlocked.Exchange(ref _released, 1) == 0) owner.Release(key, token); return ValueTask.CompletedTask; }
    }
}

/// <summary>Deferred (appended last, existing values unchanged): the template was beyond the per-sweep cap and was not touched in this sweep.</summary>
public enum RecurringTemplateOutcome { Ran, LeaseHeldElsewhere, Failed, Deferred }

public sealed record RecurringTemplateReport(Guid TemplateId, RecurringTemplateOutcome Outcome, RecurringPassResult? Pass, string? Detail = null);

/// <summary>The result of one tick: the per-template reports of the sweep and the number of paused templates that were not offered to the engine.</summary>
public sealed record RecurringTickReport(IReadOnlyList<RecurringTemplateReport> Reports, int PausedSkipped);

/// <summary>
/// LW-M25 M-A: one scheduler sweep over a company's templates (INERT, no hosted service, nothing wired). Per template it takes a lease, runs <see cref="RecurringRunEngine.RunDueAsync(Guid, Guid, RecurringTemplateState, TimeZoneInfo?, CancellationToken)"/>
/// and releases the lease. A template whose lease is held elsewhere is reported, never run twice in parallel here; if two workers nevertheless ran the same cycle the ledger's unique (template, cycle) claim makes the second one lose (<see cref="RecurringCycleResult.AlreadyClaimed"/>).
/// One template's failure never stops the others. Paused templates and an unregistered document factory stop inside the engine (nothing is created). The retry ROUTE stays 501 (Cloud); retry here is only the engine's bounded automatic attempts.
/// </summary>
public sealed class RecurringScheduler(RecurringRunEngine engine, IRecurringLeaseStore leases, string workerId, TimeSpan? leaseTtl = null, int maxTemplatesPerSweep = 200)
{
    private readonly TimeSpan _ttl = leaseTtl ?? TimeSpan.FromMinutes(5);
    public const string LeaseKeyPrefix = "recurring:";
    public const string DeferredDetail = "sweep_cap_reached";
    public const string NullTemplateDetail = "null_template";

    public static string LeaseKey(Guid companyId, Guid templateId) => $"{LeaseKeyPrefix}{companyId:N}:{templateId:N}";

    // In-process fairness only (no durable cursor, no invented policy): templates reported Deferred by the previous tick are offered first in the next one.
    private readonly object _tickGate = new();
    private List<Guid> _deferredLastTick = [];

    /// <summary>
    /// One scheduler TICK over the stored templates (N1-T4): loads them from the template port, leaves paused templates alone (no lease, no engine call; counted in <see cref="RecurringTickReport.PausedSkipped"/>),
    /// offers previously deferred templates first, then runs <see cref="SweepAsync"/>. The engine must be built over <c>RecurringTemplateService.GuardedRunStore</c> so claims and retries obey pause and skip (0079 triggers). The catch-up window
    /// and the 30-minute stale claim are engine policy (<see cref="RecurringRunPolicy"/>); nothing here creates a document.
    /// </summary>
    public async Task<RecurringTickReport> TickAsync(Guid actor, Guid companyId, Template.IRecurringTemplateStore store, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        var all = await store.ListAsync(ct);
        var active = all.Where(t => !t.Paused).ToList();
        List<Guid> previous; lock (_tickGate) previous = _deferredLastTick;
        // previously deferred templates keep their deferral order (so a template at the back of the queue is never re-deferred behind one that already ran), the rest by creation
        var ordered = active.OrderBy(t => previous.IndexOf(t.Id) is var i and >= 0 ? i : int.MaxValue).ThenBy(t => t.CreatedAtUtc).ThenBy(t => t.Id).Select(t => t.ToState()).ToList();
        var reports = await SweepAsync(actor, companyId, ordered, ct);
        lock (_tickGate) _deferredLastTick = reports.Where(r => r.Outcome == RecurringTemplateOutcome.Deferred).Select(r => r.TemplateId).ToList();
        return new RecurringTickReport(reports, all.Count - active.Count);
    }

    public async Task<IReadOnlyList<RecurringTemplateReport>> SweepAsync(Guid actor, Guid companyId, IReadOnlyList<RecurringTemplateState> templates, CancellationToken ct = default)
    {
        var reports = new List<RecurringTemplateReport>();
        if (actor == Guid.Empty || companyId == Guid.Empty || templates is null || string.IsNullOrWhiteSpace(workerId) || _ttl <= TimeSpan.Zero) return reports;
        var cap = Math.Max(0, maxTemplatesPerSweep);
        for (var i = 0; i < templates.Count; i++)
        {
            var template = templates[i];
            // a null element has no identity: report it as Failed (Guid.Empty) and continue; it never reaches a lease or the engine and never throws
            if (template is null) { reports.Add(new(Guid.Empty, RecurringTemplateOutcome.Failed, null, NullTemplateDetail)); continue; }
            // starvation note: the cap is positional. The scheduler keeps no durable cursor (no policy invented here), so fairness across sweeps is the CALLER's: re-offer Deferred templates first (see the Deferred report), as the existing deferral test does.
            if (i >= cap)
            {
                // beyond the per-sweep cap: visible in the report, no lease, no engine call, no ledger claim; the next sweep decides (no durable policy here)
                reports.Add(new(template.TemplateId, RecurringTemplateOutcome.Deferred, null, DeferredDetail));
                continue;
            }
            ct.ThrowIfCancellationRequested();
            try
            {
                await using var lease = await leases.TryAcquireAsync(LeaseKey(companyId, template.TemplateId), workerId, _ttl, ct);
                if (lease is null) { reports.Add(new(template.TemplateId, RecurringTemplateOutcome.LeaseHeldElsewhere, null)); continue; }
                reports.Add(new(template.TemplateId, RecurringTemplateOutcome.Ran, await engine.RunDueAsync(actor, companyId, template, null, ct)));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { reports.Add(new(template.TemplateId, RecurringTemplateOutcome.Failed, null, ex.GetType().Name)); }   // the type only, never the message (it may carry data)
        }
        return reports;
    }
}
