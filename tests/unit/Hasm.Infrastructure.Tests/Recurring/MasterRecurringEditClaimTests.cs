using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

/// <summary>M-REC-05: the claimed-cycle boundary of the update path, through the real template service and ledger.</summary>
public class MasterRecurringEditClaimTests
{
    private static readonly DateTimeOffset T0 = RecurringTemplateServiceTests.T0;
    private readonly Guid _actor = Guid.NewGuid(), _company = Guid.NewGuid();
    private readonly TplClock _clock = new(T0);
    private readonly InMemoryRecurringTemplateStore _store;
    private readonly TplRunStore _runs;
    private readonly RecurringTemplateService _svc;
    private static readonly DateOnly Today = new(2026, 12, 15);

    public MasterRecurringEditClaimTests()
    {
        _store = new InMemoryRecurringTemplateStore(_clock); _runs = new TplRunStore(_clock);
        _svc = new RecurringTemplateService(_store, _runs, new RecurringTemplateGate(true), _clock);
    }

    private async Task<RecurringTemplate> Make() => (await _svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req(new DateOnly(2026, 10, 1)))).Value!;
    private Task<ConfigResult<RecurringTemplate>> Edit(Guid id, long rev, RecurringTemplateChange c) => _svc.UpdateAsync(_actor, _company, id, rev, c);

    [Fact] public async Task Payload_edit_is_refused_while_a_claimed_cycle_is_open()
    {
        var t = await Make(); await _svc.ClaimAsync(_actor, _company, t.Id, 0, Today);
        var r = await Edit(t.Id, 1, new RecurringTemplateChange(null, "payload-2"));
        Assert.Equal(ConfigStatus.Conflict, r.Status); Assert.Equal(RecurringTemplateService.EditBlockedByClaimedCycle, r.Code);
        Assert.Equal("payload-1", (await _store.GetAsync(t.Id, default))!.PayloadRef); Assert.Equal(1, (await _store.GetAsync(t.Id, default))!.Revision);
    }

    [Fact] public async Task Payload_edit_is_refused_while_a_failed_cycle_can_still_be_retried_then_allowed_once_produced()
    {
        var t = await Make(); var claim = (await _svc.ClaimAsync(_actor, _company, t.Id, 0, Today)).Value!;
        await _runs.FailAsync(_actor, _company, claim.Run.Id, claim.Run.Revision, "x", default);
        Assert.Equal(RecurringTemplateService.EditBlockedByClaimedCycle, (await Edit(t.Id, 1, new RecurringTemplateChange(null, "payload-2"))).Code);
        var retried = (await _svc.RetryAsync(_actor, _company, t.Id, 0)).Value!;
        await _runs.CompleteAsync(_actor, _company, retried.Id, retried.Revision, "sales_invoice", Guid.NewGuid(), default);
        var ok = await Edit(t.Id, 1, new RecurringTemplateChange(null, "payload-2"));
        Assert.True(ok.IsOk); Assert.Equal("payload-2", ok.Value!.PayloadRef);
    }

    [Fact] public async Task Accepted_plan_applies_from_the_next_unclaimed_cycle()
    {
        var t = await Make();
        Assert.Equal(0, (await _svc.PlanEditAsync(_company, t.Id, new RecurringTemplateChange(null, "p2"))).Value!.AppliesFromCycle);
        foreach (var i in new[] { 0, 1 }) { var c = (await _svc.ClaimAsync(_actor, _company, t.Id, i, Today)).Value!; await _runs.CompleteAsync(_actor, _company, c.Run.Id, c.Run.Revision, "sales_invoice", Guid.NewGuid(), default); }
        var plan = (await _svc.PlanEditAsync(_company, t.Id, new RecurringTemplateChange(null, "p2"))).Value!;
        Assert.True(plan.Allowed); Assert.Equal(2, plan.AppliesFromCycle); Assert.Equal(["payloadRef"], plan.AppliedFields);
    }

    [Fact] public async Task End_date_before_a_claimed_cycle_is_refused_but_clearing_or_later_end_is_allowed()
    {
        var t = await Make(); foreach (var i in new[] { 0, 1 }) await _svc.ClaimAsync(_actor, _company, t.Id, i, Today);   // cycles 10-01 and 11-01
        Assert.Equal(RecurringTemplateService.EditBlockedByClaimedCycle, (await Edit(t.Id, 1, new RecurringTemplateChange(new DateOnly(2026, 10, 15), null))).Code);
        Assert.True((await Edit(t.Id, 1, new RecurringTemplateChange(new DateOnly(2026, 11, 1), null))).IsOk);
        Assert.True((await Edit(t.Id, 2, new RecurringTemplateChange(null, null, ClearEnd: true))).IsOk);
    }

    [Fact] public async Task Unchanged_payload_and_another_templates_claims_do_not_block()
    {
        var t = await Make(); var other = await Make();
        await _svc.ClaimAsync(_actor, _company, other.Id, 0, Today);
        Assert.True((await Edit(t.Id, 1, new RecurringTemplateChange(null, "payload-2"))).IsOk);
        await _svc.ClaimAsync(_actor, _company, t.Id, 0, Today);
        Assert.True((await Edit(t.Id, 2, new RecurringTemplateChange(null, "payload-2"))).IsOk);   // same value: no new snapshot content
    }

    [Fact] public async Task Company_is_required_and_no_company_less_update_overload_exists()
    {
        var t = await Make(); await _svc.ClaimAsync(_actor, _company, t.Id, 0, Today);
        Assert.Equal(ConfigStatus.Forbidden, (await _svc.UpdateAsync(_actor, Guid.Empty, t.Id, 1, new RecurringTemplateChange(null, "p2"))).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await _svc.PlanEditAsync(Guid.Empty, t.Id, new RecurringTemplateChange(null, "p2"))).Status);
        // M-1: there is no company-less overload any more (it could not enforce the boundary)
        Assert.DoesNotContain(typeof(RecurringTemplateService).GetMethods(), m => m.Name == "UpdateAsync" && !m.GetParameters().Any(p => p.Name == "companyId"));
    }

    [Fact] public async Task Concurrent_edit_and_claim_leave_a_consistent_outcome()
    {
        var t = await Make();
        var edit = Edit(t.Id, 1, new RecurringTemplateChange(null, "payload-2"));
        var claim = _svc.ClaimAsync(_actor, _company, t.Id, 0, Today);
        await Task.WhenAll(edit, claim);
        Assert.True(claim.Result.IsOk);
        var stored = (await _store.GetAsync(t.Id, default))!;
        // either the edit won before the claim (applied, revision 2) or the claim came first and the edit was refused (revision 1, original payload)
        Assert.True(edit.Result.IsOk ? stored is { Revision: 2, PayloadRef: "payload-2" } : stored is { Revision: 1, PayloadRef: "payload-1" });
        Assert.Single(_runs.All);
    }

    // ---- N-3: boundary check and replace are atomic under the template lock ----

    [Fact] public async Task Unit_replace_runs_under_the_held_lock_checks_revision_and_is_undone_when_the_work_throws()
    {
        var t = await Make();
        var next = t with { PayloadRef = "payload-9", Revision = 2, UpdatedBy = _actor, UpdatedAtUtc = T0 };
        // revision mismatch is reported, nothing written
        var stale = await _store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.ReplaceAsync(next, 7, default), default);
        Assert.Equal(ConfigStatus.PreconditionFailed, stale.Status); Assert.Equal("payload-1", (await _store.GetAsync(t.Id, default))!.PayloadRef);
        // a unit that replaces and then throws leaves the template unchanged
        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.WithTemplateLockAsync<int>(t.Id, RecurringTemplateLockMode.Edit, async u => { Assert.True((await u.ReplaceAsync(next, 1, default)).IsOk); throw new InvalidOperationException("boom"); }, default));
        var after = (await _store.GetAsync(t.Id, default))!; Assert.Equal(1, after.Revision); Assert.Equal("payload-1", after.PayloadRef);
        // committed unit replace is visible; the 0079 frozen-column rule still applies inside the unit
        Assert.True((await _store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.ReplaceAsync(next, 1, default), default)).IsOk);
        await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => _store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.ReplaceAsync(next with { DocumentType = "x", Revision = 3 }, 2, default), default));
    }

    [Fact] public async Task Company_overload_reports_revision_mismatch_and_not_found_from_inside_the_lock()
    {
        var t = await Make();
        Assert.Equal(ConfigStatus.PreconditionFailed, (await Edit(t.Id, 9, new RecurringTemplateChange(null, "payload-2"))).Status);
        Assert.Equal(ConfigStatus.NotFound, (await Edit(Guid.NewGuid(), 1, new RecurringTemplateChange(null, "payload-2"))).Status);
    }

    private sealed class GapStore(IRecurringTemplateStore inner, Func<Task> beforeOutsideLockReplace) : IRecurringTemplateStore
    {
        public Task<bool> InsertAsync(RecurringTemplate t, CancellationToken ct) => inner.InsertAsync(t, ct);
        public Task<RecurringTemplate?> GetAsync(Guid id, CancellationToken ct) => inner.GetAsync(id, ct);
        public Task<IReadOnlyList<RecurringTemplate>> ListAsync(CancellationToken ct) => inner.ListAsync(ct);
        // the store-level replace is the one that runs AFTER the lock is released: the gap of the old code
        public async Task<ConfigResult<RecurringTemplate>> ReplaceAsync(RecurringTemplate n, long r, CancellationToken ct) { await beforeOutsideLockReplace(); return await inner.ReplaceAsync(n, r, ct); }
        public Task<T> WithTemplateLockAsync<T>(Guid id, RecurringTemplateLockMode m, Func<IRecurringTemplateUnit, Task<T>> w, CancellationToken ct) => inner.WithTemplateLockAsync(id, m, w, ct);
        public Task<IReadOnlyList<RecurringSkip>> ListSkipsAsync(Guid id, CancellationToken ct) => inner.ListSkipsAsync(id, ct);
        public Task DeleteAsync(Guid id, CancellationToken ct) => inner.DeleteAsync(id, ct);
    }

    [Fact] public async Task A_claim_that_wins_in_the_old_check_to_replace_gap_can_no_longer_coexist_with_an_applied_payload_edit()
    {
        var inner = new InMemoryRecurringTemplateStore(_clock); var runs = new TplRunStore(_clock);
        RecurringTemplateService? svc = null; Guid tid = Guid.Empty;
        var gap = new GapStore(inner, async () => { if (tid != Guid.Empty) await svc!.ClaimAsync(_actor, _company, tid, 0, Today); });
        svc = new RecurringTemplateService(gap, runs, new RecurringTemplateGate(true), _clock);
        var t = (await svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req(new DateOnly(2026, 10, 1)))).Value!; tid = t.Id;

        var edit = await svc.UpdateAsync(_actor, _company, t.Id, 1, new RecurringTemplateChange(null, "payload-2"));

        // forbidden state: a payload edit applied while a claimed cycle was open (claim won between check and replace)
        var stored = (await inner.GetAsync(t.Id, default))!;
        Assert.False(edit.IsOk && stored.PayloadRef == "payload-2" && runs.All.Any(r => r.Status == RecurringRunStatus.Claimed));
        Assert.True(edit.IsOk);
    }

    [Fact] public async Task Claim_mode_unit_cannot_replace_or_skip_and_edit_mode_can()
    {
        var t = await Make();
        var next = t with { PayloadRef = "payload-9", Revision = 2, UpdatedBy = _actor, UpdatedAtUtc = T0 };
        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Claim, u => u.ReplaceAsync(next, 1, default), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Claim, u => u.AddSkipAsync(new RecurringSkip(t.Id, 3, new DateOnly(2027, 1, 1), "x", _actor, T0), default), default));
        Assert.Equal("payload-1", (await _store.GetAsync(t.Id, default))!.PayloadRef);
        Assert.Equal(RecurringTemplateLockMode.Claim, await _store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Claim, u => Task.FromResult(u.Mode), default));
        Assert.Equal(RecurringTemplateLockMode.Edit, await _store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => Task.FromResult(u.Mode), default));
    }

    [Fact] public async Task Service_claim_retry_use_claim_mode_and_edit_skip_use_edit_mode()
    {
        var modes = new List<(string, RecurringTemplateLockMode)>(); string op = "";
        var rec = new GapStore2(_store, m => modes.Add((op, m)));
        var svc = new RecurringTemplateService(rec, _runs, new RecurringTemplateGate(true), _clock);
        var t = (await svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req(new DateOnly(2026, 10, 1)))).Value!;
        op = "claim"; var c = (await svc.ClaimAsync(_actor, _company, t.Id, 0, Today)).Value!;
        op = "retry"; await _runs.FailAsync(_actor, _company, c.Run.Id, c.Run.Revision, "x", default); await svc.RetryAsync(_actor, _company, t.Id, 0);
        op = "skip"; await svc.SkipAsync(_actor, _company, t.Id, 3, "holiday");
        op = "edit"; await svc.UpdateAsync(_actor, _company, t.Id, 1, new RecurringTemplateChange(new DateOnly(2030, 1, 1), null));
        op = "plan"; await svc.PlanEditAsync(_company, t.Id, new RecurringTemplateChange(null, "p"));
        Assert.All(modes.Where(x => x.Item1 is "claim" or "retry"), x => Assert.Equal(RecurringTemplateLockMode.Claim, x.Item2));
        Assert.All(modes.Where(x => x.Item1 is "skip" or "edit" or "plan"), x => Assert.Equal(RecurringTemplateLockMode.Edit, x.Item2));
        Assert.Equal(5, modes.Select(x => x.Item1).Distinct().Count());
    }

    [Fact] public async Task A_stale_revision_is_a_precondition_failure_even_when_the_change_would_be_invalid_or_blocked()
    {
        var t = await Make(); await _svc.ClaimAsync(_actor, _company, t.Id, 0, Today);
        Assert.Equal(ConfigStatus.PreconditionFailed, (await Edit(t.Id, 9, new RecurringTemplateChange(null, "payload-2"))).Status);
    }

    private sealed class GapStore2(IRecurringTemplateStore inner, Action<RecurringTemplateLockMode> seen) : IRecurringTemplateStore
    {
        public Task<bool> InsertAsync(RecurringTemplate t, CancellationToken ct) => inner.InsertAsync(t, ct);
        public Task<RecurringTemplate?> GetAsync(Guid id, CancellationToken ct) => inner.GetAsync(id, ct);
        public Task<IReadOnlyList<RecurringTemplate>> ListAsync(CancellationToken ct) => inner.ListAsync(ct);
        public Task<ConfigResult<RecurringTemplate>> ReplaceAsync(RecurringTemplate n, long r, CancellationToken ct) => inner.ReplaceAsync(n, r, ct);
        public Task<T> WithTemplateLockAsync<T>(Guid id, RecurringTemplateLockMode m, Func<IRecurringTemplateUnit, Task<T>> w, CancellationToken ct) { seen(m); return inner.WithTemplateLockAsync(id, m, w, ct); }
        public Task<IReadOnlyList<RecurringSkip>> ListSkipsAsync(Guid id, CancellationToken ct) => inner.ListSkipsAsync(id, ct);
        public Task DeleteAsync(Guid id, CancellationToken ct) => inner.DeleteAsync(id, ct);
    }
}
