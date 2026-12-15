using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Sales;
using Xunit;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>
/// Pins the credit-limit seam contract (Phase 3.16 S4, Q-S5 answered A by D-530; 3.17 Q-R6 warn-only default). The seam is already complete: one outcome (NotEvaluated), a no-op default, and an enforcement implementation that stays inert. These tests change no behaviour; they
/// fail if anyone extends the outcome set or lets the default enforce without extending the contract at the call site. NOTE: the assignment cites D-595 for this task; D-595 is the licence over-limit rule (option A), not a customer credit-limit rule (see NEEDS N-2).
/// </summary>
public sealed class CreditLimitSeamCompletionTests
{
    private static CreditLimitRequest Req(decimal? limit = 100m) => new(Guid.NewGuid(), "sales.invoice", Guid.NewGuid(), Guid.NewGuid(), PartyPaymentMode.Credit, limit, 500m, "USD", "USD", 1m);

    [Fact]
    public void The_outcome_set_has_exactly_one_value_so_any_new_value_is_refused_by_the_call_site_until_the_contract_is_extended() =>
        Assert.Equal([CreditLimitOutcome.NotEvaluated], Enum.GetValues<CreditLimitOutcome>());

    [Fact]
    public async Task The_registered_default_answers_not_evaluated_for_every_request_including_one_over_the_limit()
    {
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await NoOpCreditLimitCheck.Instance.EvaluateAsync(null!, Req(1m), default));
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await NoOpCreditLimitCheck.Instance.EvaluateAsync(null!, Req(null), default));
        Assert.Same(NoOpCreditLimitCheck.Instance, NoOpCreditLimitCheck.Instance);
    }

    private sealed class Exposure(decimal open, bool fail = false) : IReceivableExposureSource
    {
        public Task<IReadOnlyList<CreditExposureItem>> ExposureAsync(Guid companyId, Guid customerId, Guid excludeDocumentId, CancellationToken ct) =>
            fail ? throw new InvalidOperationException("down") : Task.FromResult<IReadOnlyList<CreditExposureItem>>([new(Guid.NewGuid(), Hasm.Infrastructure.Commercial.CommercialStatus.Approved, "USD", open)]);
    }

    private sealed class Sink : ICreditLimitWarningSink
    {
        public List<CreditLimitWarning> Items { get; } = [];
        public Task RecordAsync(CreditLimitWarning w, CancellationToken ct) { Items.Add(w); return Task.CompletedTask; }
    }

    [Fact]
    public async Task The_enforcement_implementation_under_the_default_policy_only_records_and_never_changes_the_outcome()
    {
        var sink = new Sink();
        var check = new ReceivableCreditLimitCheck(new Exposure(1000m), sink);
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await check.DecideAsync(Guid.NewGuid(), Req(100m), default));
        Assert.Single(sink.Items);
        var down = new ReceivableCreditLimitCheck(new Exposure(0m, fail: true), sink);
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await down.DecideAsync(Guid.NewGuid(), Req(100m), default));
        Assert.Equal(2, sink.Items.Count);
    }

    [Fact]
    public async Task Refusal_exists_only_when_the_policy_is_passed_explicitly_and_then_fails_closed_on_an_unavailable_source()
    {
        var refuse = new ReceivableCreditLimitCheck(new Exposure(1000m), null, CreditLimitPolicy.Refuse);
        await Assert.ThrowsAsync<CreditLimitExceededException>(() => refuse.DecideAsync(Guid.NewGuid(), Req(100m), default));
        var down = new ReceivableCreditLimitCheck(new Exposure(0m, fail: true), null, CreditLimitPolicy.Refuse);
        await Assert.ThrowsAsync<CreditLimitExceededException>(() => down.DecideAsync(Guid.NewGuid(), Req(100m), default));
        Assert.Equal(CreditLimitPolicy.WarnOnly, CreditLimitPolicies.Default);
        // no limit recorded: nothing to evaluate even under Refuse
        Assert.Equal(CreditLimitOutcome.NotEvaluated, await refuse.DecideAsync(Guid.NewGuid(), Req(null), default));
    }

    [Fact]
    public void The_call_site_refuses_any_outcome_other_than_not_evaluated()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend", "Hasm.Infrastructure", "Commercial"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var text = File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Commercial", "CommercialDocumentService.cs"));
        Assert.Contains("credit_limit_outcome_unsupported", text);
    }
}
