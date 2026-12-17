using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Alerts;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Tests.Recurring;

public class Master2RecurringAlertProjectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid CompanyA = Guid.NewGuid();
    private static readonly Guid CompanyB = Guid.NewGuid();
    private static readonly RecurringRunPolicy Policy = new(MaxAttempts: 3, StaleClaimAfter: TimeSpan.FromMinutes(30));

    private sealed class Clock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    /// <summary>Read-only store: every write member throws, so a projection that wrote would fail.</summary>
    private sealed class ReadOnlyStore : IRecurringRunStore
    {
        public Dictionary<(Guid Company, Guid Template), List<RecurringRunView>> Rows { get; } = [];
        public int Lists;
        public Task<IReadOnlyList<RecurringRunView>> ListAsync(Guid companyId, Guid templateId, CancellationToken ct)
        {
            Lists++;
            return Task.FromResult<IReadOnlyList<RecurringRunView>>(Rows.TryGetValue((companyId, templateId), out var r) ? [.. r] : []);
        }
        public Task<ConfigResult<RecurringRunClaim>> ClaimAsync(Guid actor, Guid companyId, Guid templateId, RecurrenceRule rule, int cycleIndex, DateOnly today, CancellationToken ct) => throw new InvalidOperationException("write");
        public Task<ConfigResult<RecurringRunView>> CompleteAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, string documentType, Guid documentId, CancellationToken ct) => throw new InvalidOperationException("write");
        public Task<ConfigResult<RecurringRunView>> FailAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, string reason, CancellationToken ct) => throw new InvalidOperationException("write");
        public Task<ConfigResult<RecurringRunView>> RetryAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, CancellationToken ct) => throw new InvalidOperationException("write");
    }

    private static RecurringRunView Row(Guid template, int cycle, RecurringRunStatus status, int attempt = 1, TimeSpan? age = null) =>
        new(Guid.NewGuid(), template, cycle, new DateOnly(2026, 1, 1).AddDays(cycle), status, null, null, status == RecurringRunStatus.Failed ? "secret failure text" : null, attempt, Guid.NewGuid(), Now - (age ?? TimeSpan.FromMinutes(1)), null, 1);

    private static Master2RecurringAlertProjection Make(ReadOnlyStore store, RecurringRunPolicy? policy = null) => new(store, policy ?? Policy, new Clock(Now));

    [Fact]
    public async Task Failed_rows_give_Failed_until_the_attempt_reaches_the_policy_bound_then_RetryExhausted_and_Produced_gives_none()
    {
        var t = Guid.NewGuid(); var store = new ReadOnlyStore();
        store.Rows[(CompanyA, t)] = [Row(t, 0, RecurringRunStatus.Failed, 1), Row(t, 1, RecurringRunStatus.Failed, 2), Row(t, 2, RecurringRunStatus.Failed, 3), Row(t, 3, RecurringRunStatus.Failed, 4), Row(t, 4, RecurringRunStatus.Produced, 1)];
        var r = await Make(store).ProjectAsync(CompanyA, [t], 0, 50, default);
        Assert.True(r.IsOk);
        Assert.Equal(new[] { RecurringAlertKind.Failed, RecurringAlertKind.Failed, RecurringAlertKind.RetryExhausted, RecurringAlertKind.RetryExhausted }, r.Alerts.Select(a => a.Kind).ToArray());
        Assert.Equal(new[] { 0, 1, 2, 3 }, r.Alerts.Select(a => a.CycleIndex).ToArray());
        Assert.Equal(RecurringAlertBuilder.Build(t, 2, RecurringAlertKind.RetryExhausted).DedupKey, r.Alerts[2].DedupKey);   // the existing builder and DedupKey
        Assert.DoesNotContain(r.Alerts, a => a.CycleIndex == 4);
    }

    [Fact]
    public async Task A_claim_gives_StaleClaimExpired_exactly_at_the_stale_span_and_not_before()
    {
        var t = Guid.NewGuid(); var store = new ReadOnlyStore();
        store.Rows[(CompanyA, t)] = [Row(t, 0, RecurringRunStatus.Claimed, age: TimeSpan.FromMinutes(29) + TimeSpan.FromSeconds(59)), Row(t, 1, RecurringRunStatus.Claimed, age: TimeSpan.FromMinutes(30)), Row(t, 2, RecurringRunStatus.Claimed, age: TimeSpan.FromHours(5))];
        var r = await Make(store).ProjectAsync(CompanyA, [t], 0, 50, default);
        Assert.Equal(new[] { 1, 2 }, r.Alerts.Select(a => a.CycleIndex).ToArray());
        Assert.All(r.Alerts, a => Assert.Equal(RecurringAlertKind.StaleClaimExpired, a.Kind));
    }

    [Fact]
    public async Task The_alerts_of_one_template_are_bounded_and_a_template_above_the_cap_is_refused_never_truncated()
    {
        var t = Guid.NewGuid(); var store = new ReadOnlyStore();
        store.Rows[(CompanyA, t)] = [.. Enumerable.Range(0, Master2RecurringAlertProjection.MaxAlertsPerTemplate).Select(i => Row(t, i, RecurringRunStatus.Failed))];
        var atCap = await Make(store).ProjectAsync(CompanyA, [t], 0, 50, default);
        Assert.True(atCap.IsOk);
        Assert.Equal(Master2RecurringAlertProjection.MaxAlertsPerTemplate, atCap.TotalDerived);
        store.Rows[(CompanyA, t)].Add(Row(t, Master2RecurringAlertProjection.MaxAlertsPerTemplate, RecurringRunStatus.Failed));
        var over = await Make(store).ProjectAsync(CompanyA, [t], 0, 50, default);
        Assert.Equal(Master2RecurringAlertProjection.TooManyAlertsForTemplate, over.RefusalCode);
        Assert.Empty(over.Alerts);
        // produced rows are not alerts: any number of them stays within the cap
        store.Rows[(CompanyA, t)] = [.. Enumerable.Range(0, Master2RecurringAlertProjection.MaxAlertsPerTemplate + 5).Select(i => Row(t, i, RecurringRunStatus.Produced))];
        Assert.True((await Make(store).ProjectAsync(CompanyA, [t], 0, 50, default)).IsOk);
    }

    [Fact]
    public async Task Alerts_that_durable_facts_cannot_prove_are_listed_as_not_derivable_and_never_claimed()
    {
        var t = Guid.NewGuid(); var store = new ReadOnlyStore();
        store.Rows[(CompanyA, t)] = [Row(t, 0, RecurringRunStatus.Produced)];
        var r = await Make(store).ProjectAsync(CompanyA, [t], 0, 50, default);
        Assert.Empty(r.Alerts);
        Assert.Equal(new[] { "transient_failure_not_durable", "awaiting_approval_not_durable" }, r.NotDerivable.ToArray());
        Assert.DoesNotContain(r.Alerts, a => a.Kind == RecurringAlertKind.AwaitingApproval);
    }

    [Fact]
    public async Task The_projection_is_company_bound_and_never_writes()
    {
        var t = Guid.NewGuid(); var store = new ReadOnlyStore();
        store.Rows[(CompanyB, t)] = [Row(t, 0, RecurringRunStatus.Failed, 3)];
        Assert.Empty((await Make(store).ProjectAsync(CompanyA, [t], 0, 50, default)).Alerts);          // company A never sees B's rows
        Assert.Single((await Make(store).ProjectAsync(CompanyB, [t], 0, 50, default)).Alerts);          // (a write member would have thrown)
    }

    [Fact]
    public async Task A_row_of_another_template_is_refused_not_trusted()
    {
        var t = Guid.NewGuid(); var store = new ReadOnlyStore();
        store.Rows[(CompanyA, t)] = [Row(Guid.NewGuid(), 0, RecurringRunStatus.Failed)];
        var r = await Make(store).ProjectAsync(CompanyA, [t], 0, 50, default);
        Assert.Equal((false, "recurring_alert_projection_run_fact_invalid"), (r.IsOk, r.RefusalCode));
        Assert.Empty(r.Alerts);
    }

    [Fact]
    public async Task Paging_is_exact_the_total_is_reported_and_a_request_above_a_cap_is_refused_never_clamped()
    {
        var t = Guid.NewGuid(); var store = new ReadOnlyStore();
        store.Rows[(CompanyA, t)] = [.. Enumerable.Range(0, 5).Select(i => Row(t, i, RecurringRunStatus.Failed))];
        var page = await Make(store).ProjectAsync(CompanyA, [t], 2, 2, default);
        Assert.Equal(5, page.TotalDerived);
        Assert.Equal(new[] { 2, 3 }, page.Alerts.Select(a => a.CycleIndex).ToArray());
        Assert.Equal("recurring_alert_projection_page_too_large", (await Make(store).ProjectAsync(CompanyA, [t], 0, 201, default)).RefusalCode);
        Assert.Equal(5, (await Make(store).ProjectAsync(CompanyA, [t], 0, 200, default)).Alerts.Count);   // the cap itself is allowed
        var many = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList();
        var lists = store.Lists;
        Assert.Equal("recurring_alert_projection_too_many_templates", (await Make(store).ProjectAsync(CompanyA, many, 0, 10, default)).RefusalCode);
        Assert.Equal(lists, store.Lists);                                                                // refused before any read
    }

    [Theory]
    [InlineData(true, 0, 10)]
    [InlineData(false, -1, 10)]
    [InlineData(false, 0, 0)]
    public async Task An_invalid_request_is_refused_before_any_read(bool emptyCompany, int offset, int limit)
    {
        var store = new ReadOnlyStore();
        var r = await Make(store).ProjectAsync(emptyCompany ? Guid.Empty : CompanyA, [Guid.NewGuid()], offset, limit, default);
        Assert.Equal(("recurring_alert_projection_request_invalid", 0), (r.RefusalCode, store.Lists));
        Assert.Equal("recurring_alert_projection_request_invalid", (await Make(store).ProjectAsync(CompanyA, [], 0, 10, default)).RefusalCode);
        Assert.Equal("recurring_alert_projection_request_invalid", (await Make(store).ProjectAsync(CompanyA, [Guid.Empty], 0, 10, default)).RefusalCode);
    }

    [Fact]
    public async Task An_invalid_policy_is_refused_and_the_failure_reason_text_never_reaches_an_alert()
    {
        var t = Guid.NewGuid(); var store = new ReadOnlyStore();
        store.Rows[(CompanyA, t)] = [Row(t, 0, RecurringRunStatus.Failed)];
        Assert.Equal("recurring_alert_projection_policy_invalid", (await Make(store, new RecurringRunPolicy(MaxAttempts: 0)).ProjectAsync(CompanyA, [t], 0, 10, default)).RefusalCode);
        var a = Assert.Single((await Make(store).ProjectAsync(CompanyA, [t], 0, 10, default)).Alerts);
        Assert.DoesNotContain("secret", System.Text.Json.JsonSerializer.Serialize(a));
    }

    [Fact]
    public async Task Duplicate_template_ids_do_not_duplicate_alerts()
    {
        var t = Guid.NewGuid(); var store = new ReadOnlyStore();
        store.Rows[(CompanyA, t)] = [Row(t, 0, RecurringRunStatus.Failed)];
        var r = await Make(store).ProjectAsync(CompanyA, [t, t], 0, 10, default);
        Assert.Equal((1, 1), (r.Alerts.Count, r.TotalDerived));
        Assert.Equal(1, store.Lists);
    }
}
