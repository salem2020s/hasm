using Hasm.Infrastructure.Receivables;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.17 R3: the pure suggestion function, the guard-code mapping and the structural guarantees of the allocation service (no posting, no counting hook). No database.</summary>
public class AllocationSuggesterTests
{
    private static readonly Guid P = new("00000000-0000-0000-0000-000000000001"), Q = new("00000000-0000-0000-0000-000000000002");
    private static OpenItem Item(string number, DateOnly? due, decimal amount, decimal allocated = 0m, Guid? party = null, string ccy = "JOD", Guid? id = null) =>
        new(id ?? Guid.NewGuid(), "t", number, party ?? P, Guid.Empty, ccy, new DateOnly(2026, 1, 1), due, amount, allocated);

    [Fact]
    public void The_playbook_example_allocates_oldest_due_first_with_the_last_item_partial_and_applies_nothing()
    {
        // invoices 100 (due first) and 80, receipt 60: 60 to the oldest, nothing left, residuals 40 and 80 are the caller's to derive
        var a = Item("A", new DateOnly(2026, 2, 1), 100m); var b = Item("B", new DateOnly(2026, 3, 1), 80m);
        var s = AllocationSuggester.Suggest(60m, P, "JOD", [b, a]);
        Assert.Equal([(a.DocumentId, 60m)], s.Lines.Select(l => (l.DocumentId, l.Amount)));
        Assert.Equal(0m, s.Unallocated); Assert.Empty(s.Skipped);
        var more = AllocationSuggester.Suggest(150m, P, "JOD", [b, a]);
        Assert.Equal([(a.DocumentId, 100m), (b.DocumentId, 50m)], more.Lines.Select(l => (l.DocumentId, l.Amount)));
        var over = AllocationSuggester.Suggest(500m, P, "JOD", [b, a]);
        Assert.Equal(320m, over.Unallocated); Assert.Equal(180m, over.Lines.Sum(l => l.Amount));
    }

    [Fact]
    public void Ties_are_broken_by_number_then_id_and_the_result_is_independent_of_the_input_order()
    {
        var d = new DateOnly(2026, 2, 1);
        var i1 = Item("B", d, 10m, id: new("00000000-0000-0000-0000-0000000000a2")); var i2 = Item("A", d, 10m, id: new("00000000-0000-0000-0000-0000000000a3")); var i3 = Item("A", d, 10m, id: new("00000000-0000-0000-0000-0000000000a1"));
        var expected = new[] { i3.DocumentId, i2.DocumentId, i1.DocumentId };
        foreach (var order in new[] { new[] { i1, i2, i3 }, new[] { i3, i1, i2 }, new[] { i2, i3, i1 } })
            Assert.Equal(expected, AllocationSuggester.Suggest(1000m, P, "JOD", order).Lines.Select(l => l.DocumentId));
    }

    [Fact]
    public void Items_of_another_party_or_currency_or_with_nothing_open_are_skipped_and_undated_ones_are_listed_separately_and_never_proposed()
    {
        var ok = Item("A", new DateOnly(2026, 2, 1), 10m); var other = Item("B", new DateOnly(2026, 1, 1), 10m, party: Q); var usd = Item("C", new DateOnly(2026, 1, 1), 10m, ccy: "USD");
        var undated = Item("D", null, 10m); var full = Item("E", new DateOnly(2026, 1, 1), 10m, allocated: 10m);
        var s = AllocationSuggester.Suggest(100m, P, "JOD", [ok, other, usd, undated, full]);
        Assert.Equal([ok.DocumentId], s.Lines.Select(l => l.DocumentId)); Assert.Equal(90m, s.Unallocated);
        Assert.Equal(new[] { (other.DocumentId, "party_mismatch"), (usd.DocumentId, "currency_mismatch"), (full.DocumentId, "nothing_open") }, s.Skipped.ToArray());
        Assert.Equal([undated.DocumentId], s.Undated);                                                          // the separate category, never proposed and never given a due date
        Assert.Empty(AllocationSuggester.Suggest(0m, P, "JOD", [ok]).Lines); Assert.Empty(AllocationSuggester.Suggest(-5m, P, "JOD", [ok]).Lines);
    }

    [Theory]
    [InlineData("allocation_exceeds_open_amount: more than the open amount of the source", "allocation_exceeds_open_amount")]
    [InlineData("allocation records are append-only", "invariant_violation")]
    [InlineData("something else: allocation_x", "invariant_violation")]
    [InlineData("allocation_Bad: x", "invariant_violation")]
    [InlineData(null, "invariant_violation")]
    public void Only_a_stable_guard_code_is_passed_on(string? message, string expected) => Assert.Equal(expected, AllocationService.GuardCode(message));

    [Fact]
    public void Nothing_is_allocatable_by_default_and_production_events_are_a_distinct_block()
    {
        Assert.Null(NoAllocatableDocumentTypes.Instance.ClassificationOf("anything"));
        var list = new AllocatableDocumentTypes(new Dictionary<string, DocumentTypeClassification> { ["p"] = new(AllocationDirection.Payable, "test") });
        Assert.Equal(AllocationDirection.Payable, list.ClassificationOf("p")!.Direction);
        // the classification never comes from a name: types called like invoices, returns or notes are refused unless explicitly listed
        foreach (var name in new[] { "sales_invoice", "purchase_invoice", "purchase_return", "credit_note", "debit_note", "sales_return", "purchase_order", "purchase_inbound", "sales_outbound" })
            Assert.Null(list.ClassificationOf(name));
        Assert.Equal([3170, 3171, 3172, 3173], new[] { AllocationAuditEvents.Requested, AllocationAuditEvents.Approved, AllocationAuditEvents.Unallocated, AllocationAuditEvents.UnallocationRequested }.Select(x => (int)x));
    }

    [Fact]
    public void The_allocation_service_posts_nothing_and_never_calls_the_counting_hook()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var source = File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Receivables", "AllocationService.cs"));
        foreach (var forbidden in new[] { "IPostedBusinessTransactionCounter", "RecordOnceAsync", "JournalService", "JournalEntry", "PostInWorkAsync", "CompanySchema.JournalLine", "UPDATE ", "DELETE " })
            Assert.DoesNotContain(forbidden, source, StringComparison.Ordinal);
        Assert.DoesNotContain(typeof(AllocationService).GetConstructors().Single().GetParameters(), p => p.ParameterType.Name.Contains("Counter"));
    }
}
