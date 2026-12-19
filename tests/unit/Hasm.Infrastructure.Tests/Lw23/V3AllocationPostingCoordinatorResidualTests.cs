using Hasm.Infrastructure.Receivables.Posting;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw23;

/// <summary>LW-V3 T-AR-002: residual behaviour of the inert allocation posting coordinator: company isolation, malformed plans, mapping not consulted on refusal or replay, and concurrent replay safety. No posting, no production wiring.</summary>
public sealed class V3AllocationPostingCoordinatorResidualTests
{
    private sealed class CountingMap(AllocationJournalPlan? plan) : IAllocationJournalMapping
    {
        public int Calls;
        public Task<AllocationJournalPlan?> PlanAsync(AllocationPostingRequest request, CancellationToken ct) { Interlocked.Increment(ref Calls); return Task.FromResult(plan); }
    }

    private static readonly Guid Co = Guid.NewGuid(), Alloc = Guid.NewGuid(), A1 = Guid.NewGuid(), A2 = Guid.NewGuid();
    private static AllocationJournalPlan Balanced => new([new(A1, 50m, 0m), new(A2, 0m, 50m)]);
    private static AllocationPostingRequest Req(AllocationPostingKind k = AllocationPostingKind.Allocate, Guid? src = null) => new(Co, k, src ?? Alloc, Alloc, 50m);
    private static AllocationPostingCoordinator Open(IAllocationJournalMapping m, IAllocationPostingRegister r) => new(new FixedAllocationPostingGate(true), m, r);

    [Fact]
    public async Task The_same_source_in_another_company_is_not_a_replay()
    {
        var reg = new InMemoryAllocationPostingRegister();
        var c = Open(new CountingMap(Balanced), reg);
        var a = await c.PostAsync(Req());
        var b = await c.PostAsync(Req() with { CompanyId = Guid.NewGuid() });
        Assert.Equal((AllocationPostingStatus.Posted, AllocationPostingStatus.Posted), (a.Status, b.Status));
        Assert.NotEqual(a.EntryId, b.EntryId);
        Assert.Equal(2, reg.Count);
    }

    [Fact]
    public async Task An_unallocation_in_another_company_cannot_use_a_posted_allocation_of_this_one()
    {
        var reg = new InMemoryAllocationPostingRegister();
        var c = Open(new CountingMap(Balanced), reg);
        Assert.Equal(AllocationPostingStatus.Posted, (await c.PostAsync(Req())).Status);
        var other = await c.PostAsync(Req(AllocationPostingKind.Unallocate, Guid.NewGuid()) with { CompanyId = Guid.NewGuid() });
        Assert.Equal((AllocationPostingStatus.AllocationNotPosted, null), (other.Status, other.EntryId));
        Assert.Equal(1, reg.Count);
    }

    [Fact]
    public async Task A_single_line_empty_or_one_sided_plan_is_refused_and_writes_nothing()
    {
        foreach (var bad in new[] { new AllocationJournalPlan([new(A1, 50m, 0m)]), new AllocationJournalPlan([]), new AllocationJournalPlan([new(A1, 50m, 0m), new(A2, 50m, 0m)]) })
        {
            var reg = new InMemoryAllocationPostingRegister();
            var r = await Open(new CountingMap(bad), reg).PostAsync(Req());
            Assert.Contains(r.Status, new[] { AllocationPostingStatus.MappingUnavailable, AllocationPostingStatus.Unbalanced });
            Assert.Null(r.EntryId);
            Assert.Equal(0, reg.Count);
        }
    }

    [Fact]
    public async Task The_mapping_is_not_asked_when_the_gate_is_closed_the_request_is_invalid_or_the_post_is_a_replay()
    {
        var closed = new CountingMap(Balanced);
        await new AllocationPostingCoordinator(ClosedAllocationPostingGate.Instance, closed, new InMemoryAllocationPostingRegister()).PostAsync(Req());
        var invalid = new CountingMap(Balanced);
        await Open(invalid, new InMemoryAllocationPostingRegister()).PostAsync(Req() with { Amount = -1m });
        Assert.Equal((0, 0), (closed.Calls, invalid.Calls));

        var map = new CountingMap(Balanced);
        var c = Open(map, new InMemoryAllocationPostingRegister());
        await c.PostAsync(Req());
        await c.PostAsync(Req());
        Assert.Equal(1, map.Calls);
        Assert.Equal(AllocationPostingStatus.InvalidRequest, (await c.PostAsync(Req() with { Kind = (AllocationPostingKind)99 })).Status);
    }

    [Fact]
    public async Task Concurrent_posts_of_one_source_yield_one_entry()
    {
        var reg = new InMemoryAllocationPostingRegister();
        var c = Open(new CountingMap(Balanced), reg);
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => c.PostAsync(Req()))));
        Assert.Equal(1, reg.Count);
        Assert.Single(results.Where(r => r.EntryId is not null).Select(r => r.EntryId).Distinct());
        Assert.All(results, r => Assert.Contains(r.Status, new[] { AllocationPostingStatus.Posted, AllocationPostingStatus.Replayed }));
    }
}
