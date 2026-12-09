using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;

namespace Hasm.Infrastructure.Costing;

public sealed partial class InventoryCostingService
{
    /// <summary>
    /// The guarded entry writer (slice E2a; E2b's storno and rebook writers sit on it, no caller exists yet): appends ONE cost entry of an epoch member operation to a position, moves the position (the last date with
    /// <c>GREATEST</c>) and returns the entry id. The scope must belong to this unit of work; a back-dated date is accepted only when the database condition of <see cref="EpochWriteScope.IsMemberOfThisExecutionAsync"/> holds.
    /// Moving-average positions only: the FIFO layer and consumption writes are slice E2b, so a FIFO position is refused (fail closed) rather than half-written.
    /// </summary>
    internal async Task<long> AppendEpochEntryAsync(CompanyAuditedWork work, EpochWriteScope scope, Guid operationId, Guid itemId, Guid warehouseId, CostEntryKind kind, int direction, DateOnly date, decimal quantity, decimal amount, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.RequireTransaction(work);
        if (direction is not (1 or -1)) throw new CostingException("invalid_lines");
        var cx = await BeginAsync(work, ct);
        cx.Scope = scope;
        await LockPositionsAsync(cx, [(itemId, warehouseId)], false, ct);
        var pos = cx.Positions[(itemId, warehouseId)];
        if (pos.Method != CostMethod.MovingAverage) throw new CostingException("epoch_position_method_unsupported", $"{itemId}/{warehouseId}");
        var item = await ItemAsync(cx, itemId, true, false, ct);
        return await AppendEntryAsync(cx, operationId, pos, kind, direction, date, Quantity(quantity, item), Amount(amount, cx.MoneyDecimals), null, ct);
    }
}
