using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Alerts;
using Hasm.Infrastructure.Recurring.Policy;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

internal sealed class DraftPort : IRecurringDraftPort
{
    public List<RecurringDraftCommand> Calls { get; } = [];
    public Func<RecurringDraftCommand, RecurringDocumentOutcome>? Behaviour { get; set; }
    public Task<RecurringDocumentOutcome> CreateDraftAsync(RecurringDraftCommand c, CancellationToken ct)
    {
        lock (Calls) Calls.Add(c);
        return Task.FromResult(Behaviour?.Invoke(c) ?? RecurringDocumentOutcome.Success(c.Snapshot.DocumentType, Guid.NewGuid()));
    }
}

internal sealed class AlertSink : IRecurringAlertSink
{
    public List<RecurringAlert> Alerts { get; } = [];
    public void Publish(RecurringAlert a) { lock (Alerts) Alerts.Add(a); }
}

/// <summary>M-REC-03 / M-REC-06: eligibility, draft factory composition, snapshot replay guard and alert observer, driven through the real service, engine and in-memory ledger.</summary>
public class MasterRecurringDraftWorkflowTests
{
    private static readonly DateTimeOffset T0 = RecurringTemplateServiceTests.T0;
    private readonly Guid _actor = Guid.NewGuid(), _company = Guid.NewGuid();
    private readonly TplClock _clock = new(T0);
    private readonly InMemoryRecurringTemplateStore _store;
    private readonly TplRunStore _runs;
    private readonly DraftPort _port = new();
    private static readonly string[] Types = ["sales_invoice"];
    private static readonly string[] Deny = ["payment_voucher", "bank_transfer"];

    public MasterRecurringDraftWorkflowTests() { _store = new InMemoryRecurringTemplateStore(_clock); _runs = new TplRunStore(_clock); }

    private RecurringDraftPolicy Policy(RecurringGateMode mode = RecurringGateMode.DraftOnly) => new(Types, Deny, mode);
    private RecurringTemplateService Svc(RecurringDraftPolicy? p = null) => new(_store, _runs, new RecurringTemplateGate(true), _clock, p ?? Policy());
    private RecurringRunEngine Engine(RecurringTemplateService svc, IRecurringDocumentFactory f, IRecurringRunObserver? o = null) => new(svc.GuardedRunStore, f, _clock, new RecurringRunPolicy(CatchUpWindowDays: 400), o);

    [Fact] public async Task Create_refuses_payment_and_unregistered_types_and_stores_nothing()
    {
        var svc = Svc();
        foreach (var type in new[] { "payment_voucher", "bank_transfer", "unknown_type" })
        {
            var r = await svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req() with { DocumentType = type });
            Assert.Equal(ConfigStatus.Conflict, r.Status);
            Assert.Equal(type == "unknown_type" ? RecurringDocumentEligibility.TypeNotRegistered : RecurringDocumentEligibility.PaymentTypeForbidden, r.Code);
        }
        Assert.Empty(await _store.ListAsync(default));
        Assert.True((await svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req())).IsOk);
    }

    [Fact] public void Policy_modes_are_draft_or_submit_only_and_auto_flags_stay_refused()
    {
        Assert.Equal(RecurringGateMode.DraftOnly, Policy().Mode);
        Assert.True(Policy(RecurringGateMode.SubmitIntoApproval).Evaluate("sales_invoice").Allowed);
        Assert.Equal(RecurringGateMode.SubmitIntoApproval, Policy(RecurringGateMode.SubmitIntoApproval).Evaluate("sales_invoice").Mode);
        Assert.Equal(RecurringDocumentEligibility.ModeInvalid, Policy((RecurringGateMode)7).Evaluate("sales_invoice").Code);
        var reg = new HashSet<string> { "sales_invoice" }; var none = new HashSet<string>();
        Assert.Equal(RecurringDocumentEligibility.AutoApproveNotDecided, RecurringDocumentEligibility.Evaluate(new("sales_invoice", AutoApprove: true), reg, none).Code);
        Assert.Equal(RecurringDocumentEligibility.AutoPostNotDecided, RecurringDocumentEligibility.Evaluate(new("sales_invoice", AutoPost: true, AutoApprove: true), reg, none).Code);
    }

    [Fact] public void Factory_is_not_registered_without_a_port_or_types()
    {
        Assert.False(new EligibleRecurringDocumentFactory(_store, Policy(), null).IsRegistered);
        Assert.False(new EligibleRecurringDocumentFactory(_store, new RecurringDraftPolicy([], Deny), _port).IsRegistered);
        Assert.True(new EligibleRecurringDocumentFactory(_store, Policy(), _port).IsRegistered);
    }

    [Fact] public async Task Engine_pass_creates_one_draft_per_cycle_with_the_stable_identity_and_snapshot()
    {
        var svc = Svc(); var t = (await svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req(new DateOnly(2026, 10, 1)))).Value!;
        var factory = new EligibleRecurringDocumentFactory(_store, Policy(RecurringGateMode.SubmitIntoApproval), _port, new InMemoryRecurringSnapshotRegistry());
        var pass = await Engine(svc, factory).RunDueAsync(_actor, _company, t.ToState());
        Assert.Equal(RecurringPassStatus.Completed, pass.Status);
        Assert.Equal(3, pass.Cycles.Count(c => c.Result == RecurringCycleResult.Produced));   // Oct, Nov, Dec 1st
        Assert.Equal(3, _port.Calls.Count);
        Assert.All(_port.Calls, c => { Assert.Equal(RecurringGateMode.SubmitIntoApproval, c.Mode); Assert.Equal(c.Request.IdempotencyKey, RecurrenceSchedule.IdempotencyKey(t.Id, c.Request.CycleIndex)); Assert.Equal(1, c.Snapshot.TemplateRevision); });
        Assert.Equal(3, _port.Calls.Select(c => c.Request.IdempotencyKey).Distinct().Count());
        // a second pass creates nothing more
        await Engine(svc, factory).RunDueAsync(_actor, _company, t.ToState());
        Assert.Equal(3, _port.Calls.Count);
    }

    [Fact] public async Task A_type_that_became_ineligible_fails_the_cycle_without_calling_the_port()
    {
        var svc = Svc(); var t = (await svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req(new DateOnly(2026, 12, 1)))).Value!;
        var narrowed = new EligibleRecurringDocumentFactory(_store, new RecurringDraftPolicy(["purchase_invoice"], Deny), _port, new InMemoryRecurringSnapshotRegistry());
        var pass = await Engine(svc, narrowed).RunDueAsync(_actor, _company, t.ToState());
        Assert.Equal(RecurringCycleResult.Failed, pass.Cycles.Single().Result);
        Assert.Equal(RecurringDocumentEligibility.TypeNotRegistered, pass.Cycles.Single().Detail);
        Assert.Empty(_port.Calls);
    }

    [Fact] public async Task Unknown_template_and_wrong_document_type_from_the_port_fail_closed()
    {
        var f = new EligibleRecurringDocumentFactory(_store, Policy(), _port, new InMemoryRecurringSnapshotRegistry());
        var missing = await f.CreateAsync(new RecurringDocumentRequest(_company, Guid.NewGuid(), 0, new DateOnly(2026, 12, 1), 1, "k"), default);
        Assert.Equal(EligibleRecurringDocumentFactory.TemplateNotFound, missing.FailureReason);
        var t = (await Svc().CreateAsync(_actor, RecurringTemplateServiceTests.Req())).Value!;
        _port.Behaviour = _ => RecurringDocumentOutcome.Success("other_type", Guid.NewGuid());
        var wrong = await f.CreateAsync(new RecurringDocumentRequest(_company, t.Id, 0, t.Start, 1, "k"), default);
        Assert.False(wrong.Succeeded); Assert.Equal(EligibleRecurringDocumentFactory.DraftOnlyViolation, wrong.FailureReason);
        _port.Behaviour = _ => RecurringDocumentOutcome.Success("sales_invoice", Guid.Empty);
        Assert.False((await f.CreateAsync(new RecurringDocumentRequest(_company, t.Id, 0, t.Start, 1, "k"), default)).Succeeded);
    }

    [Fact] public async Task Replay_after_a_template_change_is_refused_when_the_snapshot_differs()
    {
        var svc = Svc(); var t = (await svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req())).Value!;
        var f = new EligibleRecurringDocumentFactory(_store, Policy(), _port, new InMemoryRecurringSnapshotRegistry());
        var req = new RecurringDocumentRequest(_company, t.Id, 0, t.Start, 1, "k");
        Assert.True((await f.CreateAsync(req, default)).Succeeded);
        Assert.True((await f.CreateAsync(req with { Attempt = 2 }, default)).Succeeded);   // same content: replay matches
        await svc.UpdateAsync(_actor, _company, t.Id, 1, new RecurringTemplateChange(null, "payload-changed"));
        var replay = await f.CreateAsync(req with { Attempt = 3 }, default);
        Assert.False(replay.Succeeded); Assert.Equal(EligibleRecurringDocumentFactory.SnapshotChanged, replay.FailureReason);
        Assert.Equal(2, _port.Calls.Count);
    }

    [Fact] public async Task Without_a_durable_registry_every_replay_is_refused_and_the_first_attempt_needs_explicit_opt_in()
    {
        var t = (await Svc().CreateAsync(_actor, RecurringTemplateServiceTests.Req())).Value!;
        var req = new RecurringDocumentRequest(_company, t.Id, 0, t.Start, 1, "k");
        var strict = new EligibleRecurringDocumentFactory(_store, Policy(), _port);
        Assert.Equal(EligibleRecurringDocumentFactory.SnapshotNotDurable, (await strict.CreateAsync(req, default)).FailureReason);
        var lenient = new EligibleRecurringDocumentFactory(_store, Policy(), _port, null, allowUnrecordedFirstAttempt: true);
        Assert.True((await lenient.CreateAsync(req, default)).Succeeded);
        Assert.Equal(EligibleRecurringDocumentFactory.SnapshotNotDurable, (await lenient.CreateAsync(req with { Attempt = 2 }, default)).FailureReason);
        Assert.Single(_port.Calls);
    }

    [Fact] public async Task Alerts_deduplicate_by_cycle_and_never_carry_the_failure_detail()
    {
        var sink = new AlertSink(); var obs = new RecurringAlertObserver(sink); var id = Guid.NewGuid();
        obs.Observe(RecurringCycleEvent.Failed, _company, id, 2, "password=secret; at Foo.Bar");
        obs.Observe(RecurringCycleEvent.Failed, _company, id, 2, "other text");
        obs.Observe(RecurringCycleEvent.Failed, _company, id, 3, null);
        obs.Observe(RecurringCycleEvent.RetryExhausted, _company, id, 2, "x");
        obs.Observe(RecurringCycleEvent.Produced, _company, id, 2, "sales_invoice");   // raises no alert
        Assert.Equal(3, sink.Alerts.Count);
        Assert.All(sink.Alerts, a => Assert.DoesNotContain("secret", a.Code + a.MessageKey + a.DedupKey));
        Assert.Equal(sink.Alerts.Count, sink.Alerts.Select(a => a.DedupKey).Distinct().Count());
    }

    [Fact] public async Task Observer_never_throws_and_a_failing_sink_does_not_change_the_pass()
    {
        var svc = Svc(); var t = (await svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req(new DateOnly(2026, 12, 1)))).Value!;
        _port.Behaviour = _ => RecurringDocumentOutcome.Failure("boom");
        var factory = new EligibleRecurringDocumentFactory(_store, Policy(), _port, new InMemoryRecurringSnapshotRegistry());
        var pass = await Engine(svc, factory, new RecurringAlertObserver(new ThrowingSink())).RunDueAsync(_actor, _company, t.ToState());
        Assert.Equal(RecurringCycleResult.Failed, pass.Cycles.Single().Result);
    }

    /// <summary>F11: the suppression is process-local, NOT durable. A new observer instance (a restart) publishes the same cycle again, which is why durable deduplication by DedupKey belongs to the notification sink (open Cloud dependency).</summary>
    [Fact] public void Alert_suppression_is_process_local_and_a_restart_publishes_the_same_cycle_again()
    {
        var sink = new AlertSink(); var id = Guid.NewGuid();
        var first = new RecurringAlertObserver(sink);
        first.Observe(RecurringCycleEvent.Failed, _company, id, 2, null); first.Observe(RecurringCycleEvent.Failed, _company, id, 2, null);
        Assert.Single(sink.Alerts);   // within one process the repeat is suppressed
        new RecurringAlertObserver(sink).Observe(RecurringCycleEvent.Failed, _company, id, 2, null);
        Assert.Equal(2, sink.Alerts.Count);
        Assert.Equal(sink.Alerts[0].DedupKey, sink.Alerts[1].DedupKey);   // the stable key a durable sink would deduplicate on
    }

    private sealed class ThrowingSink : IRecurringAlertSink { public void Publish(RecurringAlert a) => throw new InvalidOperationException("sink down"); }
}
