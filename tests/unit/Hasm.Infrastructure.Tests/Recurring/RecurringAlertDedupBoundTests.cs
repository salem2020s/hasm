using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Alerts;

namespace Hasm.Infrastructure.Tests.Recurring;

/// <summary>F11 (MASTER-01 review): the interim alert dedup is a bounded, process-local FLOOD GUARD (D-673), honest about eviction, and a failed publish does not suppress the alert for good. Mutations: remove the eviction loop (Count test fails); drop Remove-on-failure (retry test fails).</summary>
public class RecurringAlertDedupBoundTests
{
    private static readonly Guid Co = Guid.NewGuid();

    [Fact]
    public void The_set_never_exceeds_its_capacity_and_evicts_the_oldest_first()
    {
        var set = new BoundedDedupSet(3);
        foreach (var k in new[] { "a", "b", "c", "d", "e" }) Assert.True(set.TryAdd(k));
        Assert.Equal(3, set.Count);
        Assert.False(set.TryAdd("e")); Assert.False(set.TryAdd("d")); Assert.False(set.TryAdd("c"));
        Assert.True(set.TryAdd("a"));   // evicted long ago: may alert again (documented interim limitation)
    }

    [Fact]
    public void A_non_positive_capacity_is_refused() => Assert.Throws<ArgumentOutOfRangeException>(() => new BoundedDedupSet(0));

    [Fact]
    public void Many_distinct_cycles_do_not_grow_memory_beyond_the_cap_and_a_recent_duplicate_is_still_suppressed()
    {
        var sink = new AlertSink(); var set = new BoundedDedupSet(50); var obs = new RecurringAlertObserver(sink, set); var id = Guid.NewGuid();
        for (var i = 0; i < 1000; i++) obs.Observe(RecurringCycleEvent.Failed, Co, id, i, null);
        Assert.Equal(50, set.Count); Assert.Equal(1000, sink.Alerts.Count);
        obs.Observe(RecurringCycleEvent.Failed, Co, id, 999, null);
        Assert.Equal(1000, sink.Alerts.Count);
    }

    /// <summary>Eviction never suppresses a DIFFERENT key: a key that was never published always alerts, however full the set is.</summary>
    [Fact]
    public void A_full_set_never_suppresses_a_key_it_has_not_seen()
    {
        var sink = new AlertSink(); var set = new BoundedDedupSet(2); var obs = new RecurringAlertObserver(sink, set); var id = Guid.NewGuid();
        for (var i = 0; i < 10; i++) obs.Observe(RecurringCycleEvent.Failed, Co, id, i, null);
        Assert.Equal(10, sink.Alerts.Count);
        Assert.Equal(10, sink.Alerts.Select(a => a.DedupKey).Distinct().Count());
    }

    private sealed class FlakySink : IRecurringAlertSink
    {
        public int Calls; public List<RecurringAlert> Alerts { get; } = [];
        public void Publish(RecurringAlert a) { if (Calls++ == 0) throw new InvalidOperationException("down"); Alerts.Add(a); }
    }

    [Fact]
    public void A_failed_publish_is_forgotten_so_the_next_event_can_alert()
    {
        var sink = new FlakySink(); var obs = new RecurringAlertObserver(sink); var id = Guid.NewGuid();
        obs.Observe(RecurringCycleEvent.Failed, Co, id, 1, null);   // sink down: swallowed
        Assert.Empty(sink.Alerts);
        obs.Observe(RecurringCycleEvent.Failed, Co, id, 1, null);   // retried
        obs.Observe(RecurringCycleEvent.Failed, Co, id, 1, null);   // now deduplicated
        Assert.Single(sink.Alerts);
    }

    [Fact]
    public async Task Concurrent_duplicates_publish_exactly_once()
    {
        var sink = new AlertSink(); var obs = new RecurringAlertObserver(sink); var id = Guid.NewGuid();
        await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() => obs.Observe(RecurringCycleEvent.RetryExhausted, Co, id, 7, null))));
        Assert.Single(sink.Alerts);
    }

    [Fact]
    public void Repeated_failures_never_grow_the_structure_beyond_its_capacity()
    {
        var set = new BoundedDedupSet(10);
        for (var i = 0; i < 1000; i++) { Assert.True(set.TryAdd("k" + (i % 3))); set.Remove("k" + (i % 3)); }
        Assert.Equal(0, set.Count); Assert.Equal(0, set.QueueLength);
        var sink = new FlakyAlways(); var obs = new RecurringAlertObserver(sink, set); var id = Guid.NewGuid();
        for (var i = 0; i < 1000; i++) obs.Observe(RecurringCycleEvent.Failed, Co, id, i % 5, null);   // every publish fails: each key is forgotten again
        Assert.True(set.QueueLength <= 10); Assert.Equal(set.Count, set.QueueLength);
    }

    private sealed class FlakyAlways : IRecurringAlertSink { public void Publish(RecurringAlert a) => throw new InvalidOperationException("down"); }

    [Fact]
    public void A_removed_and_re_added_key_is_not_evicted_early_by_a_stale_queue_entry()
    {
        var set = new BoundedDedupSet(3);
        Assert.True(set.TryAdd("a")); set.Remove("a"); Assert.True(set.TryAdd("b")); Assert.True(set.TryAdd("c")); Assert.True(set.TryAdd("a"));
        Assert.Equal(3, set.Count); Assert.Equal(3, set.QueueLength);
        Assert.False(set.TryAdd("b")); Assert.False(set.TryAdd("c")); Assert.False(set.TryAdd("a"));   // nothing was evicted: a stale "a" entry would have dropped it when the 4th key arrived
        Assert.True(set.TryAdd("d"));   // only now the oldest live key (b) goes
        Assert.True(set.TryAdd("b"));
    }
}
