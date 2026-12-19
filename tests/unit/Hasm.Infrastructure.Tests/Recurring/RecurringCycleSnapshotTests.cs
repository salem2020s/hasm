using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Cycle;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

public class RecurringCycleSnapshotTests
{
    private static readonly Guid Id = new(7, 0, 0, new byte[8]);
    private static RecurringCycleSnapshot S(int cycle = 0, long rev = 1, string type = "SalesInvoice", string payload = "p1", RecurrenceUnit u = RecurrenceUnit.Month, int every = 1, string? end = null, string tz = "Asia/Riyadh") =>
        RecurringCycleSnapshot.Create(Id, cycle, rev, type, payload, u, every, new DateOnly(2026, 1, 31), end is null ? null : DateOnly.Parse(end), tz);

    [Fact] public void Same_input_same_hash_and_text() { Assert.Equal(S().Sha256, S().Sha256); Assert.Equal(S().CanonicalText, S().CanonicalText); Assert.Equal(64, S().Sha256.Length); }
    [Fact] public void Canonical_text_is_fixed_order_json() { Assert.StartsWith("{\"cycleIndex\":0,\"documentType\":\"SalesInvoice\",\"end\":null,", S().CanonicalText); }
    [Fact]
    public void Any_field_change_changes_hash()
    {
        var h = S().Sha256;
        Assert.NotEqual(h, S(cycle: 1).Sha256); Assert.NotEqual(h, S(rev: 2).Sha256); Assert.NotEqual(h, S(type: "Quote").Sha256); Assert.NotEqual(h, S(payload: "p2").Sha256);
        Assert.NotEqual(h, S(u: RecurrenceUnit.Week).Sha256); Assert.NotEqual(h, S(every: 2).Sha256); Assert.NotEqual(h, S(end: "2027-01-01").Sha256); Assert.NotEqual(h, S(tz: "UTC").Sha256);
    }
    [Fact] public void Edit_for_next_cycle_does_not_touch_stored_snapshot() { var c0 = S(0, 1, payload: "old"); var before = c0.Sha256; var c1 = S(1, 2, payload: "new"); Assert.Equal(before, c0.Sha256); Assert.Equal("old", c0.PayloadRef); Assert.NotEqual(c0.Sha256, c1.Sha256); }
    [Fact] public void Special_characters_are_escaped() { var s = S(payload: "a\"b\\c\n"); Assert.Contains("a\\\"b\\\\c\\n", s.CanonicalText); }
    [Fact] public void Empty_template_id_refused() { Assert.Equal(RecurringCycleSnapshot.InvalidTemplate, Assert.Throws<ArgumentException>(() => RecurringCycleSnapshot.Create(Guid.Empty, 0, 1, "T", "p", RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null, "UTC")).Message.Split(' ')[0]); }
    [Fact] public void Negative_cycle_refused() { Assert.StartsWith(RecurringCycleSnapshot.InvalidCycle, Assert.Throws<ArgumentException>(() => S(-1)).Message); }
    [Theory] [InlineData("", "p", "UTC")] [InlineData(" ", "p", "UTC")] [InlineData("T", "", "UTC")] [InlineData("T", "p", "")]
    public void Empty_content_refused(string type, string payload, string tz) { Assert.StartsWith(RecurringCycleSnapshot.InvalidContent, Assert.Throws<ArgumentException>(() => S(type: type, payload: payload, tz: tz)).Message); }
    [Fact] public void Zero_every_refused() { Assert.Throws<ArgumentException>(() => S(every: 0)); }
    [Fact]
    public void From_template_uses_its_columns()
    {
        var t = new RecurringTemplate(Id, "SalesInvoice", "p1", RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 31), null, "Asia/Riyadh", false, null, null, 1, Guid.NewGuid(), DateTimeOffset.UnixEpoch, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.Equal(S().Sha256, RecurringCycleSnapshot.Create(t, 0).Sha256);
    }
}
