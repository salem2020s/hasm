using Hasm.Infrastructure.Approvals;

namespace Hasm.Infrastructure.Tests;

/// <summary>T-IDN-002 inert enforcement logic: allow-list gate, window rule, login alert hook.</summary>
public class EmergencySessionPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Open = Now.AddMinutes(10);

    [Fact]
    public void Non_emergency_session_is_not_decided_here_and_never_permitted_by_the_gate()
    {
        var d = EmergencySessionGate.Evaluate(false, "backup.run", null, Now);
        Assert.Equal(EmergencyGateDecision.NotEmergency, d);
        Assert.False(EmergencySessionGate.Permits(d));
    }

    [Theory]
    [InlineData("system.status.read")] [InlineData("audit.verify")] [InlineData("audit.anchor")]
    [InlineData("backup.run")] [InlineData("backup.verify")] [InlineData("users.state.read")]
    public void Every_allow_listed_permission_passes_inside_the_window(string p) =>
        Assert.True(EmergencySessionGate.Permits(EmergencySessionGate.Evaluate(true, p, Open, Now)));

    [Fact]
    public void Never_allowed_and_unknown_permissions_are_denied_with_distinct_causes()
    {
        foreach (var p in EmergencyAccessPolicy.NeverAllowed)
            Assert.Equal(EmergencyGateDecision.DeniedNeverAllowed, EmergencySessionGate.Evaluate(true, p, Open, Now));
        Assert.Equal(EmergencyGateDecision.DeniedNotOnAllowList, EmergencySessionGate.Evaluate(true, "invoice.post", Open, Now));
        Assert.Equal(EmergencyGateDecision.DeniedNotOnAllowList, EmergencySessionGate.Evaluate(true, "BACKUP.RUN", Open, Now));
        Assert.Equal(EmergencyGateDecision.DeniedNoPermission, EmergencySessionGate.Evaluate(true, null, Open, Now));
        Assert.Equal(EmergencyGateDecision.DeniedNoPermission, EmergencySessionGate.Evaluate(true, "  ", Open, Now));
    }

    [Fact]
    public void A_missing_ended_or_just_ended_window_denies_even_an_allowed_permission()
    {
        Assert.Equal(EmergencyGateDecision.DeniedWindowClosed, EmergencySessionGate.Evaluate(true, "backup.run", null, Now));
        Assert.Equal(EmergencyGateDecision.DeniedWindowClosed, EmergencySessionGate.Evaluate(true, "backup.run", Now, Now));
        Assert.Equal(EmergencyGateDecision.DeniedWindowClosed, EmergencySessionGate.Evaluate(true, "backup.run", Now.AddSeconds(-1), Now));
        Assert.True(EmergencyWindow.IsOpen(Now.AddTicks(1), Now));
    }

    [Fact]
    public void Window_end_respects_the_one_to_one_hundred_twenty_minute_cap()
    {
        Assert.Null(EmergencyWindow.EndFor(Now, 0));
        Assert.Null(EmergencyWindow.EndFor(Now, -5));
        Assert.Null(EmergencyWindow.EndFor(Now, 121));
        Assert.Equal(Now.AddMinutes(1), EmergencyWindow.EndFor(Now, 1));
        Assert.Equal(Now.AddMinutes(120), EmergencyWindow.EndFor(Now, 120));
    }

    private sealed class Sink(bool fail = false) : IEmergencyAlertSink
    {
        public List<EmergencyLoginAlert> Got { get; } = [];
        public Task DeliverAsync(EmergencyLoginAlert a, CancellationToken ct) { if (fail) throw new InvalidOperationException("down"); Got.Add(a); return Task.CompletedTask; }
    }

    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }

    [Theory]
    [InlineData(EmergencyLoginOutcome.Succeeded)] [InlineData(EmergencyLoginOutcome.WrongPassword)]
    [InlineData(EmergencyLoginOutcome.WrongSecondFactor)] [InlineData(EmergencyLoginOutcome.RefusedDisabled)] [InlineData(EmergencyLoginOutcome.RefusedWindowClosed)]
    public async Task Every_attempt_on_the_emergency_account_raises_one_alert_with_ids_only(EmergencyLoginOutcome o)
    {
        var s = new Sink(); var id = Guid.NewGuid();
        Assert.True(await new EmergencyLoginMonitor(s, new Clock()).OnLoginAttemptAsync(id, true, o));
        var a = Assert.Single(s.Got);
        Assert.Equal((id, o, Now), (a.UserId, a.Outcome, a.AtUtc));
        Assert.DoesNotContain(typeof(EmergencyLoginAlert).GetProperties(), p => p.PropertyType == typeof(string));
    }

    [Fact]
    public async Task Ordinary_accounts_raise_nothing_and_a_failing_sink_is_reported_not_thrown()
    {
        var s = new Sink();
        Assert.True(await new EmergencyLoginMonitor(s, new Clock()).OnLoginAttemptAsync(Guid.NewGuid(), false, EmergencyLoginOutcome.Succeeded));
        Assert.Empty(s.Got);
        Assert.False(await new EmergencyLoginMonitor(new Sink(true), new Clock()).OnLoginAttemptAsync(Guid.NewGuid(), true, EmergencyLoginOutcome.WrongPassword));
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        using var cts = new CancellationTokenSource(); cts.Cancel();
        var sink = new CancelSink();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new EmergencyLoginMonitor(sink, new Clock()).OnLoginAttemptAsync(Guid.NewGuid(), true, EmergencyLoginOutcome.Succeeded, cts.Token));
    }
    [Fact]
    public void A_far_future_end_is_denied_and_end_for_near_max_returns_null()
    {
        Assert.False(EmergencyWindow.IsOpen(Now.AddMinutes(121), Now));
        Assert.True(EmergencyWindow.IsOpen(Now.AddMinutes(120), Now));
        Assert.False(EmergencyWindow.IsOpen(DateTimeOffset.MaxValue, Now));
        Assert.Equal(EmergencyGateDecision.DeniedWindowClosed, EmergencySessionGate.Evaluate(true, "backup.run", Now.AddDays(3650), Now));
        Assert.Null(EmergencyWindow.EndFor(DateTimeOffset.MaxValue, 5));
        Assert.Null(EmergencyWindow.EndFor(DateTimeOffset.MaxValue.AddMinutes(-3), 5));
    }

    [Fact]
    public void A_never_allowed_permission_with_a_closed_window_is_a_window_denial_and_never_permitted()
    {
        var d = EmergencySessionGate.Evaluate(true, "role.grant", null, Now);
        Assert.Equal(EmergencyGateDecision.DeniedWindowClosed, d);
        Assert.False(EmergencySessionGate.Permits(d));
    }

    [Fact]
    public async Task A_cancellation_exception_without_a_cancelled_token_is_a_failed_delivery_not_a_crash_and_misuse_is_not_masked()
    {
        Assert.False(await new EmergencyLoginMonitor(new CancelSink(throwAlways: true), new Clock()).OnLoginAttemptAsync(Guid.NewGuid(), true, EmergencyLoginOutcome.Succeeded));
        Assert.Throws<ArgumentNullException>(() => new EmergencyLoginMonitor(null!, new Clock()));
        Assert.Throws<ArgumentNullException>(() => new EmergencyLoginMonitor(new Sink(), null!));
        await Assert.ThrowsAsync<NullReferenceException>(() => new EmergencyLoginMonitor(new NullRefSink(), new Clock()).OnLoginAttemptAsync(Guid.NewGuid(), true, EmergencyLoginOutcome.Succeeded));
    }
    private sealed class NullRefSink : IEmergencyAlertSink { public Task DeliverAsync(EmergencyLoginAlert a, CancellationToken ct) => throw new NullReferenceException(); }

    private sealed class CancelSink(bool throwAlways = false) : IEmergencyAlertSink { public Task DeliverAsync(EmergencyLoginAlert a, CancellationToken ct) { if (throwAlways) throw new OperationCanceledException(); ct.ThrowIfCancellationRequested(); return Task.CompletedTask; } }
}
