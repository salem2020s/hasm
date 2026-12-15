namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>A cost position the mandatory reversal touches.</summary>
public readonly record struct ReversalPosition(Guid WarehouseId, Guid ItemId);

/// <summary>What the port reports after posting: whether the reversal was posted and which positions it actually wrote to.</summary>
public sealed record ReversalPostResult(bool Posted, IReadOnlyList<ReversalPosition> Touched);

/// <summary>
/// D-667 contract (N3-T3): the mandatory reversal is posted INSIDE the approval unit of work, the unit of <see cref="IReservationResolutionStore.WithPositionLockAsync{T}"/>, which in production is the company audited unit of work.
/// This port only describes the three steps the real costing poster must offer; the real poster, its wiring and the posting activation are Cloud (accounting; D-214 gates stay closed). INERT: no implementation is registered.
/// All three calls run in the same transaction as the approval row and the releases; an exception from any of them rolls the whole approval back.
/// </summary>
public interface IAtomicReversalPort
{
    /// <summary>Every cost position the reversal will write to (a reversal may touch more than the position of the resolution, for example a transfer).</summary>
    Task<IReadOnlyList<ReversalPosition>> PlanPositionsAsync(IReservationResolutionUnit unit, string reversalRef, CancellationToken ct);
    /// <summary>Takes the costing engine's position locks for ALL given positions, in exactly the given (engine) order, in the unit's transaction.</summary>
    Task LockPositionsAsync(IReservationResolutionUnit unit, IReadOnlyList<ReversalPosition> orderedPositions, CancellationToken ct);
    /// <summary>Posts the reversal through the engine in the same transaction (positions already locked). Posted false = still impossible (for example physical stock insufficient); nothing may have been written.</summary>
    Task<ReversalPostResult> PostReversalAsync(IReservationResolutionUnit unit, string reversalRef, Guid approvalId, Guid actor, CancellationToken ct);
}

/// <summary>The costing engine's documented lock order: warehouse, then item (see <see cref="IReservationStore"/>); duplicates removed.</summary>
public static class ReversalLockOrder
{
    public static IReadOnlyList<ReversalPosition> Order(IEnumerable<ReversalPosition> positions) =>
        positions.Distinct().OrderBy(p => p.WarehouseId).ThenBy(p => p.ItemId).ToList();
}

/// <summary>Raised inside the unit of work when the port wrote to a position it had not locked up front; the unit rolls back (no half state).</summary>
public sealed class ReversalLockViolationException(string message) : InvalidOperationException(message);

/// <summary>
/// The D-667 step sequence a real <see cref="IReservationReversalPoster"/> must follow (the poster itself is Cloud; a guard test forbids any production implementation of that interface until then):
/// plan, lock every position up front in engine order (before any write), post, and verify that nothing outside the locked set was touched.
/// Fail closed: a post that reports Posted=false makes the service abort the unit (nothing released, no approval); any exception propagates so the unit rolls back.
/// </summary>
public static class AtomicReversalSequence
{
    public static async Task<bool> RunAsync(IAtomicReversalPort port, IReservationResolutionUnit unit, string reversalRef, Guid approvalId, Guid actor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(port);
        var _port = port;
        var planned = await _port.PlanPositionsAsync(unit, reversalRef, ct);
        if (planned is null || planned.Count == 0) return false;   // a reversal without a position cannot be posted
        var ordered = ReversalLockOrder.Order(planned);
        await _port.LockPositionsAsync(unit, ordered, ct);
        var result = await _port.PostReversalAsync(unit, reversalRef, approvalId, actor, ct);
        if (result is null) throw new ReversalLockViolationException("the reversal port returned no result");
        var locked = ordered.ToHashSet();
        if (result.Touched.Any(t => !locked.Contains(t))) throw new ReversalLockViolationException("the reversal wrote to a position that was not locked up front");
        return result.Posted;
    }
}
