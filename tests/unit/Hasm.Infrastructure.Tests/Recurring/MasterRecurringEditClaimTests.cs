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
}
