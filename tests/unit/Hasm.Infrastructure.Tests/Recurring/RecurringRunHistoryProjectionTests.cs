using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.History;

namespace Hasm.Infrastructure.Tests.Recurring;

public class RecurringRunHistoryProjectionTests
{
    private static readonly Guid T = new(9, 0, 0, new byte[8]);
    private static RecurringRunView R(int cycle, RecurringRunStatus s, int attempt = 1, Guid? tpl = null, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), tpl ?? T, cycle, new DateOnly(2026, 1, 1).AddDays(cycle), s, null, null, null, attempt, Guid.NewGuid(), DateTimeOffset.UnixEpoch, null, 1);

    [Fact] public void Empty_history_is_valid() { var h = RecurringRunHistoryProjection.Project(T, [], 0, 10); Assert.Equal(0, h.Total); Assert.Empty(h.Page); Assert.Null(h.LastProduced); Assert.Equal(0, h.MaxAttemptsUsed); }
    [Fact] public void Ordered_by_cycle_ascending() { var h = RecurringRunHistoryProjection.Project(T, [R(2, RecurringRunStatus.Produced), R(0, RecurringRunStatus.Produced), R(1, RecurringRunStatus.Failed)], 0, 10); Assert.Equal([0, 1, 2], h.Page.Select(r => r.CycleIndex)); }
    [Fact] public void Ties_broken_by_id() { var a = new Guid(1, 0, 0, new byte[8]); var b = new Guid(2, 0, 0, new byte[8]); var h = RecurringRunHistoryProjection.Project(T, [R(0, RecurringRunStatus.Claimed, id: b), R(0, RecurringRunStatus.Claimed, id: a)], 0, 10); Assert.Equal(a, h.Page[0].Id); }
    [Fact] public void Counts_equal_list_length() { var h = RecurringRunHistoryProjection.Project(T, [R(0, RecurringRunStatus.Produced), R(1, RecurringRunStatus.Failed), R(2, RecurringRunStatus.Claimed), R(3, RecurringRunStatus.Produced)], 0, 10); Assert.Equal(4, h.Total); Assert.Equal(h.Total, h.Claimed + h.Produced + h.Failed); Assert.Equal(2, h.Produced); }
    [Fact] public void Last_produced_and_failed_are_highest_cycle() { var h = RecurringRunHistoryProjection.Project(T, [R(0, RecurringRunStatus.Produced), R(3, RecurringRunStatus.Produced), R(1, RecurringRunStatus.Failed), R(2, RecurringRunStatus.Failed)], 0, 10); Assert.Equal(3, h.LastProduced!.CycleIndex); Assert.Equal(2, h.LastFailed!.CycleIndex); }
    [Fact] public void Attempts_used_is_max() { Assert.Equal(3, RecurringRunHistoryProjection.Project(T, [R(0, RecurringRunStatus.Failed, 3), R(1, RecurringRunStatus.Produced, 1)], 0, 10).MaxAttemptsUsed); }
    [Fact] public void Other_templates_excluded() { Assert.Equal(1, RecurringRunHistoryProjection.Project(T, [R(0, RecurringRunStatus.Produced), R(0, RecurringRunStatus.Produced, tpl: Guid.NewGuid())], 0, 10).Total); }
    [Fact] public void Paging_window_deterministic_and_total_stable() { var rows = Enumerable.Range(0, 5).Select(i => R(i, RecurringRunStatus.Produced)).ToList(); var h = RecurringRunHistoryProjection.Project(T, rows, 2, 2); Assert.Equal([2, 3], h.Page.Select(r => r.CycleIndex)); Assert.Equal(5, h.Total); }
    [Fact] public void Limit_above_cap_refused_not_clamped() { Assert.Throws<ArgumentOutOfRangeException>(() => RecurringRunHistoryProjection.Project(T, [], 0, 201)); Assert.Equal(200, RecurringRunHistoryProjection.Project(T, [], 0, 200).Page.Count + 200); }
    [Theory] [InlineData(-1, 5)] [InlineData(0, 0)]
    public void Bad_bounds_refused(int o, int l) { Assert.Throws<ArgumentOutOfRangeException>(() => RecurringRunHistoryProjection.Project(T, [], o, l)); }
}
