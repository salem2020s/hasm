using Hasm.Infrastructure.Receivables.Posting;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw23;

public sealed class AllocationPostingCoordinatorTests
{
    private sealed class Map(AllocationJournalPlan? plan) : IAllocationJournalMapping
    {
        public Task<AllocationJournalPlan?> PlanAsync(AllocationPostingRequest request, CancellationToken ct) => Task.FromResult(plan);
    }

    private static readonly Guid Co = Guid.NewGuid(), Alloc = Guid.NewGuid(), Src = Guid.NewGuid(), A1 = Guid.NewGuid(), A2 = Guid.NewGuid();
    private static AllocationJournalPlan Balanced => new([new(A1, 50m, 0m), new(A2, 0m, 50m)]);
    private static AllocationPostingRequest Req(AllocationPostingKind k = AllocationPostingKind.Allocate, Guid? src = null) => new(Co, k, src ?? Alloc, Alloc, 50m);   // an Allocate source IS the allocation id

    [Fact]
    public async Task The_production_defaults_refuse_everything_and_write_nothing()
    {
        var reg = new InMemoryAllocationPostingRegister();
        Assert.False(ClosedAllocationPostingGate.Instance.IsOpen);
        Assert.Equal(AllocationPostingStatus.GateClosed, (await new AllocationPostingCoordinator(ClosedAllocationPostingGate.Instance, new Map(Balanced), reg).PostAsync(Req())).Status);
        Assert.Equal(AllocationPostingStatus.MappingUnavailable, (await new AllocationPostingCoordinator(new FixedAllocationPostingGate(true), UnavailableAllocationJournalMapping.Instance, reg).PostAsync(Req())).Status);
        Assert.Equal(0, reg.Count);
    }

    [Fact]
    public async Task A_posting_is_made_once_and_a_replay_returns_the_same_entry_never_a_second()
    {
        var reg = new InMemoryAllocationPostingRegister();
        var c = new AllocationPostingCoordinator(new FixedAllocationPostingGate(true), new Map(Balanced), reg);
        var first = await c.PostAsync(Req());
        var again = await c.PostAsync(Req());
        Assert.Equal(AllocationPostingStatus.Posted, first.Status);
        Assert.Equal((AllocationPostingStatus.Replayed, first.EntryId), (again.Status, again.EntryId));
        Assert.Equal(1, reg.Count);
    }

    [Fact]
    public async Task An_unbalanced_or_malformed_plan_is_refused_and_writes_nothing()
    {
        foreach (var bad in new[] { new AllocationJournalPlan([new(A1, 50m, 0m), new(A2, 0m, 40m)]), new AllocationJournalPlan([new(A1, 50m, 50m), new(A2, 0m, 0m)]), new AllocationJournalPlan([new(A1, -5m, 0m), new(A2, 0m, -5m)]) })
        {
            var reg = new InMemoryAllocationPostingRegister();
            Assert.Equal(AllocationPostingStatus.Unbalanced, (await new AllocationPostingCoordinator(new FixedAllocationPostingGate(true), new Map(bad), reg).PostAsync(Req())).Status);
            Assert.Equal(0, reg.Count);
        }
    }

    [Fact]
    public async Task An_unallocation_needs_the_posted_allocation_and_is_itself_posted_once()
    {
        var reg = new InMemoryAllocationPostingRegister();
        var c = new AllocationPostingCoordinator(new FixedAllocationPostingGate(true), new Map(Balanced), reg);
        var un = Guid.NewGuid();
        Assert.Equal(AllocationPostingStatus.AllocationNotPosted, (await c.PostAsync(Req(AllocationPostingKind.Unallocate, un))).Status);
        Assert.Equal(AllocationPostingStatus.Posted, (await c.PostAsync(Req())).Status);
        Assert.Equal(AllocationPostingStatus.Posted, (await c.PostAsync(Req(AllocationPostingKind.Unallocate, un))).Status);
        Assert.Equal(AllocationPostingStatus.Replayed, (await c.PostAsync(Req(AllocationPostingKind.Unallocate, un))).Status);
        Assert.Equal(2, reg.Count);
    }

    [Fact]
    public async Task Invalid_requests_are_refused_before_the_gate_is_consulted()
    {
        var c = new AllocationPostingCoordinator(ClosedAllocationPostingGate.Instance, UnavailableAllocationJournalMapping.Instance, new InMemoryAllocationPostingRegister());
        Assert.Equal(AllocationPostingStatus.InvalidRequest, (await c.PostAsync(null)).Status);
        Assert.Equal(AllocationPostingStatus.InvalidRequest, (await c.PostAsync(Req() with { Amount = 0m })).Status);
        Assert.Equal(AllocationPostingStatus.InvalidRequest, (await c.PostAsync(Req() with { CompanyId = Guid.Empty })).Status);
        Assert.Equal(AllocationPostingStatus.InvalidRequest, (await c.PostAsync(Req(AllocationPostingKind.Allocate, Src))).Status);   // source differs from the allocation id
    }

    [Fact]
    public void Nothing_in_src_outside_the_posting_folder_references_the_coordinator()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src", "backend"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var offenders = Directory.EnumerateFiles(Path.Combine(dir!, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Replace('\\', '/').Contains("/Receivables/Posting/") && File.ReadAllText(f).Contains("AllocationPostingCoordinator")).ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public async Task A_plan_with_an_empty_account_or_a_total_other_than_the_request_amount_is_refused_and_writes_nothing()
    {
        foreach (var bad in new[] { new AllocationJournalPlan([new(Guid.Empty, 50m, 0m), new(A2, 0m, 50m)]), new AllocationJournalPlan([new(A1, 50m, 0m), new(Guid.Empty, 0m, 50m)]), new AllocationJournalPlan([new(A1, 60m, 0m), new(A2, 0m, 60m)]) })
        {
            var reg = new InMemoryAllocationPostingRegister();
            var r = await new AllocationPostingCoordinator(new FixedAllocationPostingGate(true), new Map(bad), reg).PostAsync(Req());
            Assert.Equal((AllocationPostingStatus.MappingUnavailable, "allocation_posting_mapping_unavailable", (Guid?)null), (r.Status, r.Code, r.EntryId));
            Assert.Equal(0, reg.Count);
        }
    }
}
