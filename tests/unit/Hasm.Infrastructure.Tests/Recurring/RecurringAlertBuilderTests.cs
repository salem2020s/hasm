using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Alerts;

namespace Hasm.Infrastructure.Tests.Recurring;

public class RecurringAlertBuilderTests
{
    private static readonly Guid T = new(5, 0, 0, new byte[8]);

    [Theory]
    [InlineData(RecurringAlertKind.Failed, RecurringAlertSeverity.Warning)]
    [InlineData(RecurringAlertKind.RetryExhausted, RecurringAlertSeverity.Critical)]
    [InlineData(RecurringAlertKind.StaleClaimExpired, RecurringAlertSeverity.Warning)]
    [InlineData(RecurringAlertKind.AwaitingApproval, RecurringAlertSeverity.Info)]
    public void Severity_table_pinned(RecurringAlertKind k, RecurringAlertSeverity s) { Assert.Equal(s, RecurringAlertBuilder.Build(T, 1, k).Severity); }

    [Theory]
    [InlineData(RecurringAlertKind.Failed, "recurring_cycle_failed")]
    [InlineData(RecurringAlertKind.RetryExhausted, "recurring_retry_exhausted")]
    [InlineData(RecurringAlertKind.StaleClaimExpired, "recurring_stale_claim_expired")]
    [InlineData(RecurringAlertKind.AwaitingApproval, "recurring_awaiting_approval")]
    public void Codes_pinned_and_message_key_only(RecurringAlertKind k, string code) { var a = RecurringAlertBuilder.Build(T, 1, k); Assert.Equal(code, a.Code); Assert.Equal("alerts." + code, a.MessageKey); }

    [Fact] public void Dedup_key_is_deterministic_per_template_cycle_kind() { Assert.Equal(RecurringAlertBuilder.Build(T, 2, RecurringAlertKind.Failed).DedupKey, RecurringAlertBuilder.Build(T, 2, RecurringAlertKind.Failed).DedupKey); Assert.NotEqual(RecurringAlertBuilder.Build(T, 2, RecurringAlertKind.Failed).DedupKey, RecurringAlertBuilder.Build(T, 3, RecurringAlertKind.Failed).DedupKey); Assert.NotEqual(RecurringAlertBuilder.Build(T, 2, RecurringAlertKind.Failed).DedupKey, RecurringAlertBuilder.Build(T, 2, RecurringAlertKind.RetryExhausted).DedupKey); }
    [Fact] public void One_alert_per_key_however_often_built() { var f = new RecurringRunOutcomeFact(T, 1, RecurringAlertKind.Failed); Assert.Single(RecurringAlertBuilder.BuildAll([f, f, f])); }
    [Fact] public void Distinct_kinds_same_cycle_both_kept() { Assert.Equal(2, RecurringAlertBuilder.BuildAll([new(T, 1, RecurringAlertKind.Failed), new(T, 1, RecurringAlertKind.RetryExhausted)]).Count); }
    [Fact] public void Order_independent_of_input_order() { RecurringRunOutcomeFact[] f = [new(T, 2, RecurringAlertKind.Failed), new(T, 1, RecurringAlertKind.Failed)]; Assert.Equal(RecurringAlertBuilder.BuildAll(f).Select(a => a.DedupKey), RecurringAlertBuilder.BuildAll(f.Reverse()).Select(a => a.DedupKey)); }
    [Fact] public void Event_mapping() { Assert.Equal(RecurringAlertKind.Failed, RecurringAlertBuilder.KindOf(RecurringCycleEvent.Failed)); Assert.Equal(RecurringAlertKind.RetryExhausted, RecurringAlertBuilder.KindOf(RecurringCycleEvent.RetryExhausted)); Assert.Equal(RecurringAlertKind.StaleClaimExpired, RecurringAlertBuilder.KindOf(RecurringCycleEvent.StaleClaimExpired)); Assert.Null(RecurringAlertBuilder.KindOf(RecurringCycleEvent.Produced)); Assert.Null(RecurringAlertBuilder.KindOf(RecurringCycleEvent.Claimed)); }
    [Fact] public void Safe_detail_is_type_name_never_message() { var d = RecurringAlertBuilder.SafeDetail(new InvalidOperationException("secret password=abc")); Assert.Equal("InvalidOperationException", d); Assert.DoesNotContain("secret", d); }
    [Fact] public void Empty_template_refused() { Assert.Throws<ArgumentException>(() => RecurringAlertBuilder.Build(Guid.Empty, 0, RecurringAlertKind.Failed)); }
    [Fact] public void Negative_cycle_refused() { Assert.Throws<ArgumentException>(() => RecurringAlertBuilder.Build(T, -1, RecurringAlertKind.Failed)); }
    [Fact] public void Unknown_kind_refused() { Assert.Throws<ArgumentOutOfRangeException>(() => RecurringAlertBuilder.Build(T, 0, (RecurringAlertKind)99)); }
}
