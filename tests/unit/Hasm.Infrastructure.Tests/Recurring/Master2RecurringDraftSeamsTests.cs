using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Recurring;

namespace Hasm.Infrastructure.Tests.Recurring;

public class Master2RecurringDraftSeamsTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly CommercialDocumentInput Input = new("sales_order", Guid.NewGuid(), Guid.NewGuid(), "USD", new DateOnly(2026, 1, 1), 0, "n", null, [new CommercialLineInput(Guid.NewGuid(), Guid.NewGuid(), 1m, null)]);

    private sealed class FakePayload(Func<RecurringSeamResult<CommercialDocumentInput>?> answer) : IRecurringDraftPayloadSource
    {
        public int Calls;
        public Task<RecurringSeamResult<CommercialDocumentInput>> ResolveAsync(Guid companyId, string documentType, string payloadRef, CancellationToken ct) { Calls++; return Task.FromResult(answer()!); }
    }

    private sealed class FakeActor(Func<RecurringSeamResult<Guid>?> answer) : IRecurringDraftActorSource
    {
        public int Calls;
        public Task<RecurringSeamResult<Guid>> ResolveAsync(Guid companyId, CancellationToken ct) { Calls++; return Task.FromResult(answer()!); }
    }

    [Fact]
    public async Task The_unregistered_defaults_refuse_with_their_stable_codes()
    {
        var p = await new UnregisteredRecurringDraftPayloadSource().ResolveAsync(Company, "sales_order", "ref", default);
        Assert.False(p.IsOk); Assert.Equal("recurring_payload_source_not_registered", p.RefusalCode); Assert.Null(p.Value);
        var a = await new UnregisteredRecurringDraftActorSource().ResolveAsync(Company, default);
        Assert.False(a.IsOk); Assert.Equal("recurring_draft_actor_not_registered", a.RefusalCode);
    }

    [Fact]
    public async Task The_caller_with_the_defaults_or_no_source_refuses_fail_closed()
    {
        Assert.Equal("recurring_payload_source_not_registered", (await RecurringDraftSeamCaller.ResolvePayloadAsync(new UnregisteredRecurringDraftPayloadSource(), Company, "sales_order", "ref", default)).RefusalCode);
        Assert.Equal("recurring_payload_source_not_registered", (await RecurringDraftSeamCaller.ResolvePayloadAsync(null, Company, "sales_order", "ref", default)).RefusalCode);
        Assert.Equal("recurring_draft_actor_not_registered", (await RecurringDraftSeamCaller.ResolveActorAsync(new UnregisteredRecurringDraftActorSource(), Company, default)).RefusalCode);
        Assert.Equal("recurring_draft_actor_not_registered", (await RecurringDraftSeamCaller.ResolveActorAsync(null, Company, default)).RefusalCode);
    }

    [Fact]
    public async Task A_registered_fake_is_passed_through_unchanged()
    {
        var actor = Guid.NewGuid();
        var payload = new FakePayload(() => RecurringSeamResult<CommercialDocumentInput>.Ok(Input));
        var p = await RecurringDraftSeamCaller.ResolvePayloadAsync(payload, Company, "sales_order", "ref", default);
        Assert.True(p.IsOk); Assert.Same(Input, p.Value);
        var a = await RecurringDraftSeamCaller.ResolveActorAsync(new FakeActor(() => RecurringSeamResult<Guid>.Ok(actor)), Company, default);
        Assert.True(a.IsOk); Assert.Equal(actor, a.Value);
        // a registered refusal is passed through with its own code
        var r = await RecurringDraftSeamCaller.ResolvePayloadAsync(new FakePayload(() => RecurringSeamResult<CommercialDocumentInput>.Refuse("my_code")), Company, "sales_order", "ref", default);
        Assert.Equal("my_code", r.RefusalCode);
    }

    [Theory]
    [InlineData(null, "ref")]
    [InlineData("", "ref")]
    [InlineData("  ", "ref")]
    [InlineData("sales_order", null)]
    [InlineData("sales_order", "")]
    [InlineData("sales_order", " ")]
    public async Task Null_and_empty_payload_arguments_refuse_before_the_seam_is_called(string? type, string? payloadRef)
    {
        var seam = new FakePayload(() => RecurringSeamResult<CommercialDocumentInput>.Ok(Input));
        var r = await RecurringDraftSeamCaller.ResolvePayloadAsync(seam, Company, type, payloadRef, default);
        Assert.Equal(("recurring_draft_seam_request_invalid", 0), (r.RefusalCode, seam.Calls));
    }

    [Fact]
    public async Task An_empty_company_refuses_before_either_seam_is_called()
    {
        var p = new FakePayload(() => RecurringSeamResult<CommercialDocumentInput>.Ok(Input));
        var a = new FakeActor(() => RecurringSeamResult<Guid>.Ok(Guid.NewGuid()));
        Assert.Equal("recurring_draft_seam_request_invalid", (await RecurringDraftSeamCaller.ResolvePayloadAsync(p, Guid.Empty, "sales_order", "ref", default)).RefusalCode);
        Assert.Equal("recurring_draft_seam_request_invalid", (await RecurringDraftSeamCaller.ResolveActorAsync(a, Guid.Empty, default)).RefusalCode);
        Assert.Equal((0, 0), (p.Calls, a.Calls));
    }

    [Fact]
    public async Task A_seam_that_answers_nothing_an_empty_value_an_empty_actor_or_throws_is_refused()
    {
        var invalid = "recurring_draft_seam_result_invalid";
        Assert.Equal(invalid, (await RecurringDraftSeamCaller.ResolvePayloadAsync(new FakePayload(() => null), Company, "t", "r", default)).RefusalCode);
        Assert.Equal(invalid, (await RecurringDraftSeamCaller.ResolvePayloadAsync(new FakePayload(() => RecurringSeamResult<CommercialDocumentInput>.Ok(null!)), Company, "t", "r", default)).RefusalCode);
        Assert.Equal(invalid, (await RecurringDraftSeamCaller.ResolvePayloadAsync(new FakePayload(() => throw new InvalidOperationException("secret detail")), Company, "t", "r", default)).RefusalCode);
        Assert.Equal(invalid, (await RecurringDraftSeamCaller.ResolveActorAsync(new FakeActor(() => null), Company, default)).RefusalCode);
        Assert.Equal(invalid, (await RecurringDraftSeamCaller.ResolveActorAsync(new FakeActor(() => RecurringSeamResult<Guid>.Ok(Guid.Empty)), Company, default)).RefusalCode);
        Assert.Equal(invalid, (await RecurringDraftSeamCaller.ResolveActorAsync(new FakeActor(() => throw new InvalidOperationException("x")), Company, default)).RefusalCode);
        Assert.Equal(invalid, RecurringSeamResult<Guid>.Refuse(" ").RefusalCode);
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        var seam = new FakePayload(() => throw new OperationCanceledException());
        await Assert.ThrowsAsync<OperationCanceledException>(() => RecurringDraftSeamCaller.ResolvePayloadAsync(seam, Company, "t", "r", default));
    }
}
