using Hasm.Infrastructure.Receivables;

namespace Hasm.Infrastructure.Tests.Lw14;

/// <summary>LW-M14 M-F: the pure suggestion as the read surface consumes it (independent oracle written in the test; no database).</summary>
public class AllocationReadUnitTests
{
    private static readonly Guid Party = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Branch = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static OpenItem Item(string id, decimal amount, decimal allocated, DateOnly? due, string number, Guid? party = null, string currency = "JOD") =>
        new(Guid.Parse(id), "sales_invoice", number, party ?? Party, Branch, currency, new DateOnly(2026, 1, 1), due, amount, allocated);

    [Fact]
    public void Suggestion_follows_due_date_then_number_then_id_and_keeps_undated_items_separate()
    {
        var a = Item("aaaaaaaa-0000-0000-0000-000000000001", 100m, 0m, new DateOnly(2026, 3, 1), "N2");
        var b = Item("aaaaaaaa-0000-0000-0000-000000000002", 50m, 20m, new DateOnly(2026, 2, 1), "N9");
        var c = Item("aaaaaaaa-0000-0000-0000-000000000003", 70m, 0m, new DateOnly(2026, 3, 1), "N1");
        var undated = Item("aaaaaaaa-0000-0000-0000-000000000004", 500m, 0m, null, "N0");
        var s = AllocationSuggester.Suggest(150m, Party, "JOD", [a, b, c, undated]);
        // oracle: b (due Feb) open 30, then c (Mar, N1) open 70, then a (Mar, N2) open 100 -> 30 + 70 + 50
        Assert.Equal([(b.DocumentId, 30m), (c.DocumentId, 70m), (a.DocumentId, 50m)], s.Lines.Select(l => (l.DocumentId, l.Amount)));
        Assert.Equal(0m, s.Unallocated);
        Assert.Equal([undated.DocumentId], s.Undated);
        Assert.Equal(150m, s.Lines.Sum(l => l.Amount) + s.Unallocated);
    }

    [Fact]
    public void Foreign_party_foreign_currency_and_fully_allocated_items_are_skipped_with_their_codes_and_input_order_does_not_matter()
    {
        var ok = Item("bbbbbbbb-0000-0000-0000-000000000001", 10m, 0m, new DateOnly(2026, 2, 1), "A");
        var otherParty = Item("bbbbbbbb-0000-0000-0000-000000000002", 10m, 0m, new DateOnly(2026, 1, 1), "B", Guid.NewGuid());
        var usd = Item("bbbbbbbb-0000-0000-0000-000000000003", 10m, 0m, new DateOnly(2026, 1, 1), "C", null, "USD");
        var settled = Item("bbbbbbbb-0000-0000-0000-000000000004", 10m, 10m, new DateOnly(2026, 1, 1), "D");
        var forward = AllocationSuggester.Suggest(25m, Party, "JOD", [ok, otherParty, usd, settled]);
        var backward = AllocationSuggester.Suggest(25m, Party, "JOD", [settled, usd, otherParty, ok]);
        Assert.Equal([(ok.DocumentId, 10m)], forward.Lines.Select(l => (l.DocumentId, l.Amount)));
        Assert.Equal(15m, forward.Unallocated);
        Assert.Contains((otherParty.DocumentId, "party_mismatch"), forward.Skipped);
        Assert.Contains((usd.DocumentId, "currency_mismatch"), forward.Skipped);
        Assert.Contains((settled.DocumentId, "nothing_open"), forward.Skipped);
        Assert.Equal(forward.Lines, backward.Lines);
        Assert.Equal(forward.Unallocated, backward.Unallocated);
    }

    [Fact]
    public void A_source_larger_than_everything_open_leaves_the_rest_unallocated_and_a_zero_source_proposes_nothing()
    {
        var a = Item("cccccccc-0000-0000-0000-000000000001", 40m, 0m, new DateOnly(2026, 2, 1), "A");
        var big = AllocationSuggester.Suggest(1000m, Party, "JOD", [a]);
        Assert.Equal(960m, big.Unallocated);
        Assert.Single(big.Lines);
        var none = AllocationSuggester.Suggest(0m, Party, "JOD", [a]);
        Assert.Empty(none.Lines);
        Assert.Equal(0m, none.Unallocated);
    }
}
