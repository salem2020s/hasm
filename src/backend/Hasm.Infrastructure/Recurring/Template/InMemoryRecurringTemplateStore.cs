using System.Collections.Concurrent;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Recurring.Template;

/// <summary>In-memory template store mirroring the 0079 candidate (CHECKs, INSERT/UPDATE trigger, delete refusal, skip insert-only) for tests and local composition. INERT: nothing registers it. A per-template lock stands for the row lock; a unit that throws is rolled back.</summary>
public sealed class InMemoryRecurringTemplateStore(TimeProvider? clock = null) : IRecurringTemplateStore
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly object _gate = new();
    private readonly Dictionary<Guid, RecurringTemplate> _templates = new();
    private readonly Dictionary<(Guid, int), RecurringSkip> _skips = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _locks = new();

    private static void Check(RecurringTemplate t)
    {
        // k_c20a701b
        if (t.Revision < 1 || !Enum.IsDefined(t.Unit) || t.Every is < 1 or > RecurringTemplateValidator.MaxEvery || (t.End is { } e && e < t.Start)
            || t.DocumentType is null || !System.Text.RegularExpressions.Regex.IsMatch(t.DocumentType, "^[a-z][a-z0-9_]{0,63}$")
            || t.PayloadRef is null || t.PayloadRef != t.PayloadRef.Trim() || t.PayloadRef.Length is < 1 or > RecurringTemplateValidator.MaxPayloadRef
            || t.TimeZoneId is null || t.TimeZoneId != t.TimeZoneId.Trim() || t.TimeZoneId.Length is < 1 or > RecurringTemplateValidator.MaxTimeZone)
            throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.CheckConstraint);
        // k_3140cc1b
        if (!RecurringTemplateValidator.PauseShapeValid(t)) throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.PauseShape);
    }

    public Task<bool> InsertAsync(RecurringTemplate t, CancellationToken ct)
    {
        lock (_gate)
        {
            Check(t);
            if (t.Revision != 1) throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.StartsAtRevisionOne);
            if (_templates.ContainsKey(t.Id)) return Task.FromResult(false);
            _templates[t.Id] = t; return Task.FromResult(true);
        }
    }

    public Task<RecurringTemplate?> GetAsync(Guid id, CancellationToken ct) { lock (_gate) return Task.FromResult(_templates.GetValueOrDefault(id)); }

    public Task<IReadOnlyList<RecurringTemplate>> ListAsync(CancellationToken ct) { lock (_gate) return Task.FromResult<IReadOnlyList<RecurringTemplate>>(_templates.Values.OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).ToList()); }

    private ConfigResult<RecurringTemplate> ReplaceLocked(RecurringTemplate next, long expectedRevision)
    {
        lock (_gate)
        {
            if (!_templates.TryGetValue(next.Id, out var cur)) return ConfigResult<RecurringTemplate>.Fail(ConfigStatus.NotFound, RecurringTemplateCodes.NotFound);
            if (cur.Revision != expectedRevision) return ConfigResult<RecurringTemplate>.Fail(ConfigStatus.PreconditionFailed, RecurringTemplateCodes.RevisionMismatch, cur.Revision);
            Check(next);
            if (!cur.FrozenColumnsEqual(next)) throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.FrozenColumns);
            if (next.Revision != cur.Revision + 1) throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.RevisionAdvancesByOne);
            _templates[next.Id] = next; return ConfigResult<RecurringTemplate>.Ok(next);
        }
    }

    public async Task<ConfigResult<RecurringTemplate>> ReplaceAsync(RecurringTemplate next, long expectedRevision, CancellationToken ct)
    {
        // an UPDATE takes the row lock like the skip does (NO KEY UPDATE) and so waits for a claim or skip of the same template
        var sem = _locks.GetOrAdd(next.Id, _ => new SemaphoreSlim(1, 1));
        await sem.WaitAsync(ct);
        try { return ReplaceLocked(next, expectedRevision); }
        finally { sem.Release(); }
    }

    public async Task<T> WithTemplateLockAsync<T>(Guid templateId, RecurringTemplateLockMode mode, Func<IRecurringTemplateUnit, Task<T>> work, CancellationToken ct)
    {
        var sem = _locks.GetOrAdd(templateId, _ => new SemaphoreSlim(1, 1));
        await sem.WaitAsync(ct);
        try
        {
            List<RecurringSkip> before; RecurringTemplate? rowBefore;
            lock (_gate) { before = _skips.Values.Where(x => x.TemplateId == templateId).ToList(); rowBefore = _templates.GetValueOrDefault(templateId); }
            try { return await work(new Unit(this, templateId, mode, _clock.GetUtcNow())); }
            catch
            {
                // the unit only writes skips of THIS template (locked): restore exactly those
                lock (_gate) { foreach (var k in _skips.Keys.Where(k => k.Item1 == templateId).ToList()) _skips.Remove(k); foreach (var x in before) _skips[(x.TemplateId, x.CycleIndex)] = x; if (rowBefore is not null) _templates[templateId] = rowBefore; }
                throw;
            }
        }
        finally { sem.Release(); }
    }

    public Task<IReadOnlyList<RecurringSkip>> ListSkipsAsync(Guid templateId, CancellationToken ct)
    { lock (_gate) return Task.FromResult<IReadOnlyList<RecurringSkip>>(_skips.Values.Where(s => s.TemplateId == templateId).OrderBy(s => s.CycleIndex).ToList()); }

    public Task DeleteAsync(Guid id, CancellationToken ct) => throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.NeverDeleted);

    private sealed class Unit(InMemoryRecurringTemplateStore s, Guid id, RecurringTemplateLockMode mode, DateTimeOffset now) : IRecurringTemplateUnit
    {
        public DateTimeOffset NowUtc => now;
        public RecurringTemplateLockMode Mode => mode;
        private void NeedEdit() { if (mode != RecurringTemplateLockMode.Edit) throw new InvalidOperationException("this template unit was opened for a claim, not for an edit"); }
        public Task<RecurringTemplate?> GetAsync(CancellationToken ct) { lock (s._gate) return Task.FromResult(s._templates.GetValueOrDefault(id)); }
        public Task<bool> IsSkippedAsync(int cycleIndex, CancellationToken ct) { lock (s._gate) return Task.FromResult(s._skips.ContainsKey((id, cycleIndex))); }
        public Task<ConfigResult<RecurringTemplate>> ReplaceAsync(RecurringTemplate next, long expectedRevision, CancellationToken ct) =>
            mode != RecurringTemplateLockMode.Edit ? throw new InvalidOperationException("this template unit was opened for a claim, not for an edit") : next.Id != id ? throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.FrozenColumns) : Task.FromResult(s.ReplaceLocked(next, expectedRevision));
        public Task<bool> AddSkipAsync(RecurringSkip skip, CancellationToken ct)
        {
            NeedEdit();
            lock (s._gate)
            {
                if (skip.TemplateId != id || !s._templates.ContainsKey(id)) throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.SkipUnknownTemplate);
                if (skip.CycleIndex < 0 || skip.Reason is null || skip.Reason != skip.Reason.Trim() || skip.Reason.Length is < 1 or > RecurringTemplateValidator.MaxReason) throw new RecurringTemplateRuleViolationException(RecurringTemplateRules.CheckConstraint);
                if (s._skips.ContainsKey((id, skip.CycleIndex))) return Task.FromResult(false);
                s._skips[(id, skip.CycleIndex)] = skip; return Task.FromResult(true);
            }
        }
    }
}
