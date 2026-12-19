namespace Hasm.Infrastructure.Receivables.Posting;

public enum AllocationPostingKind { Allocate = 1, Unallocate = 2 }

/// <summary>One approved allocation (or un-allocation) that a posting is requested for. <see cref="SourceId"/> is the approved allocation id (Allocate) or the approved un-allocation request id (Unallocate).</summary>
public sealed record AllocationPostingRequest(Guid CompanyId, AllocationPostingKind Kind, Guid SourceId, Guid AllocationId, decimal Amount);

public sealed record AllocationJournalLine(Guid AccountId, decimal Debit, decimal Credit);

/// <summary>The journal shape of a posting, supplied by the mapping port (the receivable control account mapping is an OPEN owner decision, DP-04 OQ-1 / DP-07: Local invents none).</summary>
public sealed record AllocationJournalPlan(IReadOnlyList<AllocationJournalLine> Lines);

/// <summary>
/// <c>Posted</c> means "recorded in the posting register", NOT "posted to the ledger" (Opus L-4): no journal entry is written by this inert coordinator. Open (needs the reviewed D-214 posting package, gate stays closed): an un-allocation is not yet
/// limited to the amount of the posted allocation (the register keeps no amount; a port change is needed).
/// </summary>
public enum AllocationPostingStatus { Posted = 1, Replayed = 2, GateClosed = 3, MappingUnavailable = 4, Unbalanced = 5, InvalidRequest = 6, AllocationNotPosted = 7 }

public sealed record AllocationPostingResult(AllocationPostingStatus Status, string? Code, Guid? EntryId);

public interface IAllocationPostingGate { bool IsOpen { get; } }
public sealed class ClosedAllocationPostingGate : IAllocationPostingGate { public static readonly ClosedAllocationPostingGate Instance = new(); public bool IsOpen => false; }
/// <summary>Test-only fixed gate. Production registers the closed gate; opening it is activation (a reviewed Cloud change, D-214).</summary>
public sealed class FixedAllocationPostingGate(bool open) : IAllocationPostingGate { public bool IsOpen => open; }

public interface IAllocationJournalMapping { Task<AllocationJournalPlan?> PlanAsync(AllocationPostingRequest request, CancellationToken ct); }
/// <summary>Production default: no mapping is configured, so nothing can be posted (fail closed).</summary>
public sealed class UnavailableAllocationJournalMapping : IAllocationJournalMapping { public static readonly UnavailableAllocationJournalMapping Instance = new(); public Task<AllocationJournalPlan?> PlanAsync(AllocationPostingRequest request, CancellationToken ct) => Task.FromResult<AllocationJournalPlan?>(null); }

/// <summary>The posting register: one entry per (company, kind, source). The in-memory implementation is the model of the persistent one (which needs schema Local may not write).</summary>
public interface IAllocationPostingRegister
{
    Task<Guid?> FindAsync(Guid companyId, AllocationPostingKind kind, Guid sourceId, CancellationToken ct);
    Task<Guid> RecordAsync(Guid companyId, AllocationPostingKind kind, Guid sourceId, Guid allocationId, AllocationJournalPlan plan, CancellationToken ct);
}

public sealed class InMemoryAllocationPostingRegister : IAllocationPostingRegister
{
    private readonly Dictionary<(Guid, AllocationPostingKind, Guid), Guid> _entries = [];
    private readonly object _lock = new();
    public int Count { get { lock (_lock) return _entries.Count; } }
    public Task<Guid?> FindAsync(Guid companyId, AllocationPostingKind kind, Guid sourceId, CancellationToken ct) { lock (_lock) return Task.FromResult(_entries.TryGetValue((companyId, kind, sourceId), out var e) ? (Guid?)e : null); }
    public Task<Guid> RecordAsync(Guid companyId, AllocationPostingKind kind, Guid sourceId, Guid allocationId, AllocationJournalPlan plan, CancellationToken ct)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue((companyId, kind, sourceId), out var existing)) return Task.FromResult(existing);   // never a second entry
            var id = Guid.NewGuid(); _entries[(companyId, kind, sourceId)] = id; return Task.FromResult(id);
        }
    }
}

/// <summary>
/// LW-M23 M-D / T-AR-002: INERT coordinator of allocation posting (voucher to invoice) and its un-allocation. It writes through a register port only, never in production composition: the gate is closed, the journal mapping is unavailable and
/// nothing registers it. Order of refusals: invalid request, gate closed, replay (the same source returns its entry, no second entry), un-allocation without a posted allocation, no mapping, unbalanced plan. It changes no allocation state:
/// the approval and independence rules stay in AllocationService and AuthorizedAllocationService (D-637).
/// </summary>
public sealed class AllocationPostingCoordinator(IAllocationPostingGate gate, IAllocationJournalMapping mapping, IAllocationPostingRegister register)
{
    public async Task<AllocationPostingResult> PostAsync(AllocationPostingRequest? request, CancellationToken ct = default)
    {
        if (request is null || request.CompanyId == Guid.Empty || request.SourceId == Guid.Empty || request.AllocationId == Guid.Empty || request.Amount <= 0 || !Enum.IsDefined(request.Kind))
            return new(AllocationPostingStatus.InvalidRequest, "allocation_posting_invalid_request", null);
        if (request.Kind == AllocationPostingKind.Allocate && request.SourceId != request.AllocationId)   // an allocation posting IS keyed by the approved allocation
            return new(AllocationPostingStatus.InvalidRequest, "allocation_posting_invalid_request", null);
        if (!gate.IsOpen) return new(AllocationPostingStatus.GateClosed, "allocation_posting_not_enabled", null);
        var existing = await register.FindAsync(request.CompanyId, request.Kind, request.SourceId, ct);
        if (existing is not null) return new(AllocationPostingStatus.Replayed, null, existing);
        if (request.Kind == AllocationPostingKind.Unallocate && await register.FindAsync(request.CompanyId, AllocationPostingKind.Allocate, request.AllocationId, ct) is null)
            return new(AllocationPostingStatus.AllocationNotPosted, "allocation_not_posted", null);
        var plan = await mapping.PlanAsync(request, ct);
        if (plan is null || plan.Lines.Count < 2) return new(AllocationPostingStatus.MappingUnavailable, "allocation_posting_mapping_unavailable", null);
        if (plan.Lines.Any(l => l.Debit < 0 || l.Credit < 0 || (l.Debit > 0 && l.Credit > 0)) || plan.Lines.Sum(l => l.Debit) != plan.Lines.Sum(l => l.Credit) || plan.Lines.Sum(l => l.Debit) <= 0)
            return new(AllocationPostingStatus.Unbalanced, "allocation_posting_unbalanced", null);
        // Opus L-4 (deterministic part): a plan line without an account, or a plan whose total differs from the approved amount of the request, is not a usable plan (nothing is recorded)
        if (plan.Lines.Any(l => l.AccountId == Guid.Empty) || plan.Lines.Sum(l => l.Debit) != request.Amount)
            return new(AllocationPostingStatus.MappingUnavailable, "allocation_posting_mapping_unavailable", null);
        return new(AllocationPostingStatus.Posted, null, await register.RecordAsync(request.CompanyId, request.Kind, request.SourceId, request.AllocationId, plan, ct));
    }
}
