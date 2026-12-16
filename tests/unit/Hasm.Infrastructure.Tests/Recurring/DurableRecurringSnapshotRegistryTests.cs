using Hasm.Infrastructure.Recurring;

namespace Hasm.Infrastructure.Tests.Recurring;

/// <summary>N-2: the durable registry adapter over the insert-only snapshot ledger port (in-memory reference; the SQL table needs an authorized migration).</summary>
public class DurableRecurringSnapshotRegistryTests
{
    private static readonly string H1 = new('a', 64), H2 = new('b', 64);
    private readonly InMemoryRecurringSnapshotLedger _ledger = new();
    private DurableRecurringSnapshotRegistry Reg() => new(_ledger);

    [Fact] public async Task First_is_recorded_then_same_hash_matches_and_a_different_hash_is_changed_and_never_overwrites()
    {
        var id = Guid.NewGuid(); var r = Reg();
        Assert.Equal(RecurringSnapshotCheck.Recorded, await r.RecordOrVerifyAsync(id, 0, H1, default));
        Assert.Equal(RecurringSnapshotCheck.Matches, await r.RecordOrVerifyAsync(id, 0, H1, default));
        Assert.Equal(RecurringSnapshotCheck.Changed, await r.RecordOrVerifyAsync(id, 0, H2, default));
        Assert.Equal(RecurringSnapshotCheck.Matches, await r.RecordOrVerifyAsync(id, 0, H1, default));   // the first hash is still the stored one
        Assert.Equal(1, _ledger.RowCount);
    }

    [Fact] public async Task Cycles_and_templates_are_independent() 
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var r = Reg();
        Assert.Equal(RecurringSnapshotCheck.Recorded, await r.RecordOrVerifyAsync(a, 0, H1, default));
        Assert.Equal(RecurringSnapshotCheck.Recorded, await r.RecordOrVerifyAsync(a, 1, H2, default));
        Assert.Equal(RecurringSnapshotCheck.Recorded, await r.RecordOrVerifyAsync(b, 0, H2, default));
        Assert.Equal(3, _ledger.RowCount);
    }

    [Fact] public async Task A_second_registry_instance_over_the_same_ledger_sees_the_first_hash_like_a_restart()
    {
        var id = Guid.NewGuid();
        await Reg().RecordOrVerifyAsync(id, 4, H1, default);
        Assert.Equal(RecurringSnapshotCheck.Changed, await Reg().RecordOrVerifyAsync(id, 4, H2, default));
    }

    [Theory] [InlineData("")] [InlineData("abc")] [InlineData("ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789")] [InlineData(null)]
    public async Task Malformed_hash_fails_closed_and_writes_nothing(string? bad)
    {
        Assert.Equal(RecurringSnapshotCheck.Changed, await Reg().RecordOrVerifyAsync(Guid.NewGuid(), 0, bad!, default));
        Assert.Equal(0, _ledger.RowCount);
    }

    [Fact] public async Task Empty_template_or_negative_cycle_fails_closed()
    {
        Assert.Equal(RecurringSnapshotCheck.Changed, await Reg().RecordOrVerifyAsync(Guid.Empty, 0, H1, default));
        Assert.Equal(RecurringSnapshotCheck.Changed, await Reg().RecordOrVerifyAsync(Guid.NewGuid(), -1, H1, default));
        Assert.Equal(0, _ledger.RowCount);
    }

    [Fact] public async Task Concurrent_first_writers_with_different_hashes_exactly_one_wins()
    {
        var id = Guid.NewGuid(); var r = Reg();
        var res = await Task.WhenAll(Enumerable.Range(0, 40).Select(i => Task.Run(() => r.RecordOrVerifyAsync(id, 0, i % 2 == 0 ? H1 : H2, default))));
        Assert.Equal(1, res.Count(x => x == RecurringSnapshotCheck.Recorded));
        Assert.Equal(1, _ledger.RowCount);
    }

    [Fact] public async Task A_ledger_that_claims_an_insert_of_another_hash_is_not_trusted()
    {
        var r = new DurableRecurringSnapshotRegistry(new LyingLedger());
        Assert.Equal(RecurringSnapshotCheck.Changed, await r.RecordOrVerifyAsync(Guid.NewGuid(), 0, H1, default));
    }

    private sealed class LyingLedger : IRecurringSnapshotLedger
    { public Task<(bool, string)> InsertIfAbsentAsync(Guid t, int c, string s, CancellationToken ct) => Task.FromResult((true, new string('c', 64))); }
}
