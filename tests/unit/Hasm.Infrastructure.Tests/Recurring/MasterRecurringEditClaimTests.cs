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

    [Fact] public async Task Company_is_required_and_the_legacy_overload_is_documented_as_unguarded()
    {
        var t = await Make(); await _svc.ClaimAsync(_actor, _company, t.Id, 0, Today);
        Assert.Equal(ConfigStatus.Forbidden, (await _svc.UpdateAsync(_actor, Guid.Empty, t.Id, 1, new RecurringTemplateChange(null, "p2"))).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await _svc.PlanEditAsync(Guid.Empty, t.Id, new RecurringTemplateChange(null, "p2"))).Status);
        // the pre-existing overload cannot read the company-scoped ledger and does not enforce the boundary (NEEDS N-3: the Cloud call site uses the company overload)
        Assert.True((await _svc.UpdateAsync(_actor, t.Id, 1, new RecurringTemplateChange(null, "p2"))).IsOk);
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

    private sealed class HookRunStore(IRecurringRunStore inner, Func<Task> afterList) : IRecurringRunStore
    {
        public async Task<IReadOnlyList<RecurringRunView>> ListAsync(Guid c, Guid t, CancellationToken ct) { var r = await inner.ListAsync(c, t, ct); await afterList(); return r; }
        public Task<ConfigResult<RecurringRunClaim>> ClaimAsync(Guid a, Guid c, Guid t, RecurrenceRule rule, int i, DateOnly d, CancellationToken ct) => inner.ClaimAsync(a, c, t, rule, i, d, ct);
        public Task<ConfigResult<RecurringRunView>> CompleteAsync(Guid a, Guid c, Guid r, long v, string dt, Guid di, CancellationToken ct) => inner.CompleteAsync(a, c, r, v, dt, di, ct);
        public Task<ConfigResult<RecurringRunView>> FailAsync(Guid a, Guid c, Guid r, long v, string reason, CancellationToken ct) => inner.FailAsync(a, c, r, v, reason, ct);
        public Task<ConfigResult<RecurringRunView>> RetryAsync(Guid a, Guid c, Guid r, long v, CancellationToken ct) => inner.RetryAsync(a, c, r, v, ct);
    }

    [Fact] public async Task A_claim_that_arrives_between_the_boundary_check_and_the_replace_waits_for_the_edit_and_is_not_lost()
    {
        var store = new InMemoryRecurringTemplateStore(_clock); var runs = new TplRunStore(_clock);
        RecurringTemplateService? svc = null; Task<ConfigResult<RecurringRunClaim>>? racing = null; bool racingFinishedInsideCheck = false; Guid tid = Guid.Empty;
        // the hook fires right after the boundary check read the ledger (the check/replace gap of the old code)
        var hooked = new HookRunStore(runs, async () =>
        {
            if (racing is not null || tid == Guid.Empty) return;
            racing = svc!.ClaimAsync(_actor, _company, tid, 0, Today);
            racingFinishedInsideCheck = await Task.WhenAny(racing, Task.Delay(300)) == racing;
        });
        svc = new RecurringTemplateService(store, hooked, new RecurringTemplateGate(true), _clock);
        var t = (await svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req(new DateOnly(2026, 10, 1)))).Value!; tid = t.Id;

        var edit = await svc.UpdateAsync(_actor, _company, t.Id, 1, new RecurringTemplateChange(null, "payload-2"));

        Assert.False(racingFinishedInsideCheck, "a claim must not complete between the boundary check and the replace");
        Assert.True(edit.IsOk);
        var claim = await racing!;
        Assert.True(claim.IsOk && claim.Value!.Created);
        var stored = (await store.GetAsync(t.Id, default))!; Assert.Equal(2, stored.Revision); Assert.Equal("payload-2", stored.PayloadRef);
        // the claim ran strictly after the replace: its template read saw the new content, and now the edit boundary is closed
        Assert.Equal(RecurringTemplateService.EditBlockedByClaimedCycle, (await svc.UpdateAsync(_actor, _company, t.Id, 2, new RecurringTemplateChange(null, "payload-3"))).Code);
    }

    [Fact] public async Task Unit_replace_runs_under_the_held_lock_checks_revision_and_is_undone_when_the_work_throws()
    {
        var t = await Make();
        var next = t with { PayloadRef = "payload-9", Revision = 2, UpdatedBy = _actor, UpdatedAtUtc = T0 };
        // revision mismatch is reported, nothing written
        var stale = await _store.WithTemplateLockAsync(t.Id, u => u.ReplaceAsync(next, 7, default), default);
        Assert.Equal(ConfigStatus.PreconditionFailed, stale.Status); Assert.Equal("payload-1", (await _store.GetAsync(t.Id, default))!.PayloadRef);
        // a unit that replaces and then throws leaves the template unchanged
        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.WithTemplateLockAsync<int>(t.Id, async u => { Assert.True((await u.ReplaceAsync(next, 1, default)).IsOk); throw new InvalidOperationException("boom"); }, default));
        var after = (await _store.GetAsync(t.Id, default))!; Assert.Equal(1, after.Revision); Assert.Equal("payload-1", after.PayloadRef);
        // committed unit replace is visible; the 0079 frozen-column rule still applies inside the unit
        Assert.True((await _store.WithTemplateLockAsync(t.Id, u => u.ReplaceAsync(next, 1, default), default)).IsOk);
        await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => _store.WithTemplateLockAsync(t.Id, u => u.ReplaceAsync(next with { DocumentType = "x", Revision = 3 }, 2, default), default));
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
        public Task<T> WithTemplateLockAsync<T>(Guid id, Func<IRecurringTemplateUnit, Task<T>> w, CancellationToken ct) => inner.WithTemplateLockAsync(id, w, ct);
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
}
