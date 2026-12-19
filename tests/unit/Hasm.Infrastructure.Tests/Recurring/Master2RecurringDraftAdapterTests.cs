using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Cycle;
using Hasm.Infrastructure.Recurring.Policy;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

public class Master2RecurringDraftAdapterTests
{
    private const string Type = "sales_order";
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    private static CommercialDocumentInput Input(string? type = Type, string? key = null, string note = "n") =>
        new(type, Guid.NewGuid(), Guid.NewGuid(), "USD", new DateOnly(2026, 1, 1), 1, note, key, [new CommercialLineInput(Guid.NewGuid(), Guid.NewGuid(), 1m, null)]);

    private static CommercialDocumentView View(Guid id, string type = Type, bool replayed = false) =>
        new(id, type, Guid.NewGuid(), Guid.NewGuid(), "USD", new DateOnly(2026, 1, 1), CommercialMode.Direct, CommercialStatus.Draft, null, null, 1, Actor, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, [], [], replayed);

    private sealed class Payload(Func<RecurringSeamResult<CommercialDocumentInput>> answer) : IRecurringDraftPayloadSource
    {
        public int Calls; public List<string> Order { get; init; } = [];
        public Task<RecurringSeamResult<CommercialDocumentInput>> ResolveAsync(Guid companyId, string documentType, string payloadRef, CancellationToken ct) { Calls++; Order.Add("payload"); return Task.FromResult(answer()); }
    }

    private sealed class ActorSeam(Func<RecurringSeamResult<Guid>> answer, List<string>? order = null) : IRecurringDraftActorSource
    {
        public int Calls;
        public Task<RecurringSeamResult<Guid>> ResolveAsync(Guid companyId, CancellationToken ct) { Calls++; order?.Add("actor"); return Task.FromResult(answer()); }
    }

    private sealed class Service(Func<Guid, Guid, CommercialDocumentInput, ConfigResult<CommercialDocumentView>> answer) : IRecurringCommercialDraftService
    {
        public List<(Guid Actor, Guid Company, CommercialDocumentInput Input)> Calls { get; } = [];
        public Task<ConfigResult<CommercialDocumentView>> CreateAsync(Guid actor, Guid companyId, CommercialDocumentInput input, CancellationToken ct)
        {
            Calls.Add((actor, companyId, input));
            return Task.FromResult(answer(actor, companyId, input));
        }
    }

    private static RecurringDraftCommand Command(string type = Type, string key = "tpl:3", RecurringGateMode mode = RecurringGateMode.DraftOnly, int attempt = 1)
    {
        var t = new RecurringTemplate(Guid.NewGuid(), type, "payload-1", RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 1), null, "UTC", false, null, null, 1, Actor, DateTimeOffset.UtcNow, Actor, DateTimeOffset.UtcNow);
        return new(new RecurringDocumentRequest(Company, t.Id, 3, new DateOnly(2026, 4, 1), attempt, key), RecurringCycleSnapshot.Create(t, 3), mode);
    }

    private static (Master2RecurringDraftAdapter Adapter, Payload P, ActorSeam A, Service S) Make(Func<CommercialDocumentInput>? input = null, Func<Guid, Guid, CommercialDocumentInput, ConfigResult<CommercialDocumentView>>? service = null)
    {
        var order = new List<string>();
        var p = new Payload(() => RecurringSeamResult<CommercialDocumentInput>.Ok((input ?? (() => Input()))())) { Order = order };
        var a = new ActorSeam(() => RecurringSeamResult<Guid>.Ok(Actor), order);
        var s = new Service(service ?? ((_, _, i) => ConfigResult<CommercialDocumentView>.Ok(View(Guid.NewGuid()))));
        return (new Master2RecurringDraftAdapter(s, p, a, [Type]), p, a, s);
    }

    [Fact]
    public async Task Success_creates_one_draft_with_the_seam_input_actor_and_company_and_maps_to_the_outcome()
    {
        var id = Guid.NewGuid();
        var (adapter, _, _, svc) = Make(service: (_, _, _) => ConfigResult<CommercialDocumentView>.Ok(View(id)));
        var cmd = Command();
        var o = await adapter.CreateDraftAsync(cmd, default);
        Assert.True(o.Succeeded); Assert.Equal((Type, id), (o.DocumentType, o.DocumentId!.Value));
        var call = Assert.Single(svc.Calls);
        Assert.Equal((Actor, Company), (call.Actor, call.Company));
        Assert.Equal(Type, call.Input.DocType);
    }

    [Fact]
    public async Task An_unregistered_type_refuses_before_any_seam_or_service_call()
    {
        var (adapter, p, a, s) = Make();
        var o = await adapter.CreateDraftAsync(Command(type: "journal_entry"), default);
        Assert.Equal((false, "recurring_draft_type_not_registered"), (o.Succeeded, o.FailureReason));
        Assert.Equal((0, 0, 0), (p.Calls, a.Calls, s.Calls.Count));
    }

    [Fact]
    public async Task Submit_into_approval_mode_is_refused_the_adapter_creates_drafts_only()
    {
        var (adapter, p, _, s) = Make();
        var o = await adapter.CreateDraftAsync(Command(mode: RecurringGateMode.SubmitIntoApproval), default);
        Assert.Equal("recurring_draft_mode_not_supported", o.FailureReason);
        Assert.Equal((0, 0), (p.Calls, s.Calls.Count));
    }

    [Fact]
    public async Task A_payload_for_another_type_refuses_and_nothing_is_created()
    {
        var (adapter, _, _, s) = Make(input: () => Input("purchase_order"));
        Assert.Equal("recurring_draft_payload_type_mismatch", (await adapter.CreateDraftAsync(Command(), default)).FailureReason);
        var (adapter2, _, _, s2) = Make(input: () => Input(null));
        Assert.Equal("recurring_draft_payload_type_mismatch", (await adapter2.CreateDraftAsync(Command(), default)).FailureReason);
        Assert.Empty(s.Calls); Assert.Empty(s2.Calls);
    }

    [Fact]
    public async Task A_payload_that_carries_its_own_idempotency_key_is_refused()
    {
        var (adapter, _, _, s) = Make(input: () => Input(key: "caller-key"));
        Assert.Equal("recurring_draft_payload_carries_key", (await adapter.CreateDraftAsync(Command(), default)).FailureReason);
        Assert.Empty(s.Calls);
    }

    [Fact]
    public async Task Seams_are_consulted_payload_first_then_actor_and_each_refusal_stops_the_flow_fail_closed()
    {
        var order = new List<string>();
        var p = new Payload(() => RecurringSeamResult<CommercialDocumentInput>.Ok(Input())) { Order = order };
        var a = new ActorSeam(() => RecurringSeamResult<Guid>.Ok(Actor), order);
        var s = new Service((_, _, _) => ConfigResult<CommercialDocumentView>.Ok(View(Guid.NewGuid())));
        Assert.True((await new Master2RecurringDraftAdapter(s, p, a, [Type]).CreateDraftAsync(Command(), default)).Succeeded);
        Assert.Equal(new[] { "payload", "actor" }, order);

        // payload seam refusal: the actor seam is never reached
        var a2 = new ActorSeam(() => RecurringSeamResult<Guid>.Ok(Actor));
        var refusedPayload = await new Master2RecurringDraftAdapter(s, new Payload(() => RecurringSeamResult<CommercialDocumentInput>.Refuse("payload_nope")), a2, [Type]).CreateDraftAsync(Command(), default);
        Assert.Equal(("payload_nope", 0), (refusedPayload.FailureReason, a2.Calls));
        // actor refusal
        var refusedActor = await new Master2RecurringDraftAdapter(s, p, new ActorSeam(() => RecurringSeamResult<Guid>.Refuse("actor_nope")), [Type]).CreateDraftAsync(Command(), default);
        Assert.Equal("actor_nope", refusedActor.FailureReason);
        // unresolved (null) seams are the fail-closed defaults
        Assert.Equal("recurring_payload_source_not_registered", (await new Master2RecurringDraftAdapter(s, null, a, [Type]).CreateDraftAsync(Command(), default)).FailureReason);
        Assert.Equal("recurring_draft_actor_not_registered", (await new Master2RecurringDraftAdapter(s, p, null, [Type]).CreateDraftAsync(Command(), default)).FailureReason);
        Assert.Equal("recurring_payload_source_not_registered", (await new Master2RecurringDraftAdapter(s, new UnregisteredRecurringDraftPayloadSource(), a, [Type]).CreateDraftAsync(Command(), default)).FailureReason);
        Assert.Equal(1, s.Calls.Count);   // only the first (successful) flow reached the service
    }

    [Fact]
    public async Task A_service_refusal_maps_to_its_stable_code_and_an_exception_never_leaks_its_text()
    {
        var (refusing, _, _, _) = Make(service: (_, _, _) => ConfigResult<CommercialDocumentView>.Fail(ConfigStatus.Invalid, "party_role_required"));
        Assert.Equal("party_role_required", (await refusing.CreateDraftAsync(Command(), default)).FailureReason);
        var (blank, _, _, _) = Make(service: (_, _, _) => new ConfigResult<CommercialDocumentView>(ConfigStatus.Conflict, null, null));
        Assert.Equal("recurring_draft_service_refused", (await blank.CreateDraftAsync(Command(), default)).FailureReason);
        var (throwing, _, _, _) = Make(service: (_, _, _) => throw new InvalidOperationException("Host=db;Password=secret"));
        var o = await throwing.CreateDraftAsync(Command(), default);
        Assert.Equal("recurring_draft_service_failed", o.FailureReason);
        Assert.DoesNotContain("secret", o.FailureReason);
    }

    [Fact]
    public async Task A_service_answer_of_another_type_or_an_empty_id_is_not_a_success()
    {
        var (wrongType, _, _, _) = Make(service: (_, _, _) => ConfigResult<CommercialDocumentView>.Ok(View(Guid.NewGuid(), "payment_voucher")));
        Assert.Equal("recurring_draft_created_type_mismatch", (await wrongType.CreateDraftAsync(Command(), default)).FailureReason);
        var (emptyId, _, _, _) = Make(service: (_, _, _) => ConfigResult<CommercialDocumentView>.Ok(View(Guid.Empty)));
        Assert.Equal("recurring_draft_service_failed", (await emptyId.CreateDraftAsync(Command(), default)).FailureReason);
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        var (adapter, _, _, _) = Make(service: (_, _, _) => throw new OperationCanceledException());
        await Assert.ThrowsAsync<OperationCanceledException>(() => adapter.CreateDraftAsync(Command(), default));
    }

    // ---- M2-REC-02: the cycle identity is the draft idempotency key; replay and conflict ----

    [Fact]
    public async Task The_request_idempotency_key_is_passed_unchanged_and_is_the_same_on_every_attempt()
    {
        var (adapter, _, _, s) = Make();
        await adapter.CreateDraftAsync(Command(key: "tpl:3", attempt: 1), default);
        await adapter.CreateDraftAsync(Command(key: "tpl:3", attempt: 2), default);
        Assert.Equal(new[] { "tpl:3", "tpl:3" }, s.Calls.Select(c => c.Input.IdempotencyKey).ToArray());
        await adapter.CreateDraftAsync(Command(key: "tpl:4"), default);
        Assert.Equal("tpl:4", s.Calls[^1].Input.IdempotencyKey);
    }

    [Fact]
    public async Task A_replay_with_the_same_payload_returns_the_existing_draft_id_as_success()
    {
        var existing = Guid.NewGuid();
        var (adapter, _, _, s) = Make(service: (_, _, _) => ConfigResult<CommercialDocumentView>.Ok(View(existing, replayed: true)));
        var first = await adapter.CreateDraftAsync(Command(attempt: 1), default);
        var again = await adapter.CreateDraftAsync(Command(attempt: 2), default);
        Assert.True(first.Succeeded && again.Succeeded);
        Assert.Equal((existing, existing), (first.DocumentId!.Value, again.DocumentId!.Value));
    }

    [Fact]
    public async Task A_replay_with_a_changed_payload_is_a_conflict_that_fails_the_cycle_and_no_id_is_returned()
    {
        var (adapter, _, _, _) = Make(service: (_, _, _) => ConfigResult<CommercialDocumentView>.Fail(ConfigStatus.Conflict, "idempotency_key_reused"));
        var o = await adapter.CreateDraftAsync(Command(attempt: 2), default);
        Assert.Equal((false, "recurring_draft_idempotency_conflict"), (o.Succeeded, o.FailureReason));
        Assert.Null(o.DocumentId);
    }
}
