using Hasm.Infrastructure.Access;
using System.Text.Json;
using Hasm.Infrastructure.Inbox;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Preferences;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Notification Center (D-576) S1-S3, pure parts: the shared decision predicates the decide paths and the inbox both use (NC-T-02 rules), the unread / mute / alert-digest rules (NC-T-08, NC-T-09 rule level),
/// the fail-closed fan-out (NC-T-12) and the two preference keys. No database; the PostgreSQL behaviour is covered by NotificationCenterTests in the integration suite.
/// </summary>
public class NotificationCenterUnitTests
{
    private static readonly Guid Maker = Guid.NewGuid(), Submitter = Guid.NewGuid(), Editor = Guid.NewGuid(), Checker = Guid.NewGuid(), Role = Guid.NewGuid();

    [Fact]
    public void NC_T_02_the_creator_and_the_submitter_are_never_eligible_and_others_are()
    {
        Assert.True(ApprovalEligibility.IsCreatorOrSubmitter(Maker, Maker, Submitter));
        Assert.True(ApprovalEligibility.IsCreatorOrSubmitter(Submitter, Maker, Submitter));
        Assert.False(ApprovalEligibility.IsCreatorOrSubmitter(Checker, Maker, Submitter));
        Assert.False(ApprovalEligibility.IsCreatorOrSubmitter(Checker, Maker, null));
        // independence (commercial, cash): creator, last editor and submitter are all excluded; a missing editor/submitter never matches
        foreach (var u in new[] { Maker, Editor, Submitter }) Assert.True(ApprovalEligibility.IsNotIndependent(u, Maker, Editor, Submitter));
        Assert.False(ApprovalEligibility.IsNotIndependent(Checker, Maker, Editor, Submitter));
        Assert.False(ApprovalEligibility.IsNotIndependent(Checker, Maker, null, null));
        // stock documents and stocktakes: only the submitter is excluded
        Assert.True(ApprovalEligibility.IsSubmitter(Submitter, Submitter));
        Assert.False(ApprovalEligibility.IsSubmitter(Maker, Submitter));
        Assert.False(ApprovalEligibility.IsSubmitter(Maker, null));
    }

    [Fact]
    public void NC_T_03_the_open_stage_is_the_first_incomplete_one_and_a_role_bound_stage_needs_its_role()
    {
        IReadOnlyList<ApprovalStageProgress> plan = [new(1, 1, 1, null), new(2, 2, 1, Role), new(3, 1, 0, null)];
        var open = ApprovalEligibility.OpenStage(plan);
        Assert.Equal(2, open!.Stage);
        Assert.True(ApprovalEligibility.StageRoleMissing(open, null));                           // none supplied = none held (fail closed)
        Assert.True(ApprovalEligibility.StageRoleMissing(open, new HashSet<Guid> { Guid.NewGuid() }));
        Assert.False(ApprovalEligibility.StageRoleMissing(open, new HashSet<Guid> { Role }));
        Assert.False(ApprovalEligibility.StageRoleMissing(new ApprovalStageProgress(1, 1, 0, null), null));   // an unbound stage takes any approver
        Assert.Null(ApprovalEligibility.OpenStage([new(1, 1, 1, null)]));                         // complete
        Assert.Null(ApprovalEligibility.OpenStage([]));                                           // no plan
        var decided = new ApprovalDecisionView(1, "journal_entry", Guid.NewGuid(), 3, Checker, true, DateTimeOffset.UtcNow, null);
        Assert.True(ApprovalEligibility.AlreadyDecided([decided], Checker, 3));
        Assert.False(ApprovalEligibility.AlreadyDecided([decided], Checker, 4));                  // a new revision needs a new decision
        Assert.False(ApprovalEligibility.AlreadyDecided([decided], Maker, 3));
    }

    private static InboxItem Item(string state, DateTimeOffset at, string source = InboxSources.Journal) =>
        new(source, Guid.NewGuid(), "normal", state, null, "2026-03-10", Guid.NewGuid(), "100", "JOD", Maker, at, null, null, 1, "/accounting/journal/x");

    private static InboxAlert Alert(string key) => new(InboxSources.LowStock, key, "/inventory/stock-balances", new Dictionary<string, string?>());

    [Fact]
    public void NC_T_08_unread_counts_follow_the_watermark_the_alert_digest_and_the_mute_settings()
    {
        var t0 = new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);
        IReadOnlyList<InboxItem> waiting = [Item("pending", t0.AddMinutes(-5)), Item("pending", t0.AddMinutes(5))];
        IReadOnlyList<InboxItem> mine = [Item("pending", t0.AddMinutes(10)), Item("approved", t0.AddMinutes(-1)), Item("rejected", t0.AddMinutes(1))];
        IReadOnlyList<InboxAlert> alerts = [Alert("a"), Alert("b")];

        var none = InboxService.Summarize(waiting, mine, alerts, [], [], InboxPreferences.None);   // never seen: everything decided or waiting is unread
        Assert.Equal((2, 2), (none.Approvals.Total, none.Approvals.Unread));
        Assert.Equal((3, 2), (none.MyRequests.Total, none.MyRequests.Unread));                         // a pending own request is never "unread"
        Assert.Equal((2, 2), (none.Alerts.Total, none.Alerts.Unread));
        Assert.Equal(6, none.Unread);

        var seen = InboxService.Summarize(waiting, mine, alerts, [], [], new InboxPreferences(t0, none.AlertsDigest, []));
        Assert.Equal((1, 1, 0), (seen.Approvals.Unread, seen.MyRequests.Unread, seen.Alerts.Unread));
        // a changed alert set is unread again, whatever the watermark
        var changed = InboxService.Summarize(waiting, mine, [Alert("a"), Alert("c")], [], [], new InboxPreferences(t0, none.AlertsDigest, []));
        Assert.Equal(2, changed.Alerts.Unread);
        // mute affects only the indicator, never the totals
        var muted = InboxService.Summarize(waiting, mine, alerts, [], [], new InboxPreferences(null, null, [InboxCategories.Approvals, InboxCategories.Alerts]));
        Assert.Equal((2, 0, 2, 0, 2), (muted.Approvals.Total, muted.Approvals.Unread, muted.Alerts.Total, muted.Alerts.Unread, muted.MyRequests.Unread));
        Assert.Equal(2, muted.Unread);
        // no alert: nothing unread, and the digest is stable
        Assert.Equal(0, InboxService.Summarize([], [], [], [], [], InboxPreferences.None).Unread);
    }

    [Fact]
    public void The_alert_digest_is_order_independent_and_changes_with_the_set()
    {
        Assert.Equal(InboxService.DigestOf([Alert("a"), Alert("b")]), InboxService.DigestOf([Alert("b"), Alert("a")]));
        Assert.NotEqual(InboxService.DigestOf([Alert("a")]), InboxService.DigestOf([Alert("a"), Alert("b")]));
        Assert.Matches("^[0-9a-f]{32}$", InboxService.DigestOf([]));
    }

    private sealed record FakeSource(string Key, Func<CancellationToken, Task<InboxSourceResult<InboxItem>>> Run);

    [Fact]
    public async Task NC_T_12_a_failing_or_slow_source_is_excluded_and_named_and_the_others_still_answer()
    {
        var ok = new FakeSource("ok", _ => Task.FromResult(new InboxSourceResult<InboxItem>([Item("pending", DateTimeOffset.UtcNow)], false)));
        var cut = new FakeSource("cut", _ => Task.FromResult(new InboxSourceResult<InboxItem>([Item("pending", DateTimeOffset.UtcNow)], true)));
        var broken = new FakeSource("broken", _ => throw new InvalidOperationException("database down"));
        var slow = new FakeSource("slow", async ct => { await Task.Delay(TimeSpan.FromSeconds(30), ct); return InboxSourceResult<InboxItem>.Empty; });
        using var release = new ManualResetEventSlim(false);
        var deaf = new FakeSource("deaf", _ => { release.Wait(TimeSpan.FromSeconds(60)); return Task.FromResult(InboxSourceResult<InboxItem>.Empty); });   // blocks a thread and ignores its token; released by the test in the finally below (V-24)
        var started = DateTime.UtcNow;
        InboxList<InboxItem> r;
        try
        {
            // V-24: the healthy-source bound is generous so that a starved thread pool on a small CI runner (the deaf source pins one thread) cannot exclude the healthy sources
            r = await InboxService.FanOutAsync<FakeSource, InboxItem>([ok, cut, broken, slow, deaf], s => s.Key, (s, ct) => s.Run(ct), TimeSpan.FromSeconds(10), null, default);
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(30), "the fan-out waited for a source beyond its bound");   // the deaf source alone would block for 60 s
        }
        finally { release.Set(); }
        Assert.Equal(2, r.Items.Count);
        Assert.Equal(["broken", "deaf", "slow"], r.Unavailable.Order(StringComparer.Ordinal));
        Assert.Equal(["cut"], r.Truncated);
    }

    [Fact]
    public async Task The_callers_own_cancellation_propagates_instead_of_marking_sources_unavailable()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var slow = new FakeSource("slow", async ct => { await Task.Delay(TimeSpan.FromSeconds(5), ct); return InboxSourceResult<InboxItem>.Empty; });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => InboxService.FanOutAsync<FakeSource, InboxItem>([slow], s => s.Key, (s, ct) => s.Run(ct), TimeSpan.FromSeconds(1), null, cts.Token));
    }

    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;

    [Theory]
    [InlineData("notificationsSeen", """{"seenAtUtc":"2026-12-11T08:00:00Z"}""", true)]
    [InlineData("notificationsSeen", """{"seenAtUtc":"2026-12-11T08:00:00Z","alertsDigest":"0123456789abcdef0123456789abcdef"}""", true)]
    [InlineData("notificationsSeen", """{"seenAtUtc":"2026-12-11 08:00:00"}""", false)]
    [InlineData("notificationsSeen", """{"seenAtUtc":"2026-12-11T08:00:00+01:00"}""", false)]
    [InlineData("notificationsSeen", """{"alertsDigest":"0123456789abcdef0123456789abcdef"}""", false)]
    [InlineData("notificationsSeen", """{"seenAtUtc":"2026-12-11T08:00:00Z","alertsDigest":"XYZ"}""", false)]
    [InlineData("notificationsSeen", """{"seenAtUtc":"2026-12-11T08:00:00Z","userId":"x"}""", false)]
    [InlineData("notificationsMute", """{"categories":[]}""", true)]
    [InlineData("notificationsMute", """{"categories":["approvals","alerts"]}""", true)]
    [InlineData("notificationsMute", """{"categories":["approvals","approvals"]}""", false)]
    [InlineData("notificationsMute", """{"categories":["security"]}""", false)]
    [InlineData("notificationsMute", """{}""", false)]
    public void NC_T_09_the_notification_keys_accept_only_their_closed_schema(string key, string json, bool valid) =>
        Assert.Equal(valid, UserPreferenceRegistry.TryGet(key, out var d) && d.Schema.IsValid(J(json)));

    [Fact]
    public void NC_T_09_the_notification_keys_are_per_company_only()
    {
        foreach (var key in new[] { InboxService.SeenKey, InboxService.MuteKey })
        {
            Assert.True(UserPreferenceRegistry.TryGet(key, out var d));
            Assert.False(UserPreferenceRegistry.ScopeFits(d, null, ""));                              // the company is mandatory
            Assert.True(UserPreferenceRegistry.ScopeFits(d, Guid.NewGuid(), ""));
            Assert.False(UserPreferenceRegistry.ScopeFits(d, Guid.NewGuid(), "inbox"));                 // never per screen
        }
    }

    [Fact]
    public void M2_the_per_user_guard_admits_at_most_two_computations_per_user_and_releases_exactly_once()
    {
        var guard = new InboxRequestGuard();
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var l1 = guard.TryEnter(a);
        var l2 = guard.TryEnter(a);
        Assert.NotNull(l1); Assert.NotNull(l2);
        Assert.Null(guard.TryEnter(a));                                              // the third concurrent one is refused
        Assert.Equal(2, guard.InFlight(a));                                          // the refusal took nothing
        Assert.NotNull(guard.TryEnter(b));                                           // another user is independent
        l1!.Dispose(); l1.Dispose();                                                 // a double dispose releases once
        Assert.Equal(1, guard.InFlight(a));
        using var again = guard.TryEnter(a);
        Assert.NotNull(again);
        l2!.Dispose();
    }

    [Fact]
    public async Task L7_releasing_a_slot_that_is_not_held_returns_instead_of_spinning()
    {
        var guard = new InboxRequestGuard();
        var u = Guid.NewGuid();
        var done = Task.Run(() => guard.Release(u));                                  // absent key: must return at once
        Assert.Same(done, await Task.WhenAny(done, Task.Delay(TimeSpan.FromSeconds(10))));
        Assert.Equal(0, guard.InFlight(u));
        Assert.NotNull(guard.TryEnter(u));                                           // the guard still works afterwards
    }

    [Fact]
    public async Task M2_detail_reads_per_list_are_bounded_and_reported_as_truncated()
    {
        var reads = 0;
        var rows = Enumerable.Range(0, InboxLimits.DetailReadsPerList + 7).ToList();
        var r = await InboxAdapter.CollectDetailedAsync(rows, _ => { reads++; return Task.FromResult<InboxItem?>(null); });
        Assert.Equal(InboxLimits.DetailReadsPerList, reads);
        Assert.True(r.Truncated);
        Assert.False((await InboxAdapter.CollectDetailedAsync(rows.Take(3).ToList(), _ => Task.FromResult<InboxItem?>(null))).Truncated);
    }

    [Fact]
    public async Task M1_a_capped_source_page_whose_total_exceeds_it_is_reported_truncated_also_after_filtering()
    {
        IReadOnlyList<int> page = [1, 2, 3];
        var marked = InboxAdapter.Marked(page, total: 10);
        Assert.True((await InboxAdapter.CollectAsync(marked, _ => Task.FromResult<InboxItem?>(null))).Truncated);
        Assert.True((await InboxAdapter.CollectDetailedAsync(InboxAdapter.Filter(marked, x => x > 1), _ => Task.FromResult<InboxItem?>(null))).Truncated);
        Assert.Equal([2, 3], InboxAdapter.Filter(marked, x => x > 1));
        Assert.False((await InboxAdapter.CollectAsync(InboxAdapter.Marked(page, total: 3), _ => Task.FromResult<InboxItem?>(null))).Truncated);
    }

    [Fact]
    public void NC_S7_the_cheque_alert_has_a_stable_id_and_marks_overdue_versus_due_soon()
    {
        var id = Guid.NewGuid(); var branch = Guid.NewGuid();
        var c = new Hasm.Infrastructure.Cheques.ChequeView(id, Hasm.Infrastructure.Ledger.ChequeDirection.Incoming, Hasm.Infrastructure.Ledger.ChequeState.Portfolio, branch, "Bank", "N-1", null, "JOD", 12.500m,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 10), 1, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        var overdue = ChequeDueAlertSource.ToAlert(new Hasm.Infrastructure.Cheques.ChequeDueItem(c, -2));
        var soon = ChequeDueAlertSource.ToAlert(new Hasm.Infrastructure.Cheques.ChequeDueItem(c, 0));
        Assert.Equal(id.ToString("N"), overdue.Key); Assert.Equal(overdue.Key, soon.Key);
        Assert.Equal(InboxSources.Cheque, overdue.Source);
        Assert.Equal("overdue", overdue.Fields["status"]); Assert.Equal("-2", overdue.Fields["daysToDue"]);
        Assert.Equal("dueSoon", soon.Fields["status"]);
        Assert.Equal("12.500", soon.Fields["amount"]); Assert.Equal("2026-12-10", soon.Fields["dueDate"]); Assert.Null(soon.Fields["partyId"]);
    }

    [Fact]
    public void NC_S7_the_receivable_due_alert_has_a_stable_id_a_status_by_day_and_the_existing_screen_link()
    {
        var doc = Guid.NewGuid(); var party = Guid.NewGuid(); var branch = Guid.NewGuid();
        var item = new Hasm.Infrastructure.Receivables.OpenItem(doc, "sales_invoice", "INV-1", party, branch, "JOD", new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 10), 120.500m, 20.250m);
        var today = new DateOnly(2026, 12, 12);
        var overdue = ReceivablesDueAlertSource.ToAlert(Hasm.Infrastructure.Receivables.ReceivablesReadService.Receivable, item, today);
        var soon = ReceivablesDueAlertSource.ToAlert(Hasm.Infrastructure.Receivables.ReceivablesReadService.Payable, item, new DateOnly(2026, 12, 10));
        Assert.Equal(doc.ToString("N"), overdue.Key); Assert.Equal(InboxSources.ReceivableDue, overdue.Source); Assert.Equal("/accounting/receivables", overdue.Link);
        Assert.Equal("overdue", overdue.Fields["status"]); Assert.Equal("-2", overdue.Fields["daysToDue"]); Assert.Equal("receivable", overdue.Fields["kind"]);
        Assert.Equal("dueSoon", soon.Fields["status"]); Assert.Equal("0", soon.Fields["daysToDue"]); Assert.Equal("payable", soon.Fields["kind"]);
        Assert.Equal("100.250", soon.Fields["openAmount"]); Assert.Equal("2026-12-10", soon.Fields["dueDate"]); Assert.Equal("INV-1", soon.Fields["number"]);
    }

    [Fact]
    public async Task Alerts_keep_the_due_date_order_of_the_receivable_source_like_the_cheque_source()
    {
        var svc = new InboxService(null!, [], [new FakeAlertSource(InboxSources.ReceivableDue, "ff", "11", "aa"), new FakeAlertSource(InboxSources.Cheque, "z", "a")], null, TimeProvider.System);
        var r = await svc.AlertsAsync(Guid.NewGuid(), Guid.NewGuid(), null!, default);
        Assert.Equal(["cheque_due:z", "cheque_due:a", "receivable_due:ff", "receivable_due:11", "receivable_due:aa"], r.Items.Select(a => a.Source + ":" + a.Key));
    }

    private sealed class FakeAlertSource(string key, params string[] keys) : IInboxAlertSource
    {
        public string Key => key;
        public Task<InboxSourceResult<InboxAlert>> AlertsAsync(Guid userId, Guid companyId, EffectivePermissions permissions, CancellationToken ct) =>
            Task.FromResult(new InboxSourceResult<InboxAlert>([.. keys.Select(k => new InboxAlert(key, k, "/x", new Dictionary<string, string?>()))], false));
    }

    [Fact]
    public async Task Alerts_order_by_source_keep_the_cheque_sources_own_order_and_sort_the_other_sources_by_key()
    {
        // S7 review Low: the tie order was only covered by the PostgreSQL test. The cheque source returns its keys earliest-due-first (NOT key order); low_stock returns keys unsorted.
        var svc = new InboxService(null!, [], [new FakeAlertSource(InboxSources.Cheque, "ff", "11", "aa"), new FakeAlertSource(InboxSources.LowStock, "c", "a", "b")], null, TimeProvider.System);
        var r = await svc.AlertsAsync(Guid.NewGuid(), Guid.NewGuid(), null!, default);
        Assert.Equal(["cheque_due:ff", "cheque_due:11", "cheque_due:aa", "low_stock:a", "low_stock:b", "low_stock:c"], r.Items.Select(a => a.Source + ":" + a.Key));
    }
}
